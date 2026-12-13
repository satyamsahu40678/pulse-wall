namespace PulseWall.Core.Audio;

/// <summary>Controls the frequency analysis performed for each audio frame.</summary>
public sealed record SpectrumAnalyzerOptions
{
    public int FftSize { get; init; } = 2048;
    public int BandCount { get; init; } = 64;
    public float MinFrequencyHz { get; init; } = 30f;
    public float MaxFrequencyHz { get; init; } = 16_000f;
    public float FloorDb { get; init; } = -72f;
    public float SilenceThreshold { get; init; } = 0.0001f;

    internal void Validate()
    {
        if (FftSize is < 256 or > 32_768 || (FftSize & (FftSize - 1)) != 0)
            throw new ArgumentOutOfRangeException(nameof(FftSize), "FFT size must be a power of two between 256 and 32768.");
        if (BandCount is < 8 or > 256)
            throw new ArgumentOutOfRangeException(nameof(BandCount), "Band count must be between 8 and 256.");
        if (!float.IsFinite(MinFrequencyHz) || MinFrequencyHz <= 0f)
            throw new ArgumentOutOfRangeException(nameof(MinFrequencyHz));
        if (!float.IsFinite(MaxFrequencyHz) || MaxFrequencyHz <= MinFrequencyHz)
            throw new ArgumentOutOfRangeException(nameof(MaxFrequencyHz));
        if (!float.IsFinite(FloorDb) || FloorDb >= 0f)
            throw new ArgumentOutOfRangeException(nameof(FloorDb));
        if (!float.IsFinite(SilenceThreshold) || SilenceThreshold < 0f)
            throw new ArgumentOutOfRangeException(nameof(SilenceThreshold));
    }
}
