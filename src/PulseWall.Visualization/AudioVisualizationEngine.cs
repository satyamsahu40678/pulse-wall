using PulseWall.Audio;
using PulseWall.Core.Audio;

namespace PulseWall.Visualization;

/// <summary>
/// Joins captured PCM packets to the DSP core and exposes stable snapshots for a renderer.
/// All mutable DSP state is protected by one short critical section; drawing never holds it.
/// </summary>
public sealed class AudioVisualizationEngine
{
    private const int FftSize = 2048;
    private const int BandCount = 64;
    private const int WaveformPointCount = 256;
    private static readonly TimeSpan IdleAfter = TimeSpan.FromMilliseconds(180);

    private readonly object _sync = new();
    private readonly SpectrumAnalyzer _analyzer = new(new SpectrumAnalyzerOptions
    {
        FftSize = FftSize,
        BandCount = BandCount,
        MinFrequencyHz = 30f,
        MaxFrequencyHz = 16_000f
    });
    private readonly SpectrumSmoother _smoother = new(BandCount);
    private readonly IdleSpectrumGenerator _idleGenerator = new(BandCount);
    private readonly float[] _sampleRing = new float[FftSize];
    private readonly float[] _analysisWindow = new float[FftSize];
    private readonly float[] _waveform = new float[WaveformPointCount];

    private float[] _bands = new float[BandCount];
    private int _writeIndex;
    private int _samplesWritten;
    private float _rms;
    private float _peak;
    private bool _isIdle = true;
    private double _idlePhase;
    private DateTimeOffset _lastAudibleAt = DateTimeOffset.MinValue;
    private DateTimeOffset _updatedAt = DateTimeOffset.UtcNow;

    public void ProcessFrame(AudioCaptureFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);

        lock (_sync)
        {
            var samples = frame.Samples.Span;
            var frameCount = samples.Length / frame.Channels;
            double blockSquares = 0d;
            float blockPeak = 0f;

            for (var frameIndex = 0; frameIndex < frameCount; frameIndex++)
            {
                double mixed = 0d;
                for (var channel = 0; channel < frame.Channels; channel++)
                {
                    var value = samples[(frameIndex * frame.Channels) + channel];
                    if (!float.IsFinite(value)) value = 0f;
                    mixed += Math.Clamp(value, -1f, 1f);
                }

                var mono = (float)(mixed / frame.Channels);
                _sampleRing[_writeIndex] = mono;
                _writeIndex = (_writeIndex + 1) % FftSize;
                _samplesWritten = Math.Min(_samplesWritten + 1, FftSize);
                blockSquares += mono * mono;
                blockPeak = Math.Max(blockPeak, Math.Abs(mono));
            }

            _rms = frameCount == 0 ? 0f : (float)Math.Sqrt(blockSquares / frameCount);
            _peak = blockPeak;

            CopyRingToAnalysisWindow();
            var analysis = _analyzer.Analyze(_analysisWindow, 1, frame.SampleRate);
            _updatedAt = frame.CapturedAt;

            if (!frame.IsSyntheticSilence && !analysis.IsSilent)
            {
                _lastAudibleAt = frame.CapturedAt;
                var elapsed = GetElapsedSinceLastUpdate(frame.CapturedAt);
                _bands = _smoother.Process(analysis.Bands.Span, elapsed).ToArray();
                _isIdle = false;
                CopyWaveformFromRing();
            }
            else
            {
                _isIdle = true;
                AdvanceIdle(TimeSpan.FromMilliseconds(40));
            }
        }
    }

    /// <summary>Advances the wallpaper animation and enters idle mode after audio becomes quiet.</summary>
    public void Tick(TimeSpan elapsed, DateTimeOffset now)
    {
        if (elapsed < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(elapsed));

        lock (_sync)
        {
            if (_lastAudibleAt == DateTimeOffset.MinValue || now - _lastAudibleAt >= IdleAfter)
            {
                _isIdle = true;
                AdvanceIdle(elapsed);
                _rms = 0f;
                _peak = 0f;
            }

            _updatedAt = now;
        }
    }

    public VisualizerSnapshot GetSnapshot()
    {
        lock (_sync)
        {
            return new VisualizerSnapshot(
                (float[])_bands.Clone(),
                (float[])_waveform.Clone(),
                _rms,
                _peak,
                _isIdle,
                _updatedAt);
        }
    }

    private TimeSpan GetElapsedSinceLastUpdate(DateTimeOffset now)
    {
        var elapsed = now - _updatedAt;
        if (elapsed < TimeSpan.Zero) return TimeSpan.Zero;
        return elapsed > TimeSpan.FromMilliseconds(100) ? TimeSpan.FromMilliseconds(100) : elapsed;
    }

    private void CopyRingToAnalysisWindow()
    {
        var oldest = (_writeIndex - _samplesWritten + FftSize) % FftSize;
        Array.Clear(_analysisWindow);
        for (var index = 0; index < _samplesWritten; index++)
            _analysisWindow[FftSize - _samplesWritten + index] = _sampleRing[(oldest + index) % FftSize];
    }

    private void CopyWaveformFromRing()
    {
        var oldest = (_writeIndex - _samplesWritten + FftSize) % FftSize;
        for (var point = 0; point < WaveformPointCount; point++)
        {
            var sourceOffset = (int)((point / (double)(WaveformPointCount - 1)) * Math.Max(0, _samplesWritten - 1));
            var sample = _sampleRing[(oldest + sourceOffset) % FftSize];
            _waveform[point] = Math.Clamp(sample, -1f, 1f);
        }
    }

    private void AdvanceIdle(TimeSpan elapsed)
    {
        var seconds = Math.Clamp(elapsed.TotalSeconds, 0d, 0.1d);
        _idlePhase = (_idlePhase + seconds * 1.2d) % (Math.PI * 2d);
        _bands = _idleGenerator.Generate(TimeSpan.FromSeconds(seconds)).ToArray();

        for (var point = 0; point < WaveformPointCount; point++)
        {
            var position = point / (double)(WaveformPointCount - 1);
            var envelope = 0.25d + 0.75d * Math.Sin(position * Math.PI);
            var wave = Math.Sin((_idlePhase * 1.15d) + (position * Math.PI * 4d));
            _waveform[point] = (float)(wave * envelope * 0.18d);
        }
    }
}
