using System.Runtime.InteropServices;

namespace PulseWall.Audio;

/// <summary>Copies the float32 little-endian packets requested from the WASAPI shared engine.</summary>
public static class PcmFloat32Converter
{
    public static float[] Copy(ReadOnlySpan<byte> buffer, bool isSilent)
    {
        if (buffer.Length % sizeof(float) != 0)
            throw new ArgumentException("Float32 audio data must be aligned to four-byte samples.", nameof(buffer));

        var sampleCount = buffer.Length / sizeof(float);
        var samples = new float[sampleCount];

        // WASAPI may mark a packet silent while leaving its backing memory undefined.
        // Never expose stale native buffer contents for a silent packet.
        if (isSilent || sampleCount == 0)
            return samples;

        if (!BitConverter.IsLittleEndian)
            throw new PlatformNotSupportedException("WASAPI float32 samples are expected in little-endian byte order.");

        MemoryMarshal.Cast<byte, float>(buffer).CopyTo(samples);
        return samples;
    }
}
