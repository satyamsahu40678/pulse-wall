# Checkpoint 01 — Core DSP foundation

## Included

- Initial .NET solution and shared build settings.
- Hann-windowed radix-2 FFT and logarithmically spaced bands normalized to 0..1.
- Stereo-to-mono downmix and defensive handling of non-finite samples.
- Attack/release smoothing.
- Low-amplitude idle spectrum generator.
- Unit tests for silence, sine-wave frequency placement, stereo input, smoothing, and idle frames.
- Windows GitHub Actions build and test workflow.

## Not included yet

- WASAPI device capture.
- WinUI control application.
- Wallpaper attachment behind desktop icons.
- GPU rendering, themes, settings persistence, and installer.

## Acceptance criteria

1. dotnet restore PulseWall.sln completes.
2. dotnet build PulseWall.sln -c Release --no-restore succeeds.
3. dotnet test PulseWall.sln -c Release --no-build passes.
4. A 440 Hz sine signal produces its largest band near 440 Hz.
5. Silence returns all-zero spectrum bands.

## Next checkpoint

Implement WASAPI loopback capture. It should publish fixed-size PCM frames, expose capture state and errors, recover when the default audio endpoint changes, and never block the UI thread.
