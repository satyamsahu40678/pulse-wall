using System.Numerics;

namespace PulseWall.Core.Audio;

/// <summary>Converts interleaved PCM float samples into normalized logarithmic spectrum bands.</summary>
public sealed class SpectrumAnalyzer
{
    private const double MagnitudeEpsilon = 1e-12;
    private readonly SpectrumAnalyzerOptions _options;

    public SpectrumAnalyzer(SpectrumAnalyzerOptions? options = null)
    {
        _options = options ?? new SpectrumAnalyzerOptions();
        _options.Validate();
    }

    public int FftSize => _options.FftSize;
    public int BandCount => _options.BandCount;

    /// <summary>Analyzes the most recent FFT window after downmixing the source to mono.</summary>
    public SpectrumFrame Analyze(ReadOnlySpan<float> interleavedSamples, int channelCount, int sampleRate)
    {
        if (channelCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(channelCount));
        if (sampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        if (interleavedSamples.Length % channelCount != 0)
            throw new ArgumentException("The sample count must be divisible by the channel count.", nameof(interleavedSamples));

        var mono = new float[_options.FftSize];
        var frameCount = interleavedSamples.Length / channelCount;
        var framesToCopy = Math.Min(frameCount, _options.FftSize);
        var sourceOffset = frameCount - framesToCopy;
        var destinationOffset = _options.FftSize - framesToCopy;
        var sumSquares = 0d;
        var peak = 0f;

        for (var frame = 0; frame < framesToCopy; frame++)
        {
            var sampleSum = 0d;
            for (var channel = 0; channel < channelCount; channel++)
            {
                var sample = interleavedSamples[((sourceOffset + frame) * channelCount) + channel];
                if (!float.IsFinite(sample)) sample = 0f;
                sampleSum += Math.Clamp(sample, -1f, 1f);
            }

            var monoSample = (float)(sampleSum / channelCount);
            mono[destinationOffset + frame] = monoSample;
            sumSquares += monoSample * monoSample;
            peak = Math.Max(peak, Math.Abs(monoSample));
        }

        var rms = framesToCopy == 0 ? 0f : (float)Math.Sqrt(sumSquares / framesToCopy);
        var bands = new float[_options.BandCount];
        var isSilent = framesToCopy == 0 || rms <= _options.SilenceThreshold || peak <= _options.SilenceThreshold;
        if (isSilent)
            return new SpectrumFrame(bands, rms, peak, true, sampleRate, DateTimeOffset.UtcNow);

        var fft = new Complex[_options.FftSize];
        for (var i = 0; i < mono.Length; i++)
        {
            var hann = 0.5d - (0.5d * Math.Cos((2d * Math.PI * i) / (_options.FftSize - 1)));
            fft[i] = new Complex(mono[i] * hann, 0d);
        }

        ForwardFft(fft);
        FillLogarithmicBands(fft, bands, sampleRate);
        return new SpectrumFrame(bands, rms, peak, false, sampleRate, DateTimeOffset.UtcNow);
    }

    public float GetBandCenterFrequencyHz(int bandIndex, int sampleRate)
    {
        if ((uint)bandIndex >= (uint)_options.BandCount)
            throw new ArgumentOutOfRangeException(nameof(bandIndex));
        if (sampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));

        var maximum = Math.Min(_options.MaxFrequencyHz, sampleRate / 2f);
        if (maximum <= _options.MinFrequencyHz) return maximum;
        var ratio = maximum / _options.MinFrequencyHz;
        var lower = _options.MinFrequencyHz * MathF.Pow(ratio, bandIndex / (float)_options.BandCount);
        var upper = _options.MinFrequencyHz * MathF.Pow(ratio, (bandIndex + 1) / (float)_options.BandCount);
        return MathF.Sqrt(lower * upper);
    }

    private void FillLogarithmicBands(Complex[] fft, float[] bands, int sampleRate)
    {
        var maximum = Math.Min(_options.MaxFrequencyHz, sampleRate / 2d);
        if (maximum <= _options.MinFrequencyHz) return;

        var ratio = maximum / _options.MinFrequencyHz;
        var binLimit = (_options.FftSize / 2) + 1;
        var normalization = 2d / _options.FftSize;

        for (var band = 0; band < bands.Length; band++)
        {
            var lowerHz = _options.MinFrequencyHz * Math.Pow(ratio, band / (double)bands.Length);
            var upperHz = _options.MinFrequencyHz * Math.Pow(ratio, (band + 1d) / bands.Length);
            var startBin = Math.Clamp((int)Math.Floor(lowerHz * _options.FftSize / sampleRate), 1, binLimit - 1);
            var endBin = Math.Clamp((int)Math.Ceiling(upperHz * _options.FftSize / sampleRate), startBin + 1, binLimit);
            var power = 0d;

            for (var bin = startBin; bin < endBin; bin++)
            {
                var value = fft[bin];
                power += (value.Real * value.Real) + (value.Imaginary * value.Imaginary);
            }

            var amplitude = Math.Sqrt(power / (endBin - startBin)) * normalization;
            var decibels = 20d * Math.Log10(Math.Max(amplitude, MagnitudeEpsilon));
            bands[band] = (float)Math.Clamp((decibels - _options.FloorDb) / -_options.FloorDb, 0d, 1d);
        }
    }

    private static void ForwardFft(Complex[] values)
    {
        var length = values.Length;
        for (int i = 1, j = 0; i < length; i++)
        {
            var bit = length >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) (values[i], values[j]) = (values[j], values[i]);
        }

        for (var blockLength = 2; blockLength <= length; blockLength <<= 1)
        {
            var angle = -2d * Math.PI / blockLength;
            var root = new Complex(Math.Cos(angle), Math.Sin(angle));
            var half = blockLength / 2;

            for (var start = 0; start < length; start += blockLength)
            {
                var twiddle = Complex.One;
                for (var offset = 0; offset < half; offset++)
                {
                    var evenIndex = start + offset;
                    var oddIndex = evenIndex + half;
                    var even = values[evenIndex];
                    var odd = values[oddIndex] * twiddle;
                    values[evenIndex] = even + odd;
                    values[oddIndex] = even - odd;
                    twiddle *= root;
                }
            }
        }
    }
}
