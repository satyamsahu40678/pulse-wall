using PulseWall.Audio;
using PulseWall.Core.Audio;

namespace PulseWall.Visualization;

/// <summary>
/// Joins captured PCM packets to the DSP core and exposes stable snapshots for a renderer.
/// Audio and ambient targets are always blended; entering or leaving audio never switches a
/// whole frame abruptly from one animation to the other.
/// </summary>
public sealed class AudioVisualizationEngine
{
    private const int FftSize = 2048;
    private const int BandCount = 64;
    private const int WaveformPointCount = 256;
    private static readonly TimeSpan AudioFrameFreshness = TimeSpan.FromMilliseconds(240);
    private const float AudioSignalThreshold = 0.0005f;
    private const double AudioAttackSeconds = 0.10d;
    private const double AudioReleaseSeconds = 0.58d;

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
    private readonly float[] _audioBands = new float[BandCount];
    private readonly float[] _silenceBands = new float[BandCount];
    private readonly float[] _idleBands = new float[BandCount];
    private readonly float[] _bands = new float[BandCount];
    private readonly float[] _audioWaveform = new float[WaveformPointCount];
    private readonly float[] _idleWaveform = new float[WaveformPointCount];
    private readonly float[] _waveform = new float[WaveformPointCount];

    private int _writeIndex;
    private int _samplesWritten;
    private float _audioRms;
    private float _audioPeak;
    private float _rms;
    private float _peak;
    private float _audioBlend;
    private double _idleTime;
    private bool _hasAudioSignal;
    private DateTimeOffset _lastPcmFrameAt = DateTimeOffset.MinValue;
    private DateTimeOffset _lastRealPcmFrameAt = DateTimeOffset.MinValue;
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

            _audioRms = frameCount == 0 ? 0f : (float)Math.Sqrt(blockSquares / frameCount);
            _audioPeak = blockPeak;

            CopyRingToAnalysisWindow();
            var analysis = _analyzer.Analyze(_analysisWindow, 1, frame.SampleRate);
            // Multiple loopback endpoints are read concurrently. Clamp packet timestamps
            // so a device handoff cannot move the shared DSP clock backwards.
            var packetAt = _lastPcmFrameAt != DateTimeOffset.MinValue &&
                           frame.CapturedAt < _lastPcmFrameAt
                ? _lastPcmFrameAt
                : frame.CapturedAt;
            var elapsed = GetElapsedSinceLastAudioFrame(packetAt, frameCount, frame.SampleRate);
            _lastPcmFrameAt = packetAt;

            // Only actual WASAPI packets update playback freshness. Synthetic silence
            // advances spectrum decay, but must not keep an ended audio stream "fresh".
            if (!frame.IsSyntheticSilence)
                _lastRealPcmFrameAt = packetAt;

            // Both a real WASAPI silent packet and the first synthetic silence frame
            // are explicit release signals. Synthetic frames never extend freshness.
            _hasAudioSignal = !frame.IsSyntheticSilence &&
                              !frame.IsSilentPacket &&
                              _audioRms >= AudioSignalThreshold;

            // Continue easing spectrum bands toward zero during silence so the last
            // music frame cannot remain frozen underneath the crossfade.
            if (analysis.IsSilent)
                _smoother.Process(_silenceBands, elapsed).Span.CopyTo(_audioBands);
            else
                _smoother.Process(analysis.Bands.Span, elapsed).Span.CopyTo(_audioBands);
            CopyWaveformFromRing(_audioWaveform);
        }
    }

    /// <summary>Advances the continuous ambient motion and eases between idle and live audio.</summary>
    public void Tick(TimeSpan elapsed, DateTimeOffset now)
    {
        if (elapsed < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(elapsed));

        lock (_sync)
        {
            var seconds = Math.Clamp(elapsed.TotalSeconds, 0d, 0.1d);
            var pcmIsFresh = _lastRealPcmFrameAt != DateTimeOffset.MinValue &&
                             now - _lastRealPcmFrameAt <= AudioFrameFreshness;
            var targetBlend = _hasAudioSignal && pcmIsFresh ? 1f : 0f;
            var responseSeconds = targetBlend > _audioBlend
                ? AudioAttackSeconds
                : AudioReleaseSeconds;
            var blend = 1d - Math.Exp(-seconds / responseSeconds);
            _audioBlend += (targetBlend - _audioBlend) * (float)blend;
            _audioBlend = Math.Clamp(_audioBlend, 0f, 1f);

            AdvanceAmbientTargets(elapsed);
            for (var index = 0; index < BandCount; index++)
                _bands[index] = Lerp(_idleBands[index], _audioBands[index], _audioBlend);

            for (var index = 0; index < WaveformPointCount; index++)
                _waveform[index] = Lerp(_idleWaveform[index], _audioWaveform[index], _audioBlend);

            _rms = _audioRms * _audioBlend;
            _peak = _audioPeak * _audioBlend;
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
                _audioBlend < 0.10f,
                _audioBlend,
                _updatedAt);
        }
    }

    private TimeSpan GetElapsedSinceLastAudioFrame(DateTimeOffset packetAt, int frameCount, int sampleRate)
    {
        // Use the PCM stream cadence, not the 60 Hz render timer. The renderer must
        // not consume the time interval that belongs to the next WASAPI packet.
        var elapsed = _lastPcmFrameAt == DateTimeOffset.MinValue
            ? TimeSpan.FromSeconds(frameCount / (double)sampleRate)
            : packetAt - _lastPcmFrameAt;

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

    private void CopyWaveformFromRing(float[] destination)
    {
        var oldest = (_writeIndex - _samplesWritten + FftSize) % FftSize;
        for (var point = 0; point < WaveformPointCount; point++)
        {
            var sourceOffset = (int)((point / (double)(WaveformPointCount - 1)) * Math.Max(0, _samplesWritten - 1));
            var sample = _sampleRing[(oldest + sourceOffset) % FftSize];
            destination[point] = Math.Clamp(sample, -1f, 1f);
        }
    }

    private void AdvanceAmbientTargets(TimeSpan elapsed)
    {
        var seconds = Math.Clamp(elapsed.TotalSeconds, 0d, 0.1d);
        _idleTime += seconds;
        _idleGenerator.Generate(TimeSpan.FromSeconds(seconds)).Span.CopyTo(_idleBands);

        for (var point = 0; point < WaveformPointCount; point++)
        {
            var position = point / (double)(WaveformPointCount - 1);
            var envelope = 0.25d + 0.75d * Math.Sin(position * Math.PI);
            var phase = (_idleTime * 0.83d) + (position * Math.PI * 4d)
                        + Math.Sin(_idleTime * 0.113d + position * 3.1d) * 0.55d;
            _idleWaveform[point] = (float)(Math.Sin(phase) * envelope * 0.18d);
        }
    }

    private static float Lerp(float from, float to, float amount) =>
        from + ((to - from) * amount);
}
