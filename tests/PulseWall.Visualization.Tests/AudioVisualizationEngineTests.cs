using PulseWall.Audio;
using PulseWall.Visualization;

namespace PulseWall.Visualization.Tests;

public sealed class AudioVisualizationEngineTests
{
    [Fact]
    public void StartsInIdleModeWithAnimatedBands()
    {
        var engine = new AudioVisualizationEngine();

        engine.Tick(TimeSpan.FromMilliseconds(16), DateTimeOffset.UtcNow);
        var snapshot = engine.GetSnapshot();

        Assert.True(snapshot.IsIdle);
        Assert.Equal(64, snapshot.Bands.Length);
        Assert.Equal(256, snapshot.Waveform.Length);
        Assert.All(snapshot.Bands, level => Assert.InRange(level, 0f, 1f));
    }

    [Fact]
    public void AudiblePcmMovesEngineIntoLiveMode()
    {
        var engine = new AudioVisualizationEngine();
        const int sampleRate = 48_000;
        var samples = new float[4096 * 2];
        for (var index = 0; index < 4096; index++)
        {
            var value = 0.75f * MathF.Sin(2f * MathF.PI * 440f * index / sampleRate);
            samples[index * 2] = value;
            samples[(index * 2) + 1] = value;
        }

        var frame = new AudioCaptureFrame(samples, 2, sampleRate, DateTimeOffset.UtcNow);
        engine.ProcessFrame(frame);

        var snapshot = engine.GetSnapshot();
        Assert.False(snapshot.IsIdle);
        Assert.True(snapshot.Rms > 0.1f);
        Assert.Contains(snapshot.Bands, level => level > 0.1f);
    }

    [Fact]
    public void QuietTimeoutReturnsEngineToIdleMode()
    {
        var engine = new AudioVisualizationEngine();
        var now = DateTimeOffset.UtcNow;
        var samples = new float[4096];
        for (var index = 0; index < samples.Length; index++)
            samples[index] = 0.7f * MathF.Sin(2f * MathF.PI * 440f * index / 48_000f);

        engine.ProcessFrame(new AudioCaptureFrame(samples, 1, 48_000, now));
        Assert.False(engine.GetSnapshot().IsIdle);

        engine.Tick(TimeSpan.FromMilliseconds(16), now.AddMilliseconds(250));
        Assert.True(engine.GetSnapshot().IsIdle);
    }

    [Fact]
    public void SyntheticSilenceDoesNotKeepEngineInLiveMode()
    {
        var engine = new AudioVisualizationEngine();
        var now = DateTimeOffset.UtcNow;
        var samples = new float[2048];
        for (var index = 0; index < samples.Length; index++)
            samples[index] = 0.7f * MathF.Sin(2f * MathF.PI * 300f * index / 48_000f);
        engine.ProcessFrame(new AudioCaptureFrame(samples, 1, 48_000, now));

        var silence = AudioCaptureFrame.CreateSilenceForTest(48_000, 2, now.AddMilliseconds(300));
        engine.ProcessFrame(silence);

        Assert.True(engine.GetSnapshot().IsIdle);
    }

    [Fact]
    public void SnapshotArraysAreIsolatedFromEngineState()
    {
        var engine = new AudioVisualizationEngine();
        engine.Tick(TimeSpan.FromMilliseconds(20), DateTimeOffset.UtcNow);
        var snapshot = engine.GetSnapshot();
        snapshot.Bands[0] = 99f;

        Assert.NotEqual(99f, engine.GetSnapshot().Bands[0]);
    }
}

internal static class AudioCaptureFrameTestExtensions
{
    public static AudioCaptureFrame CreateSilenceForTest(int sampleRate, int channels, DateTimeOffset capturedAt)
    {
        return new AudioCaptureFrame(
            new float[512 * channels],
            channels,
            sampleRate,
            capturedAt,
            isSilentPacket: true,
            isSyntheticSilence: true);
    }
}
