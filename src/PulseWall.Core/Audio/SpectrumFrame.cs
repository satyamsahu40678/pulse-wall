namespace PulseWall.Core.Audio;

/// <summary>A single analyzed audio frame.</summary>
public sealed class SpectrumFrame
{
    private readonly float[] _bands;

    internal SpectrumFrame(float[] bands, float rms, float peak, bool isSilent, int sampleRate, DateTimeOffset capturedAt)
    {
        _bands = bands;
        Rms = rms;
        Peak = peak;
        IsSilent = isSilent;
        SampleRate = sampleRate;
        CapturedAt = capturedAt;
    }

    public ReadOnlyMemory<float> Bands => _bands;
    public float Rms { get; }
    public float Peak { get; }
    public bool IsSilent { get; }
    public int SampleRate { get; }
    public DateTimeOffset CapturedAt { get; }
}
