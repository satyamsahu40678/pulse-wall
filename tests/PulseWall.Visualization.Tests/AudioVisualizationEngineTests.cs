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

        var capturedAt = DateTimeOffset.UtcNow;
        var frame = new AudioCaptureFrame(samples, 2, sampleRate, capturedAt);
        engine.ProcessFrame(frame);
        engine.Tick(TimeSpan.FromMilliseconds(100), capturedAt.AddMilliseconds(100));

        var snapshot = engine.GetSnapshot();
        Assert.False(snapshot.IsIdle);
        Assert.True(snapshot.Rms > 0.1f);
        Assert.Contains(snapshot.Bands, level => level > 0.1f);
    }

    [Fact]
    public void QuietTimeoutReturnsEngineToIdleMode()
    {
        var engine = new AudioVisualizationEngine();
        var now = DateTimeOffset.UtcNow.AddMilliseconds(100);
        var samples = new float[4096];
        for (var index = 0; index < samples.Length; index++)
            samples[index] = 0.7f * MathF.Sin(2f * MathF.PI * 440f * index / 48_000f);

        engine.ProcessFrame(new AudioCaptureFrame(samples, 1, 48_000, now));
        engine.Tick(TimeSpan.FromMilliseconds(100), now.AddMilliseconds(100));
        Assert.False(engine.GetSnapshot().IsIdle);

        for (var step = 1; step <= 150; step++)
            engine.Tick(TimeSpan.FromMilliseconds(16), now.AddMilliseconds(100 + (step * 16)));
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
        engine.Tick(TimeSpan.FromMilliseconds(100), now.AddMilliseconds(100));

        var silence = new AudioCaptureFrame(new float[1024], 2, 48_000, now.AddMilliseconds(300), isSilentPacket: true, isSyntheticSilence: true);
        engine.ProcessFrame(silence);
        for (var step = 1; step <= 150; step++)
            engine.Tick(TimeSpan.FromMilliseconds(16), now.AddMilliseconds(100 + (step * 16)));

        Assert.True(engine.GetSnapshot().IsIdle);
    }

    [Fact]
    public void AudioAndAmbientBandsBlendWithoutAnAbruptModeSwitch()
    {
        var engine = new AudioVisualizationEngine();
        var capturedAt = DateTimeOffset.UtcNow;
        var samples = new float[4096 * 2];
        for (var index = 0; index < samples.Length / 2; index++)
        {
            var value = 0.65f * MathF.Sin(2f * MathF.PI * 440f * index / 48_000f);
            samples[index * 2] = value;
            samples[(index * 2) + 1] = value;
        }

        engine.ProcessFrame(new AudioCaptureFrame(samples, 2, 48_000, capturedAt));
        engine.Tick(TimeSpan.FromMilliseconds(50), capturedAt.AddMilliseconds(50));
        var fadeIn = engine.GetSnapshot().AudioBlend;

        engine.Tick(TimeSpan.FromMilliseconds(50), capturedAt.AddMilliseconds(100));
        var strongerAudio = engine.GetSnapshot().AudioBlend;
        Assert.InRange(fadeIn, 0f, 1f);
        Assert.True(strongerAudio > fadeIn);
        Assert.True(strongerAudio < 1f);

        engine.Tick(TimeSpan.FromMilliseconds(300), capturedAt.AddMilliseconds(400));
        var fadeOut = engine.GetSnapshot();
        Assert.True(fadeOut.AudioBlend < strongerAudio);
        Assert.True(fadeOut.AudioBlend > 0f);
        Assert.False(fadeOut.IsIdle);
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
