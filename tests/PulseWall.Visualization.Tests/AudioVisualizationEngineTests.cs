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
        engine.Tick(TimeSpan.FromMilliseconds(60), capturedAt.AddMilliseconds(60));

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
        engine.Tick(TimeSpan.FromMilliseconds(16), now.AddMilliseconds(16));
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
        engine.Tick(TimeSpan.FromMilliseconds(16), now.AddMilliseconds(16));

        var silence = new AudioCaptureFrame(new float[1024], 2, 48_000, now.AddMilliseconds(300), isSilentPacket: true, isSyntheticSilence: true);
        engine.ProcessFrame(silence);
        for (var step = 1; step <= 150; step++)
            engine.Tick(TimeSpan.FromMilliseconds(16), now.AddMilliseconds(300 + (step * 16)));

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
        engine.Tick(TimeSpan.FromMilliseconds(16), capturedAt.AddMilliseconds(16));
        var fadeIn = engine.GetSnapshot().AudioBlend;

        engine.ProcessFrame(new AudioCaptureFrame(samples, 2, 48_000, capturedAt.AddMilliseconds(50)));
        engine.Tick(TimeSpan.FromMilliseconds(16), capturedAt.AddMilliseconds(66));
        var strongerAudio = engine.GetSnapshot().AudioBlend;
        Assert.InRange(fadeIn, 0f, 1f);
        Assert.True(strongerAudio > fadeIn);
        Assert.True(strongerAudio < 1f);

        var quietAt = capturedAt.AddMilliseconds(100);
        engine.ProcessFrame(new AudioCaptureFrame(
            new float[1024],
            2,
            48_000,
            quietAt,
            isSilentPacket: true,
            isSyntheticSilence: true));
        engine.Tick(TimeSpan.FromMilliseconds(16), quietAt.AddMilliseconds(16));
        var fadeOut = engine.GetSnapshot();
        Assert.True(fadeOut.AudioBlend < strongerAudio);
        Assert.True(fadeOut.AudioBlend > 0f);
        Assert.False(fadeOut.IsIdle);
    }

    [Fact]
    public void FirstQuietPacketStartsFadeWithoutAnIdleHold()
    {
        var engine = new AudioVisualizationEngine();
        var start = DateTimeOffset.UtcNow;
        var samples = new float[1024];
        for (var index = 0; index < samples.Length; index++)
            samples[index] = 0.7f * MathF.Sin(2f * MathF.PI * 320f * index / 48_000f);

        for (var step = 0; step < 12; step++)
        {
            var capturedAt = start.AddMilliseconds(step * 32);
            engine.ProcessFrame(new AudioCaptureFrame(samples, 1, 48_000, capturedAt));
            engine.Tick(TimeSpan.FromMilliseconds(16), capturedAt.AddMilliseconds(16));
        }

        var beforeSilence = engine.GetSnapshot().AudioBlend;
        Assert.True(beforeSilence > 0.4f);

        var silenceAt = start.AddMilliseconds(384);
        engine.ProcessFrame(new AudioCaptureFrame(
            new float[512],
            1,
            48_000,
            silenceAt,
            isSilentPacket: true,
            isSyntheticSilence: true));
        engine.Tick(TimeSpan.FromMilliseconds(16), silenceAt.AddMilliseconds(16));

        var firstReleaseFrame = engine.GetSnapshot().AudioBlend;
        Assert.True(firstReleaseFrame < beforeSilence);
        Assert.True(firstReleaseFrame > 0f);
    }

    [Fact]
    public void SwitchingToAnotherAudibleStreamPreservesCurrentBlend()
    {
        var engine = new AudioVisualizationEngine();
        var start = DateTimeOffset.UtcNow;
        var samples = new float[4096];
        for (var index = 0; index < samples.Length; index++)
            samples[index] = 0.65f * MathF.Sin(2f * MathF.PI * 440f * index / 48_000f);

        engine.ProcessFrame(new AudioCaptureFrame(samples, 1, 48_000, start));
        engine.Tick(TimeSpan.FromMilliseconds(16), start.AddMilliseconds(16));
        var beforeSwitch = engine.GetSnapshot().AudioBlend;

        var switchedAt = start.AddMilliseconds(32);
        engine.ProcessFrame(new AudioCaptureFrame(samples, 1, 48_000, switchedAt));
        engine.Tick(TimeSpan.FromMilliseconds(16), switchedAt.AddMilliseconds(16));
        var afterSwitch = engine.GetSnapshot().AudioBlend;

        Assert.True(afterSwitch >= beforeSwitch);
        Assert.True(afterSwitch <= 1f);
    }

    [Fact]
    public void NormalLoopbackPacketJitterDoesNotDropTheAudioBlend()
    {
        var engine = new AudioVisualizationEngine();
        var start = DateTimeOffset.UtcNow;
        var samples = new float[2048 * 2];
        for (var index = 0; index < samples.Length / 2; index++)
        {
            var value = 0.55f * MathF.Sin(2f * MathF.PI * 440f * index / 48_000f);
            samples[index * 2] = value;
            samples[(index * 2) + 1] = value;
        }

        var previousBlend = 0f;
        for (var packet = 0; packet < 5; packet++)
        {
            var capturedAt = start.AddMilliseconds(packet * 120);
            engine.ProcessFrame(new AudioCaptureFrame(samples, 2, 48_000, capturedAt));

            for (var tick = 1; tick <= 7; tick++)
                engine.Tick(TimeSpan.FromMilliseconds(16), capturedAt.AddMilliseconds(tick * 16));

            var currentBlend = engine.GetSnapshot().AudioBlend;
            Assert.True(currentBlend >= previousBlend);
            previousBlend = currentBlend;
        }

        Assert.True(previousBlend > 0.65f);
    }

    [Fact]
    public void LowVolumePcmStillActivatesTheAudioBlend()
    {
        var engine = new AudioVisualizationEngine();
        var capturedAt = DateTimeOffset.UtcNow;
        var samples = new float[2048 * 2];
        for (var index = 0; index < samples.Length / 2; index++)
        {
            var value = 0.0015f * MathF.Sin(2f * MathF.PI * 440f * index / 48_000f);
            samples[index * 2] = value;
            samples[(index * 2) + 1] = value;
        }

        engine.ProcessFrame(new AudioCaptureFrame(samples, 2, 48_000, capturedAt));
        engine.Tick(TimeSpan.FromMilliseconds(16), capturedAt.AddMilliseconds(16));

        var snapshot = engine.GetSnapshot();
        Assert.False(snapshot.IsIdle);
        Assert.True(snapshot.AudioBlend > 0.05f);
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
