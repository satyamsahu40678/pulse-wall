using PulseWall.Core.Audio;

namespace PulseWall.Core.Tests;

public sealed class IdleSpectrumGeneratorTests
{
    [Fact]
    public void GeneratesNonZeroValuesWithinSafeRange()
    {
        var generator = new IdleSpectrumGenerator();
        var bands = generator.Generate(TimeSpan.FromMilliseconds(16)).ToArray();
        Assert.Equal(64, bands.Length);
        Assert.All(bands, value => Assert.InRange(value, 0.025f, 0.24f));
    }

    [Fact]
    public void IdleFrameChangesAsTimeAdvances()
    {
        var generator = new IdleSpectrumGenerator();
        var first = generator.Generate(TimeSpan.FromMilliseconds(16)).ToArray();
        var second = generator.Generate(TimeSpan.FromMilliseconds(400)).ToArray();
        Assert.False(first.SequenceEqual(second));
    }

    [Fact]
    public void AmbientSpectrumDoesNotSnapBackOnShortLoopBoundary()
    {
        var generator = new IdleSpectrumGenerator();
        var first = generator.Generate(TimeSpan.FromMilliseconds(16)).ToArray();

        generator.Generate(TimeSpan.FromMinutes(12));
        var later = generator.Generate(TimeSpan.FromMilliseconds(16)).ToArray();

        Assert.False(first.SequenceEqual(later));
        Assert.All(later, value => Assert.InRange(value, 0.025f, 0.24f));
    }
}
