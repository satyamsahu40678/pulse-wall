using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace PulseWall.Audio;

/// <summary>
/// Monitors every active Windows render endpoint and forwards audio from the endpoint
/// that is currently producing sound. This avoids binding the visualizer to one manually
/// selected speaker/headphone and naturally follows output-device changes.
/// </summary>
public sealed class MultiEndpointLoopbackCaptureService : IAsyncDisposable
{
    private static readonly TimeSpan DeviceRefreshInterval = TimeSpan.FromMilliseconds(750);
    private static readonly TimeSpan EndpointSwitchSilence = TimeSpan.FromMilliseconds(180);
    private static readonly TimeSpan RoutedSilenceFrameInterval = TimeSpan.FromMilliseconds(40);
    private static readonly TimeSpan RoutedPacketMaxAge = TimeSpan.FromMilliseconds(250);
    private const float AudibleThreshold = 0.0005f;

    private readonly AudioOutputDeviceCatalog _catalog = new();
    private readonly AudioCaptureOptions _options;
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private readonly Dictionary<string, EndpointCapture> _endpoints = new(StringComparer.OrdinalIgnoreCase);

    private Channel<RoutedFrame>? _frames;
    private CancellationTokenSource? _runCancellation;
    private Task? _deviceMonitorTask;
    private string? _activeDeviceId;
    private DateTimeOffset _activeDeviceLastAudibleAt = DateTimeOffset.MinValue;
    private float _activeDeviceRms;
    private bool _activeDeviceIsSilent = true;
    private int _activeDeviceSampleRate;
    private int _activeDeviceChannels;
    private long _packetsReceived;
    private long _lastPacketUtcTicks;
    private long _lastRmsBits;
    private int _activeEndpointCount;
    private int _isDisposed;
    private string? _lastError;

    public MultiEndpointLoopbackCaptureService(AudioCaptureOptions? options = null)
    {
        _options = options ?? new AudioCaptureOptions();
        // Endpoint IDs are supplied per recorder, so this shared template must be device-neutral.
        (_options with { DeviceId = null }).Validate();
    }

    public AudioCaptureState State =>
        Volatile.Read(ref _isDisposed) != 0
            ? AudioCaptureState.Disposed
            : ActiveEndpointCount > 0
                ? AudioCaptureState.Capturing
                : _runCancellation is not null && LastError is not null
                    ? AudioCaptureState.Faulted
                    : _runCancellation is not null
                        ? AudioCaptureState.Starting
                        : AudioCaptureState.Stopped;

    public int ActiveEndpointCount => Volatile.Read(ref _activeEndpointCount);
    public long PacketsReceived => Interlocked.Read(ref _packetsReceived);
    public string? ActiveDeviceName { get; private set; }
    public string? LastError => Volatile.Read(ref _lastError);
    public float LastPacketRms => (float)BitConverter.Int64BitsToDouble(Interlocked.Read(ref _lastRmsBits));
    public DateTimeOffset? LastPacketAtUtc
    {
        get
        {
            var ticks = Interlocked.Read(ref _lastPacketUtcTicks);
            return ticks == 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero);
        }
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            if (_runCancellation is not null)
                return;

