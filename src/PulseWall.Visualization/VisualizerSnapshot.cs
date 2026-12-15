namespace PulseWall.Visualization;

/// <summary>An immutable copy of the current visualizer state for the renderer.</summary>
public sealed class VisualizerSnapshot
{
    public VisualizerSnapshot(
        float[] bands,
        float[] waveform,
        float rms,
        float peak,
        bool isIdle,
        float audioBlend,
        DateTimeOffset updatedAt)
    {
        Bands = bands ?? throw new ArgumentNullException(nameof(bands));
        Waveform = waveform ?? throw new ArgumentNullException(nameof(waveform));
        Rms = rms;
        Peak = peak;
        IsIdle = isIdle;
        AudioBlend = Math.Clamp(audioBlend, 0f, 1f);
        UpdatedAt = updatedAt;
    }

    public float[] Bands { get; }
    public float[] Waveform { get; }
    public float Rms { get; }
    public float Peak { get; }
    public bool IsIdle { get; }
    /// <summary>0 is ambient animation, 1 is fully audio-reactive.</summary>
    public float AudioBlend { get; }
    public DateTimeOffset UpdatedAt { get; }
}
