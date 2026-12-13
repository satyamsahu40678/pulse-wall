using PulseWall.Core.Audio;

namespace PulseWall.Core.Tests;

public sealed class SpectrumSmootherTests
{
    [Fact]
    public void AttackRisesFasterThanReleaseFalls()
    {
        var smoother = new SpectrumSmoother(1);
        var afterAttack = smoother.Process(new[] { 1f }, TimeSpan.FromMilliseconds(50)).Span[0];
        var afterRelease = smoother.Process(new[] { 0f }, TimeSpan.FromMilliseconds(50)).Span[0];

        Assert.True(afterAttack > 0.5f);
        Assert.True(afterRelease > 0f);
        Assert.True(afterRelease < afterAttack);
        Assert.True(afterAttack > 1f - afterRelease);
    }

    [Fact]
    public void ResetReturnsAllBandsToZero()
    {
        var smoother = new SpectrumSmoother(4);
        smoother.Process(new[] { 1f, 0.8f, 0.5f, 0.2f }, TimeSpan.FromMilliseconds(100));
        smoother.Reset();
        Assert.All(smoother.Process(new float[4], TimeSpan.Zero).ToArray(), value => Assert.Equal(0f, value));
    }

    [Fact]
    public void NonFiniteTargetsAreTreatedAsSilence()
    {
        var smoother = new SpectrumSmoother(1);
        var result = smoother.Process(new[] { float.NaN }, TimeSpan.FromMilliseconds(100));
        Assert.Equal(0f, result.Span[0]);
    }
}
