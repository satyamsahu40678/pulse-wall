namespace PulseWall.Core.Audio;

/// <summary>Creates a calm, continuously moving spectrum when no system audio is present.</summary>
public sealed class IdleSpectrumGenerator
{
    private readonly float[] _bands;
    private double _phase;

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

        _phase = (_phase + elapsed.TotalSeconds * 0.72d) % (Math.PI * 2d);
        for (var i = 0; i < _bands.Length; i++)
        {
            var position = i / (double)(_bands.Length - 1);
            var slowWave = Math.Sin(_phase + (position * Math.PI * 2.2d));
            var secondaryWave = Math.Sin((_phase * 0.57d) - (position * Math.PI * 3.4d));
            var centerBias = 1d - (Math.Abs(position - 0.5d) * 1.35d);
            var level = 0.085d + (0.075d * slowWave) + (0.035d * secondaryWave);
            _bands[i] = (float)Math.Clamp(level * Math.Max(0.2d, centerBias), 0.025d, 0.24d);
        }

        return _bands;
    }
}
