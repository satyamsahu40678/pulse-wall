using System.Runtime.InteropServices;
using PulseWall.Audio;

namespace PulseWall.Audio.Tests;

public sealed class PcmFloat32ConverterTests
{
    [Fact]
    public void CopiesFloat32SamplesWithoutChangingValues()
    {
        var source = new[] { -1f, -0.25f, 0f, 0.5f, 1f };
        var bytes = MemoryMarshal.AsBytes(source.AsSpan()).ToArray();

        var actual = PcmFloat32Converter.Copy(bytes, isSilent: false);

        Assert.Equal(source, actual);
    }

    [Fact]
    public void SilentPacketAlwaysBecomesZeroes()
    {
        var source = new[] { 0.2f, -0.8f, 0.95f };
        var bytes = MemoryMarshal.AsBytes(source.AsSpan()).ToArray();

        var actual = PcmFloat32Converter.Copy(bytes, isSilent: true);

        Assert.Equal(new float[3], actual);
    }

    [Fact]
    public void RejectsMisalignedFloat32Buffer()
    {
        Assert.Throws<ArgumentException>(() => PcmFloat32Converter.Copy(new byte[7], isSilent: false));
    }

    [Fact]
    public void EmptyBufferProducesEmptySamples()
    {
        Assert.Empty(PcmFloat32Converter.Copy(ReadOnlySpan<byte>.Empty, isSilent: false));
    }
}
