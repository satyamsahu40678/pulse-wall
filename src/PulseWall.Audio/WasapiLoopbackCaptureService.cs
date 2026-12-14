using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace PulseWall.Audio;

/// <summary>
/// Captures the selected Windows render endpoint's system mix using WASAPI loopback.
/// Audio callbacks only copy packets and update small diagnostics; DSP runs downstream.
/// </summary>
public sealed class WasapiLoopbackCaptureService : IAsyncDisposable
{
    private readonly AudioCaptureOptions _options;
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);

    private WasapiRecorder? _recorder;
    private Channel<AudioCaptureFrame>? _frames;
    private CancellationTokenSource? _silenceMonitorCancellation;
    private Task? _silenceMonitorTask;

    private long _lastPacketTimestamp;
    private long _lastSilenceTimestamp;
    private long _lastPacketUtcTicks;
    private long _packetCount;
    private long _sampleFrameCount;
    private long _lastRmsBits;
    private int _activeSampleRate;
    private int _activeChannels;
    private int _isStopping;
    private int _isDisposed;
    private int _state = (int)AudioCaptureState.Stopped;

    public WasapiLoopbackCaptureService(AudioCaptureOptions? options = null)
    {
        _options = options ?? new AudioCaptureOptions();
        _options.Validate();
    }

    public event EventHandler<AudioCaptureStateChangedEventArgs>? StateChanged;

    public AudioCaptureState State => (AudioCaptureState)Volatile.Read(ref _state);
    public string? DeviceName { get; private set; }
    public string? DeviceId { get; private set; }
    public string? LastError { get; private set; }
    public int ActiveSampleRate => Volatile.Read(ref _activeSampleRate);
    public int ActiveChannels => Volatile.Read(ref _activeChannels);
    public long PacketsReceived => Interlocked.Read(ref _packetCount);
    public long SampleFramesReceived => Interlocked.Read(ref _sampleFrameCount);
    public DateTimeOffset? LastPacketAtUtc
    {
        get
        {
            var ticks = Interlocked.Read(ref _lastPacketUtcTicks);
            return ticks == 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero);
        }
    }
    public float LastPacketRms => (float)BitConverter.Int64BitsToDouble(Interlocked.Read(ref _lastRmsBits));

    /// <summary>Starts loopback capture. Call ReadFramesAsync after this method succeeds.</summary>
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            if (State == AudioCaptureState.Capturing)
                return;

            SetState(AudioCaptureState.Starting);
            await ReleaseCaptureResourcesAsync().ConfigureAwait(false);

            Interlocked.Exchange(ref _packetCount, 0);
            Interlocked.Exchange(ref _sampleFrameCount, 0);
            Interlocked.Exchange(ref _lastPacketUtcTicks, 0);
            Interlocked.Exchange(ref _lastRmsBits, BitConverter.DoubleToInt64Bits(0d));
            Volatile.Write(ref _activeSampleRate, 0);
            Volatile.Write(ref _activeChannels, 0);

            var channel = Channel.CreateBounded<AudioCaptureFrame>(new BoundedChannelOptions(_options.QueueCapacity)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = false,
                AllowSynchronousContinuations = false
            });
            _frames = channel;

            var now = Stopwatch.GetTimestamp();
            Interlocked.Exchange(ref _lastPacketTimestamp, now);
            Interlocked.Exchange(ref _lastSilenceTimestamp, now);

            var recorder = CreateRecorder();
            var format = recorder.WaveFormat;
            if (format.Encoding != WaveFormatEncoding.IeeeFloat || format.BitsPerSample != 32)
            {
                await recorder.DisposeAsync().ConfigureAwait(false);
                throw new NotSupportedException(
                    $"PulseWall requested IEEE float32 but Windows opened {format.Encoding} {format.BitsPerSample}-bit audio.");
            }

            if (format.Channels is < 1 or > 2)
            {
                await recorder.DisposeAsync().ConfigureAwait(false);
                throw new NotSupportedException(
                    $"PulseWall currently supports mono/stereo loopback, but Windows opened {format.Channels} channels.");
            }

            Volatile.Write(ref _activeSampleRate, format.SampleRate);
            Volatile.Write(ref _activeChannels, format.Channels);

            recorder.DataAvailable += OnDataAvailable;
            recorder.RecordingStopped += OnRecordingStopped;
            _recorder = recorder;

            // Resource cleanup marks the service as stopping; clear the guard before
            // the native capture thread starts delivering packets.
            Interlocked.Exchange(ref _isStopping, 0);

            try
            {
                recorder.StartRecording();
            }
            catch
            {
                recorder.DataAvailable -= OnDataAvailable;
                recorder.RecordingStopped -= OnRecordingStopped;
                _recorder = null;
                await recorder.DisposeAsync().ConfigureAwait(false);
                throw;
            }

            DeviceName = recorder.DeviceFriendlyName;
            DeviceId = recorder.DeviceId;
            LastError = null;

            _silenceMonitorCancellation = new CancellationTokenSource();
            var token = _silenceMonitorCancellation.Token;
            _silenceMonitorTask = Task.Run(
                () => EmitSilenceFramesAsync(channel.Writer, token),
                CancellationToken.None);

            SetState(AudioCaptureState.Capturing);
        }
        catch (Exception exception)
        {
            _frames?.Writer.TryComplete(exception);
            LastError = exception.Message;
            SetState(AudioCaptureState.Faulted, exception.Message);
            throw;
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    /// <summary>
    /// Reads copied audio packets. WASAPI callback memory is never exposed beyond its callback.
    /// A bounded queue drops the oldest packet if the consumer cannot keep up.
    /// </summary>
    public async IAsyncEnumerable<AudioCaptureFrame> ReadFramesAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var channel = Volatile.Read(ref _frames);
        if (channel is null)
            throw new InvalidOperationException("Start audio capture before reading frames.");

        await foreach (var frame in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            yield return frame;
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        if (Volatile.Read(ref _isDisposed) != 0)
            return;

        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Volatile.Read(ref _isDisposed) != 0)
                return;

            if (State is AudioCaptureState.Stopped or AudioCaptureState.Disposed && _recorder is null)
                return;

            SetState(AudioCaptureState.Stopping);
            await ReleaseCaptureResourcesAsync().ConfigureAwait(false);
            SetState(AudioCaptureState.Stopped);
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    private WasapiRecorder CreateRecorder()
    {
        var builder = new WasapiRecorderBuilder()
            .WithLoopbackCapture()
            .WithSharedMode()
            .WithBufferLength(_options.BufferLengthMilliseconds)
            .WithFormat(WaveFormat.CreateIeeeFloatWaveFormat(_options.SampleRate, _options.Channels))
            .WithMmcssThreadPriority("Pro Audio");

        if (string.IsNullOrWhiteSpace(_options.DeviceId))
            return builder.Build();

        using var enumerator = new MMDeviceEnumerator();
        MMDevice? selectedDevice = enumerator.GetDevice(_options.DeviceId);
        try
        {
            var recorder = builder.WithDevice(selectedDevice).Build();
            // WasapiRecorder retains the selected endpoint for the lifetime of the recorder.
            selectedDevice = null;
            return recorder;
        }
        finally
        {
            selectedDevice?.Dispose();
        }
    }

    private void OnDataAvailable(
        ReadOnlySpan<byte> buffer,
        AudioClientBufferFlags flags,
        long devicePosition,
        long qpcPosition)
    {
        if (Volatile.Read(ref _isStopping) != 0 || Volatile.Read(ref _isDisposed) != 0)
            return;

        try
        {
            var isSilent = (flags & AudioClientBufferFlags.Silent) != 0;
            var samples = PcmFloat32Converter.Copy(buffer, isSilent);
            var channels = ActiveChannels;
            var sampleRate = ActiveSampleRate;
            if (channels <= 0 || sampleRate <= 0)
                throw new InvalidOperationException("Windows delivered audio before the stream format was initialized.");

            var frame = new AudioCaptureFrame(
                samples,
                channels,
                sampleRate,
                DateTimeOffset.UtcNow,
                isSilentPacket: isSilent,
                devicePosition: devicePosition,
                qpcPosition: qpcPosition);

            double sumSquares = 0d;
            for (var index = 0; index < samples.Length; index++)
            {
                var sample = samples[index];
                if (float.IsFinite(sample))
                    sumSquares += sample * sample;
            }

            var rms = samples.Length == 0 ? 0d : Math.Sqrt(sumSquares / samples.Length);
            var sampleFrames = samples.Length / channels;
            var now = Stopwatch.GetTimestamp();

            Interlocked.Exchange(ref _lastPacketTimestamp, now);
            Interlocked.Exchange(ref _lastSilenceTimestamp, now);
            Interlocked.Exchange(ref _lastPacketUtcTicks, DateTime.UtcNow.Ticks);
            Interlocked.Exchange(ref _lastRmsBits, BitConverter.DoubleToInt64Bits(rms));
            Interlocked.Increment(ref _packetCount);
            Interlocked.Add(ref _sampleFrameCount, sampleFrames);

            if (!Volatile.Read(ref _frames)?.Writer.TryWrite(frame) ?? true)
                throw new InvalidOperationException("The audio frame queue is not available.");
        }
        catch (Exception exception)
        {
            LastError = exception.Message;
            Volatile.Read(ref _frames)?.Writer.TryComplete(exception);
            SetState(AudioCaptureState.Faulted, exception.Message);
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs eventArgs)
    {
        if (Volatile.Read(ref _isStopping) != 0 || Volatile.Read(ref _isDisposed) != 0)
            return;

        var exception = eventArgs.Exception ?? new InvalidOperationException(
            "Windows stopped the audio loopback stream. Check whether the selected output device is still connected.");
        LastError = exception.Message;
        Volatile.Read(ref _frames)?.Writer.TryComplete(exception);
        SetState(AudioCaptureState.Faulted, exception.Message);
    }

    private async Task EmitSilenceFramesAsync(
        ChannelWriter<AudioCaptureFrame> writer,
        CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(_options.SilenceFrameIntervalMilliseconds));
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                var now = Stopwatch.GetTimestamp();
                var lastPacket = Interlocked.Read(ref _lastPacketTimestamp);
                if (Stopwatch.GetElapsedTime(lastPacket, now).TotalMilliseconds < _options.SilenceTimeoutMilliseconds)
                    continue;

                var lastSilence = Interlocked.Read(ref _lastSilenceTimestamp);
                if (Stopwatch.GetElapsedTime(lastSilence, now).TotalMilliseconds < _options.SilenceFrameIntervalMilliseconds)
                    continue;

                var silence = AudioCaptureFrame.CreateSilence(
                    ActiveSampleRate,
                    ActiveChannels,
                    DateTimeOffset.UtcNow);

                if (writer.TryWrite(silence))
                    Interlocked.Exchange(ref _lastSilenceTimestamp, now);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Expected when the caller stops or disposes capture.
        }
    }

    private async Task ReleaseCaptureResourcesAsync()
    {
        Interlocked.Exchange(ref _isStopping, 1);

        var silenceCancellation = _silenceMonitorCancellation;
        _silenceMonitorCancellation = null;
        silenceCancellation?.Cancel();

        var silenceTask = _silenceMonitorTask;
        _silenceMonitorTask = null;

        var recorder = _recorder;
        _recorder = null;
        if (recorder is not null)
        {
            recorder.DataAvailable -= OnDataAvailable;
            recorder.RecordingStopped -= OnRecordingStopped;
            try
            {
                recorder.StopRecording();
            }
            finally
            {
                // Always release the native audio client even if StopRecording reports an endpoint error.
                await recorder.DisposeAsync().ConfigureAwait(false);
            }
        }

        if (silenceTask is not null)
        {
            try { await silenceTask.ConfigureAwait(false); }
            catch (OperationCanceledException) { }
        }

        silenceCancellation?.Dispose();
        _frames?.Writer.TryComplete();
    }

    private void SetState(AudioCaptureState state, string? errorMessage = null)
    {
        Volatile.Write(ref _state, (int)state);
        if (errorMessage is not null)
            LastError = errorMessage;

        StateChanged?.Invoke(this, new AudioCaptureStateChangedEventArgs(
            state,
            DeviceName,
            DeviceId,
            errorMessage ?? LastError));
    }

    private void ThrowIfDisposed()
    {
        if (Volatile.Read(ref _isDisposed) != 0)
            throw new ObjectDisposedException(nameof(WasapiLoopbackCaptureService));
    }

    public async ValueTask DisposeAsync()
    {
        await _lifecycleGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (Interlocked.Exchange(ref _isDisposed, 1) != 0)
                return;

            SetState(AudioCaptureState.Stopping);
            await ReleaseCaptureResourcesAsync().ConfigureAwait(false);
            SetState(AudioCaptureState.Disposed);
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }
}
