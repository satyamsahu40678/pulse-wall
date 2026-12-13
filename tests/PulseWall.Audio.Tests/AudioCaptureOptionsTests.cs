using PulseWall.Audio;

namespace PulseWall.Audio.Tests;

public sealed class AudioCaptureOptionsTests
{
    [Fact]
    public async Task DefaultOptionsAreAccepted()
    {
        await using var capture = new WasapiLoopbackCaptureService(new AudioCaptureOptions());
        Assert.Equal(AudioCaptureState.Stopped, capture.State);
    }

    [Theory]
    [InlineData(8_000)]
    [InlineData(384_000)]
    public void RejectsUnsupportedSampleRates(int sampleRate)
    {
        var options = new AudioCaptureOptions { SampleRate = sampleRate };
        Assert.Throws<ArgumentOutOfRangeException>(() => new WasapiLoopbackCaptureService(options));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void RejectsChannelCountsOtherThanMonoOrStereo(int channels)
    {
        var options = new AudioCaptureOptions { Channels = channels };
        Assert.Throws<ArgumentOutOfRangeException>(() => new WasapiLoopbackCaptureService(options));
    }

    [Fact]
    public void RejectsBlankExplicitDeviceIds()
    {
        var options = new AudioCaptureOptions { DeviceId = " " };
        Assert.Throws<ArgumentException>(() => new WasapiLoopbackCaptureService(options));
    }
}
