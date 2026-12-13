using PulseWall.Audio;

namespace PulseWall.Audio.Tests;

public sealed class AudioCaptureOptionsTests
{
    [Fact]
    public void DefaultOptionsAreAccepted()
    {
        var options = new AudioCaptureOptions();

        var exception = Record.Exception(() => options.ValidateForTest());

        Assert.Null(exception);
    }

    [Theory]
    [InlineData(8_000)]
    [InlineData(384_000)]
    public void RejectsUnsupportedSampleRates(int sampleRate)
    {
        var options = new AudioCaptureOptions { SampleRate = sampleRate };
        Assert.Throws<ArgumentOutOfRangeException>(() => options.ValidateForTest());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void RejectsChannelCountsOtherThanMonoOrStereo(int channels)
    {
        var options = new AudioCaptureOptions { Channels = channels };
        Assert.Throws<ArgumentOutOfRangeException>(() => options.ValidateForTest());
    }

    [Fact]
    public void RejectsBlankExplicitDeviceIds()
    {
        var options = new AudioCaptureOptions { DeviceId = " " };
        Assert.Throws<ArgumentException>(() => options.ValidateForTest());
    }
}

internal static class AudioCaptureOptionsTestExtensions
{
    public static void ValidateForTest(this AudioCaptureOptions options)
    {
        var constructor = typeof(WasapiLoopbackCaptureService)
            .GetConstructor(new[] { typeof(AudioCaptureOptions) });
        Assert.NotNull(constructor);
        _ = constructor!.Invoke(new object[] { options });
    }
}
