# PulseWall architecture

## Product boundary

PulseWall is a local-first Windows live wallpaper. The user selects a visualizer and a wallpaper screen layout, applies the wallpaper, and may remove it or optionally restore it at sign-in. Windows display topology is never changed by the wallpaper layout selector.

## Runtime pipeline

All active Windows render endpoints → WASAPI loopback capture (NAudio) → audible-endpoint router with silence frames → copied float32 packet queue → PulseWall.Core FFT → attack/release smoothing and ambient generator → continuous audio/ambient crossfade → PulseWall.Visualization snapshot → Win2D renderer → one or more Explorer desktop wallpaper HWNDs.

## Projects

- `PulseWall.Core`: FFT, logarithmic frequency bands, smoothing, idle spectrum.
- `PulseWall.Audio`: WASAPI capture, output endpoint discovery, actual stream format, packet diagnostics, and synthetic silence frames.
- `PulseWall.AudioProbe`: console utility for real-device capture diagnostics.
- `PulseWall.Visualization`: rolling PCM window, spectrum/waveform snapshots, idle transition.
- `PulseWall.Windows`: WinUI 3 control app, Win2D renderer, desktop host, monitor enumeration, settings store, startup manager.
- Test projects cover DSP, packet conversion, and visualization state without a physical audio endpoint.

## Audio path

- Opens each active render endpoint using `WasapiRecorderBuilder.WithLoopbackCapture()` in shared mode and refreshes endpoint discovery periodically.
- Requests float32 stereo at 48 kHz and validates the actual returned format.
- Copies callback memory before handing frames to the bounded channel.
- Records real packet count, sample-frame count, packet RMS, and last-packet time.
- Only audible packets are placed on the shared route queue; silence from inactive endpoints is discarded. A single route-level timer emits one synthetic silence marker after about 180 ms without an audible packet, which starts the audio-to-ambient release. A different audible endpoint can take over without restarting the visualizer.
- The UI exposes real-packet diagnostics to distinguish wrong endpoint routing from processing failures.

## Visualization

- PCM is downmixed to mono and stored in a fixed rolling sample window.
- FFT analysis yields 64 logarithmic bands; a separate waveform buffer is retained.
- Packet timing drives audio attack/release smoothing; render-timer timing is independent.
- Audio and ambient targets are continuously blended, with no fixed idle hold or abrupt mode swap.
- Aurora Spectrum and Neon Orbit use the same engine and immutable snapshots.
- Rendering is procedural and local, with no network assets or per-frame disk reads.

## Desktop hosting

The host locates Explorer's `Progman`, `SHELLDLL_DefView`, and `WorkerW` windows. It creates one non-activating wallpaper HWND attached to the shared desktop host. PC screen only sizes it to the primary monitor; Second screen only sizes it to the first secondary monitor and falls back to primary if it disappears; Duplicate sizes it to the virtual desktop and repeats the composition inside each monitor rectangle; Extend sizes it to the virtual desktop and draws one continuous composition. Selecting a mode is pending UI state; only Apply commits a layout. Display hot-plug reconciliation retains the last applied mode.

This relies on Explorer shell implementation details, not a documented public API. Host logic is isolated in `DesktopWallpaperHost` and must be verified on physical Windows 10/11 builds. Explorer restarts and display-topology changes require real-device testing.

## Persistence and startup

Settings are stored atomically under `%LOCALAPPDATA%\PulseWall\settings.json`. The current-user Run key is modified only when the user checks **Launch PulseWall with Windows**. **Restore wallpaper on sign-in** adds the `--restore-wallpaper` argument. Removing the wallpaper clears the active-wallpaper preference.

## Packaging

The WinUI app is unpackaged and self-contained for `win-x64`. `make package` invokes the PowerShell packager and creates `artifacts/PulseWall-win-x64.zip`. GitHub Actions uploads the package after the full solution tests pass.

## Privacy

Audio is processed locally in memory. Raw audio is never stored or transmitted.