            _frames = Channel.CreateBounded<RoutedFrame>(new BoundedChannelOptions(128)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = false,
                AllowSynchronousContinuations = false
            });
            _runCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _activeDeviceId = null;
            _activeDeviceLastAudibleAt = DateTimeOffset.MinValue;
            _activeDeviceRms = 0f;
            _activeDeviceIsSilent = true;
            _activeDeviceSampleRate = _options.SampleRate;
            _activeDeviceChannels = _options.Channels;
            Interlocked.Exchange(ref _packetsReceived, 0);
            Interlocked.Exchange(ref _lastPacketUtcTicks, 0);
            Interlocked.Exchange(ref _lastRmsBits, BitConverter.DoubleToInt64Bits(0d));

            await ReconcileEndpointsCoreAsync(_runCancellation.Token).ConfigureAwait(false);
            _deviceMonitorTask = Task.Run(
                () => MonitorDevicesAsync(_runCancellation.Token),
                CancellationToken.None);
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    public async IAsyncEnumerable<AudioCaptureFrame> ReadFramesAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var channel = Volatile.Read(ref _frames)
            ?? throw new InvalidOperationException("Start audio monitoring before reading frames.");

        // Keep one silence clock for the selected audible route. Inactive endpoints
        // no longer flood the shared queue with their own synthetic silence packets.
        using var silenceTimer = new PeriodicTimer(RoutedSilenceFrameInterval);
        var channelReady = channel.Reader.WaitToReadAsync(cancellationToken).AsTask();
        var silenceTick = silenceTimer.WaitForNextTickAsync(cancellationToken).AsTask();

        while (true)
        {
            var completed = await Task.WhenAny(channelReady, silenceTick).ConfigureAwait(false);

            if (completed == channelReady)
            {
                if (!await channelReady.ConfigureAwait(false))
                    yield break;

                while (channel.Reader.TryRead(out var routed))
                {
                    if (TryRouteAudibleFrame(routed, out var audioFrame))
                        yield return audioFrame;
                }

                channelReady = channel.Reader.WaitToReadAsync(cancellationToken).AsTask();
            }

            if (completed == silenceTick)
            {
                if (!await silenceTick.ConfigureAwait(false))
                    yield break;

                if (TryCreateRouteSilenceFrame(out var silenceFrame))
                    yield return silenceFrame;

                silenceTick = silenceTimer.WaitForNextTickAsync(cancellationToken).AsTask();
            }
        }
    }

    private bool TryRouteAudibleFrame(RoutedFrame routed, out AudioCaptureFrame frame)
    {
        frame = null!;
        if (routed.Rms < AudibleThreshold)
            return false;

        // Use dequeue time for endpoint staleness so packets arriving slightly
        // out of order from independent WASAPI readers cannot move the route clock back.
        // Drop old queued audio rather than replaying it after a route handoff.
        var now = DateTimeOffset.UtcNow;
        if (now - routed.Frame.CapturedAt > RoutedPacketMaxAge)
            return false;

        var isCurrentEndpoint = string.Equals(
            _activeDeviceId, routed.DeviceId, StringComparison.OrdinalIgnoreCase);
        var activeIsStale = _activeDeviceLastAudibleAt == DateTimeOffset.MinValue ||
                            now - _activeDeviceLastAudibleAt >= EndpointSwitchSilence;

        var shouldSwitch = _activeDeviceId is null ||
                           isCurrentEndpoint ||
                           _activeDeviceIsSilent ||
                           activeIsStale ||
                           routed.Rms > Math.Max(AudibleThreshold * 2f, _activeDeviceRms * 1.8f);

        if (!shouldSwitch)
            return false;

        _activeDeviceId = routed.DeviceId;
        _activeDeviceLastAudibleAt = now;
        _activeDeviceRms = routed.Rms;
        _activeDeviceIsSilent = false;
        _activeDeviceSampleRate = routed.Frame.SampleRate;
        _activeDeviceChannels = routed.Frame.Channels;
        ActiveDeviceName = routed.DeviceName;
        Interlocked.Exchange(ref _lastPacketUtcTicks, now.UtcTicks);
        Interlocked.Exchange(ref _lastRmsBits, BitConverter.DoubleToInt64Bits(routed.Rms));
        frame = routed.Frame;
        return true;
    }

    private bool TryCreateRouteSilenceFrame(out AudioCaptureFrame frame)
    {
        frame = null!;
        if (_activeDeviceId is null ||
            _activeDeviceIsSilent ||
            _activeDeviceLastAudibleAt == DateTimeOffset.MinValue)
            return false;

        var now = DateTimeOffset.UtcNow;
        if (now - _activeDeviceLastAudibleAt < EndpointSwitchSilence)
            return false;

        // Emit exactly one explicit silence marker after the active stream goes quiet.
        // A new audible endpoint can then take over without restarting the DSP engine.
        _activeDeviceIsSilent = true;
        Interlocked.Exchange(ref _lastRmsBits, BitConverter.DoubleToInt64Bits(0d));
        frame = AudioCaptureFrame.CreateSilence(_activeDeviceSampleRate, _activeDeviceChannels, now);
        return true;
    }
    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        if (Volatile.Read(ref _isDisposed) != 0)
            return;

        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var runCancellation = _runCancellation;
            if (runCancellation is null)
                return;

            _runCancellation = null;
            runCancellation.Cancel();

            var monitor = _deviceMonitorTask;
            _deviceMonitorTask = null;
            if (monitor is not null)
            {
                try { await monitor.ConfigureAwait(false); }
                catch (OperationCanceledException) { }
            }

            foreach (var entry in _endpoints.Values.ToArray())
                await StopEndpointAsync(entry).ConfigureAwait(false);

            _endpoints.Clear();
            Volatile.Write(ref _activeEndpointCount, 0);
            _frames?.Writer.TryComplete();
            _frames = null;
            runCancellation.Dispose();
            _activeDeviceId = null;
            _activeDeviceLastAudibleAt = DateTimeOffset.MinValue;
            ActiveDeviceName = null;
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    private async Task MonitorDevicesAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(DeviceRefreshInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                try
                {
                    await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
                    try
                    {
                        if (_runCancellation is null)
                            return;
                        await ReconcileEndpointsCoreAsync(cancellationToken).ConfigureAwait(false);
                    }
                    finally
                    {
                        _lifecycleGate.Release();
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception exception)
                {
                    Volatile.Write(ref _lastError, exception.Message);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Expected when monitoring is stopped.
        }
    }

    private async Task ReconcileEndpointsCoreAsync(CancellationToken cancellationToken)
    {
        var devices = _catalog.GetActiveOutputDevices();
        var activeIds = devices.Select(device => device.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in _endpoints.Values.ToArray())
        {
            if (!activeIds.Contains(entry.Device.Id) || entry.Capture.State == AudioCaptureState.Faulted)
            {
                _endpoints.Remove(entry.Device.Id);
                await StopEndpointAsync(entry).ConfigureAwait(false);
            }
        }

        var errors = new List<string>();
        foreach (var device in devices)
        {
            if (_endpoints.ContainsKey(device.Id))
                continue;

            cancellationToken.ThrowIfCancellationRequested();
            // MultiEndpoint owns the route-level silence timer. Keep each WASAPI
            // recorder's own synthetic-silence timer dormant to avoid needless
            // per-device allocations while idle.
            var capture = new WasapiLoopbackCaptureService(_options with
            {
                DeviceId = device.Id,
                SilenceTimeoutMilliseconds = 2_000,
                SilenceFrameIntervalMilliseconds = 250
            });
            try
            {
                await capture.StartAsync(cancellationToken).ConfigureAwait(false);
                var endpointCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                var entry = new EndpointCapture(device, capture, endpointCancellation);
                _endpoints.Add(device.Id, entry);
                entry.ReaderTask = Task.Run(
                    () => ReadEndpointAsync(entry, endpointCancellation.Token),
                    CancellationToken.None);
            }
            catch (Exception exception)
            {
                errors.Add($"{device.Name}: {exception.Message}");
                await capture.DisposeAsync().ConfigureAwait(false);
            }
        }

        Volatile.Write(ref _activeEndpointCount, _endpoints.Count);
        Volatile.Write(ref _lastError, _endpoints.Count > 0
            ? null
            : errors.Count > 0
                ? string.Join(" | ", errors)
                : devices.Count == 0
                    ? "No active Windows audio output devices were found."
                    : "PulseWall could not open any active Windows audio output device.");
    }

    private async Task ReadEndpointAsync(EndpointCapture entry, CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var frame in entry.Capture.ReadFramesAsync(cancellationToken).ConfigureAwait(false))
            {
                // Inactive outputs may continuously produce silence. Discard those
                // packets here; one central route timer emits silence only for the
                // currently selected audible endpoint.
                if (frame.IsSyntheticSilence || frame.IsSilentPacket)
                    continue;

                var rms = CalculateRms(frame);
                if (rms < AudibleThreshold)
                    continue;

                Interlocked.Increment(ref _packetsReceived);
                var routed = new RoutedFrame(entry.Device.Id, entry.Device.Name, frame, rms);
                Volatile.Read(ref _frames)?.Writer.TryWrite(routed);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Expected when an endpoint is removed or the whole monitor stops.
        }
        catch (Exception exception)
        {
            Volatile.Write(ref _lastError, $"{entry.Device.Name}: {exception.Message}");
        }
    }

    private static float CalculateRms(AudioCaptureFrame frame)
    {
        var samples = frame.Samples.Span;
        if (samples.Length == 0)
            return 0f;

        double sumSquares = 0d;
        foreach (var sample in samples)
        {
            if (float.IsFinite(sample))
                sumSquares += sample * sample;
        }

        return (float)Math.Sqrt(sumSquares / samples.Length);
    }

    private static async Task StopEndpointAsync(EndpointCapture entry)
    {
        entry.Cancellation.Cancel();
        try { await entry.Capture.StopAsync().ConfigureAwait(false); }
        catch { /* Dispose still releases the native endpoint. */ }
        await entry.Capture.DisposeAsync().ConfigureAwait(false);

        if (entry.ReaderTask is not null)
        {
            try { await entry.ReaderTask.ConfigureAwait(false); }
            catch (OperationCanceledException) { }
        }

        entry.Cancellation.Dispose();
    }

    private void ThrowIfDisposed()
    {
        if (Volatile.Read(ref _isDisposed) != 0)
            throw new ObjectDisposedException(nameof(MultiEndpointLoopbackCaptureService));
    }

    public async ValueTask DisposeAsync()
    {
        if (Volatile.Read(ref _isDisposed) != 0)
            return;

        await StopAsync().ConfigureAwait(false);
        Interlocked.Exchange(ref _isDisposed, 1);
    }

    private sealed class EndpointCapture(
        AudioOutputDevice device,
        WasapiLoopbackCaptureService capture,
        CancellationTokenSource cancellation)
    {
        public AudioOutputDevice Device { get; } = device;
        public WasapiLoopbackCaptureService Capture { get; } = capture;
        public CancellationTokenSource Cancellation { get; } = cancellation;
        public Task? ReaderTask { get; set; }
    }

    private sealed record RoutedFrame(
        string DeviceId,
        string DeviceName,
        AudioCaptureFrame Frame,
        float Rms);
}
