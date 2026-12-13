namespace PulseWall.Audio;

/// <summary>A copied, managed audio packet ready for DSP processing.</summary>
public sealed class AudioCaptureFrame
{
    public AudioCaptureFrame(
        float[] samples,
        int channels,
        int sampleRate,
        DateTimeOffset capturedAt,
        bool isSilentPacket = false,
        bool isSyntheticSilence = false,
        long devicePosition = 0,
        long qpcPosition = 0)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (channels <= 0) throw new ArgumentOutOfRangeException(nameof(channels));
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
        if (samples.Length % channels != 0)
            throw new ArgumentException("Sample count must be divisible by channel count.", nameof(samples));

        Samples = samples;
        Channels = channels;
        SampleRate = sampleRate;
        CapturedAt = capturedAt;
        IsSilentPacket = isSilentPacket;
        IsSyntheticSilence = isSyntheticSilence;
        DevicePosition = devicePosition;
        QpcPosition = qpcPosition;
    }

    public ReadOnlyMemory<float> Samples { get; }
    public int Channels { get; }
    public int SampleRate { get; }
    public DateTimeOffset CapturedAt { get; }
    public bool IsSilentPacket { get; }
    public bool IsSyntheticSilence { get; }
    public long DevicePosition { get; }
    public long QpcPosition { get; }

    internal static AudioCaptureFrame CreateSilence(int sampleRate, int channels, DateTimeOffset capturedAt)
    {
        // A short all-zero packet is enough to tell the DSP pipeline that the output has gone quiet.
        var samples = new float[512 * channels];
        return new AudioCaptureFrame(samples, channels, sampleRate, capturedAt, isSilentPacket: true, isSyntheticSilence: true);
    }
}
