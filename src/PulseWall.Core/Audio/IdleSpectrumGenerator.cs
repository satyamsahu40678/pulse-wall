namespace PulseWall.Core.Audio;

/// <summary>
/// Creates a calm ambient spectrum using several incommensurate oscillators.
/// Its motion is continuous and does not snap back at a short repeating phase boundary.
/// </summary>
public sealed class IdleSpectrumGenerator
{
    private readonly float[] _bands;
    private double _time;

    public IdleSpectrumGenerator(int bandCount = 64)
    {
        if (bandCount is < 8 or > 256)
            throw new ArgumentOutOfRangeException(nameof(bandCount));
        _bands = new float[bandCount];
    }

    public int BandCount => _bands.Length;

    /// <summary>The returned memory is overwritten by the next call to Generate.</summary>
    public ReadOnlyMemory<float> Generate(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(elapsed));

        _time += elapsed.TotalSeconds;
        for (var i = 0; i < _bands.Length; i++)
        {
            var position = i / (double)(_bands.Length - 1);
            var slowWave = Math.Sin((_time * 0.31d) + (position * Math.PI * 2.2d));
            var secondaryWave = Math.Sin((_time * 0.187d) - (position * Math.PI * 3.4d));
            var evolvingWave = Math.Sin((_time * 0.113d) + (position * Math.PI * 5.7d)
                                        + Math.Sin((_time * 0.071d) + position * 2.4d) * 0.8d);
            var centerBias = 1d - (Math.Abs(position - 0.5d) * 1.35d);
            var level = 0.085d
                        + (0.060d * slowWave)
                        + (0.027d * secondaryWave)
                        + (0.018d * evolvingWave);
            _bands[i] = (float)Math.Clamp(level * Math.Max(0.2d, centerBias), 0.025d, 0.24d);
        }

        return _bands;
    }
}
