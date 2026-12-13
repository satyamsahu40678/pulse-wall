using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace PulseWall.Audio;

/// <summary>
/// Captures the selected Windows render endpoint's system mix using WASAPI loopback.
/// The audio callback only copies packets into a bounded channel; DSP work belongs downstream.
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
            Interlocked.Exchange(ref _isStopping, 0);
            await ReleaseCaptureResourcesAsync().ConfigureAwait(false);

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
            _silenceMonitorTask = Task.Run(() => EmitSilenceFramesAsync(channel.Writer, token), CancellationToken.None);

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
            // WasapiRecorder retains and owns the selected MMDevice until it is disposed.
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
            var frame = new AudioCaptureFrame(
                samples,
                _options.Channels,
                _options.SampleRate,
                DateTimeOffset.UtcNow,
                isSilentPacket: isSilent,
                devicePosition: devicePosition,
                qpcPosition: qpcPosition);

            var now = Stopwatch.GetTimestamp();
            Interlocked.Exchange(ref _lastPacketTimestamp, now);
            Interlocked.Exchange(ref _lastSilenceTimestamp, now);
            Volatile.Read(ref _frames)?.Writer.TryWrite(frame);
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
            "The Windows audio endpoint stopped loopback capture unexpectedly.");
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
                    _options.SampleRate,
                    _options.Channels,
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
                await recorder.DisposeAsync().ConfigureAwait(false);
            }
            finally
            {
                // The recorder is disposed even if the native endpoint reports an error while stopping.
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
