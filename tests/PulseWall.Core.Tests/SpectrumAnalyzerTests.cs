using PulseWall.Core.Audio;

namespace PulseWall.Core.Tests;

public sealed class SpectrumAnalyzerTests
{
    [Fact]
    public void SilenceProducesZeroBands()
    {
        var analyzer = new SpectrumAnalyzer();
        var frame = analyzer.Analyze(new float[2048], 1, 48_000);
        Assert.True(frame.IsSilent);
        Assert.All(frame.Bands.ToArray(), value => Assert.Equal(0f, value));
    }

    [Fact]
    public void SineWaveProducesEnergyNearItsFrequency()
    {
        const int sampleRate = 48_000;
        const int fftSize = 4096;
        const float toneFrequency = 440f;
        var analyzer = new SpectrumAnalyzer(new SpectrumAnalyzerOptions
        {
            FftSize = fftSize,
            BandCount = 64,
            MinFrequencyHz = 30f,
            MaxFrequencyHz = 18_000f
        });

        var samples = new float[fftSize];
        for (var i = 0; i < samples.Length; i++)
            samples[i] = 0.8f * MathF.Sin(2f * MathF.PI * toneFrequency * i / sampleRate);

        var frame = analyzer.Analyze(samples, 1, sampleRate);
        var bands = frame.Bands.ToArray();
        var peakBand = Array.IndexOf(bands, bands.Max());
        var peakFrequency = analyzer.GetBandCenterFrequencyHz(peakBand, sampleRate);

        Assert.False(frame.IsSilent);
        Assert.InRange(peakFrequency, 330f, 590f);
        Assert.True(bands[peakBand] > 0.25f);
    }

    [Fact]
    public void StereoSamplesAreDownmixedToMono()
    {
        var analyzer = new SpectrumAnalyzer(new SpectrumAnalyzerOptions { FftSize = 1024 });
        var stereo = new float[1024 * 2];
        for (var i = 0; i < 1024; i++)
        {
            var sample = 0.5f * MathF.Sin(2f * MathF.PI * 220f * i / 48_000f);
            stereo[i * 2] = sample;
            stereo[(i * 2) + 1] = sample;
        }

        var frame = analyzer.Analyze(stereo, 2, 48_000);
        Assert.False(frame.IsSilent);
        Assert.InRange(frame.Peak, 0.45f, 0.55f);
    }

    [Fact]
    public void EmptyInputProducesSilence()
    {
        var analyzer = new SpectrumAnalyzer();
        var frame = analyzer.Analyze(ReadOnlySpan<float>.Empty, 2, 44_100);
        Assert.True(frame.IsSilent);
        Assert.Equal(64, frame.Bands.Length);
    }

    [Fact]
    public void InvalidInterleavedSampleLengthIsRejected()
    {
        var analyzer = new SpectrumAnalyzer();
        Assert.Throws<ArgumentException>(() => analyzer.Analyze(new float[5], 2, 48_000));
    }

    [Fact]
    public void NonFiniteSamplesAreIgnored()
    {
        var analyzer = new SpectrumAnalyzer(new SpectrumAnalyzerOptions { FftSize = 256 });
        var samples = new float[256];
        samples[0] = float.NaN;
        samples[1] = float.PositiveInfinity;

        var frame = analyzer.Analyze(samples, 1, 48_000);
        Assert.True(frame.IsSilent);
    }
}
