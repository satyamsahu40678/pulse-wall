# PulseWall architecture

## Product boundary

PulseWall is a local-first Windows live wallpaper. One app selects a visualizer, captures the Windows output mix, renders behind desktop icons, and can remove the wallpaper again. The core experience does not require a cloud service.

## Runtime pipeline

Windows render endpoint -> WASAPI loopback capture (NAudio) -> float32 packet queue -> PulseWall.Core FFT -> attack/release smoothing and idle generator -> PulseWall.Visualization snapshot -> shared Win2D renderer -> WorkerW desktop wallpaper window.

## Projects

- PulseWall.Core: FFT, logarithmic frequency bands, smoothing, and idle spectrum.
- PulseWall.Audio: WASAPI loopback capture, output endpoint discovery, packet framing, and silence-frame generation.
- PulseWall.AudioProbe: console utility for hardware capture validation.
- PulseWall.Visualization: rolling PCM window, spectrum/waveform snapshots, and idle transition logic.
- PulseWall.Windows: WinUI 3 control app, Win2D renderer, WorkerW desktop host, and EXE publishing profile.
- Test projects validate DSP, packet handling, and visualization state without requiring a physical audio endpoint.

## Product workflow

- The control app offers Aurora Spectrum and Neon Orbit.
- Apply starts selected-output WASAPI loopback capture.
- The shared visualizer engine receives packets off the UI thread.
- Both the preview and the wallpaper window render immutable snapshots from the same Win2D drawing code.
- Remove closes the wallpaper host and stops audio capture.

## Desktop hosting

The desktop host requests Explorer's WorkerW surface and reparents a borderless, non-activating, click-through HWND behind the icon view. A health timer retries attachment after Explorer restarts. This technique is Explorer-shell integration and must be verified on physical Windows versions.

## Packaging

The app is unpackaged and self-contained. The win-x64 publishing profile produces a single distributable PulseWall.exe that includes the .NET and Windows App SDK dependencies. WinUI's single-file deployment extracts native dependencies at first launch. The EXE is zipped by make package and attached as a GitHub Actions artifact.

## Privacy

Audio is processed locally. PulseWall does not upload or store captured audio.