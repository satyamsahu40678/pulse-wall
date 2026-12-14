# PulseWall architecture

## Product boundary

PulseWall is a local-first Windows live wallpaper. The user selects a visualizer and an audio render endpoint, applies the wallpaper, and may remove it or optionally restore it at sign-in.

## Runtime pipeline

Windows render endpoint → WASAPI loopback capture (NAudio) → copied float32 packet queue → PulseWall.Core FFT → attack/release smoothing and idle generator → PulseWall.Visualization snapshot → shared Win2D renderer → Explorer desktop wallpaper host.

## Projects

- `PulseWall.Core`: FFT, logarithmic frequency bands, smoothing, idle spectrum.
- `PulseWall.Audio`: WASAPI capture, output endpoint discovery, actual stream format, packet diagnostics, and synthetic silence frames.
- `PulseWall.AudioProbe`: console utility for real-device capture diagnostics.
- `PulseWall.Visualization`: rolling PCM window, spectrum/waveform snapshots, idle transition.
- `PulseWall.Windows`: WinUI 3 control app, Win2D renderer, desktop host, monitor enumeration, settings store, startup manager.
- Test projects cover DSP, packet conversion, and visualization state without a physical audio endpoint.

## Audio path

- Opens the selected render endpoint using `WasapiRecorderBuilder.WithLoopbackCapture()` in shared mode.
- Requests float32 stereo at 48 kHz and validates the actual returned format.
- Copies callback memory before handing frames to the bounded channel.
- Records real packet count, sample-frame count, packet RMS, and last-packet time.
- Loopback does not send real buffers while the selected output is idle. PulseWall emits synthetic zero packets after a timeout so the visualizer can return to ambient motion.
- The UI exposes real-packet diagnostics to distinguish wrong endpoint routing from processing failures.

## Visualization

- PCM is downmixed to mono and stored in a fixed rolling sample window.
- FFT analysis yields 64 logarithmic bands; a separate waveform buffer is retained.
- Attack/release smoothing limits jitter.
- A quiet timeout transitions to animated ambient values.
- Aurora Spectrum and Neon Orbit use the same engine and immutable snapshots.
- Rendering is procedural and local, with no network assets or per-frame disk reads.

## Desktop hosting

The host locates Explorer's `Progman`, `SHELLDLL_DefView`, and `WorkerW` windows. It distinguishes the classic and raised desktop hierarchies, places a non-activating wallpaper HWND in the appropriate z-order, and sizes it to the virtual-screen rectangle.

This relies on Explorer shell implementation details, not a documented public API. Host logic is isolated in `DesktopWallpaperHost` and must be verified on physical Windows 10/11 builds. Explorer restarts and display-topology changes require real-device testing.

## Persistence and startup

Settings are stored atomically under `%LOCALAPPDATA%\PulseWall\settings.json`. The current-user Run key is modified only when the user checks **Launch PulseWall with Windows**. **Restore wallpaper on sign-in** adds the `--restore-wallpaper` argument. Removing the wallpaper clears the active-wallpaper preference.

## Packaging

The WinUI app is unpackaged and self-contained for `win-x64`. `make package` invokes the PowerShell packager and creates `artifacts/PulseWall-win-x64.zip`. GitHub Actions uploads the package after the full solution tests pass.

## Privacy

Audio is processed locally in memory. Raw audio is never stored or transmitted.
