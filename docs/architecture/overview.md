# PulseWall architecture

## Product boundary

PulseWall is a local-first Windows application. Audio capture, analysis, animation, wallpaper hosting, and settings run on the user's PC. The core experience does not require a cloud service.

## Runtime pipeline

Windows audio endpoint -> WASAPI loopback capture (NAudio) -> PCM frame queue -> PulseWall.Core spectrum analysis -> smoothing / idle generator -> GPU visualizer -> desktop wallpaper host.

## Projects

- PulseWall.Core: DSP and visualization data models, independent of Windows UI.
- PulseWall.Audio (next checkpoint): WASAPI loopback capture and endpoint lifecycle.
- PulseWall.Rendering (planned): GPU-backed spectrum, waveform, and circular visualizers.
- PulseWall.Windows (planned): WinUI 3 control app and desktop wallpaper host integration.
- PulseWall.Core.Tests: DSP and idle-animation unit tests.

## Technology decisions

- .NET 10 LTS for the shared application/runtime baseline.
- WinUI 3 / Windows App SDK for the native Windows control experience.
- NAudio 3.x for system-wide WASAPI loopback, so Spotify, browsers, games, and other players are treated equally.
- Keep DSP independent of both UI and audio-device implementation.

## Important desktop integration risk

A normal top-level window is not automatically a true desktop wallpaper. Hosting behind desktop icons requires a dedicated Windows desktop integration layer and compatibility checks across Windows 10/11 shell configurations. Prove this in an isolated prototype before treating it as solved.

## Runtime behavior

- Audio above the silence threshold feeds the live spectrum.
- Audio below the threshold transitions to a low-amplitude idle spectrum.
- Attack/release smoothing reduces jitter and makes transitions continuous.
- Audio is processed locally; this design does not upload captured sound.
