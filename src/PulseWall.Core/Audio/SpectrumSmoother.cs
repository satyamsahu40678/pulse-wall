namespace PulseWall.Core.Audio;

/// <summary>Applies separate attack and release response times to spectrum bands.</summary>
public sealed class SpectrumSmoother
{
    private readonly float[] _levels;

    public SpectrumSmoother(int bandCount, TimeSpan? attack = null, TimeSpan? release = null)
    {
        if (bandCount is < 1 or > 512)
            throw new ArgumentOutOfRangeException(nameof(bandCount));
        Attack = attack ?? TimeSpan.FromMilliseconds(45);
        Release = release ?? TimeSpan.FromMilliseconds(240);
        if (Attack <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(attack));
        if (Release <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(release));
        _levels = new float[bandCount];
    }

    public int BandCount => _levels.Length;
    public TimeSpan Attack { get; }
    public TimeSpan Release { get; }

    /// <summary>The returned memory is overwritten by the next call to Process.</summary>
    public ReadOnlyMemory<float> Process(ReadOnlySpan<float> targetBands, TimeSpan elapsed)
    {
        if (targetBands.Length != _levels.Length)
            throw new ArgumentException("Target band count must match the smoother band count.", nameof(targetBands));
        if (elapsed < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(elapsed));

        for (var i = 0; i < _levels.Length; i++)
        {
            var target = float.IsFinite(targetBands[i]) ? Math.Clamp(targetBands[i], 0f, 1f) : 0f;
            var tau = target > _levels[i] ? Attack.TotalSeconds : Release.TotalSeconds;
            var blend = 1d - Math.Exp(-elapsed.TotalSeconds / tau);
            _levels[i] += (target - _levels[i]) * (float)blend;
        }

        return _levels;
    }

    public void Reset() => Array.Clear(_levels);
}
