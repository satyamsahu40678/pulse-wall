namespace PulseWall.Audio;

/// <summary>Configuration for system-output loopback capture.</summary>
public sealed record AudioCaptureOptions
{
    /// <summary>Optional Core Audio endpoint ID. Null captures the default render endpoint.</summary>
    public string? DeviceId { get; init; }

    /// <summary>PulseWall requests a float32 stream at this sample rate.</summary>
    public int SampleRate { get; init; } = 48_000;

    /// <summary>One or two channels. The shared audio engine performs the conversion.</summary>
    public int Channels { get; init; } = 2;

    /// <summary>WASAPI shared-mode buffer length. Lower values improve responsiveness.</summary>
    public int BufferLengthMilliseconds { get; init; } = 60;

    /// <summary>How long without a packet before silence frames are generated.</summary>
    public int SilenceTimeoutMilliseconds { get; init; } = 140;

    /// <summary>Cadence for generated silence frames after the timeout.</summary>
    public int SilenceFrameIntervalMilliseconds { get; init; } = 40;

    /// <summary>Bounded queue capacity. Oldest frames are discarded if a consumer falls behind.</summary>
    public int QueueCapacity { get; init; } = 8;

    internal void Validate()
    {
        if (SampleRate is < 22_050 or > 192_000)
            throw new ArgumentOutOfRangeException(nameof(SampleRate));
        if (Channels is < 1 or > 2)
            throw new ArgumentOutOfRangeException(nameof(Channels));
        if (BufferLengthMilliseconds is < 20 or > 500)
            throw new ArgumentOutOfRangeException(nameof(BufferLengthMilliseconds));
        if (SilenceTimeoutMilliseconds is < 50 or > 2_000)
            throw new ArgumentOutOfRangeException(nameof(SilenceTimeoutMilliseconds));
        if (SilenceFrameIntervalMilliseconds is < 20 or > 250)
            throw new ArgumentOutOfRangeException(nameof(SilenceFrameIntervalMilliseconds));
        if (QueueCapacity is < 2 or > 128)
            throw new ArgumentOutOfRangeException(nameof(QueueCapacity));
        if (DeviceId is not null && string.IsNullOrWhiteSpace(DeviceId))
            throw new ArgumentException("Device ID must be null or a non-empty endpoint ID.", nameof(DeviceId));
    }
}
