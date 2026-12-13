# PulseWall architecture

## Product boundary

PulseWall is a local-first Windows application. Audio capture, analysis, animation, wallpaper hosting, and settings run on the user's PC. The core experience does not require a cloud service.

## Runtime pipeline

Windows render endpoint -> WASAPI loopback capture (NAudio) -> float32 frame copy -> bounded packet channel -> PulseWall.Core spectrum analysis -> smoothing / idle generator -> GPU visualizer -> desktop wallpaper host.

## Projects

- `PulseWall.Core`: DSP and visualization data models, independent of Windows UI.
- `PulseWall.Audio`: WASAPI loopback capture, output endpoint discovery, packet framing, and silence-frame generation.
- `PulseWall.AudioProbe`: console utility for validating real Windows audio capture before the UI exists.
- `PulseWall.Rendering` (planned): GPU-backed spectrum, waveform, and circular visualizers.
- `PulseWall.Windows` (planned): WinUI 3 control app and desktop wallpaper host integration.
- `PulseWall.Core.Tests` and `PulseWall.Audio.Tests`: automated DSP and packet-conversion tests.

## Technology decisions

- .NET 10 LTS for the shared application/runtime baseline.
- WinUI 3 / Windows App SDK for the native Windows control experience.
- NAudio 3 / `NAudio.Wasapi` for Windows system-output loopback.
- Request 48 kHz, stereo float32 from the shared audio engine to keep the DSP boundary stable.
- Keep DSP independent of both UI and audio-device implementation.

## Audio capture behavior

- Loopback capture reads the audio mix from one Windows render endpoint. It does not identify a specific player.
- The capture callback copies its transient native buffer into a managed packet and never blocks on rendering.
- A bounded channel prevents unbounded memory growth if rendering falls behind.
- A silence monitor emits zero-valued frames when WASAPI stops producing packets during silence.
- Endpoint loss is surfaced as a fault; the UI can let the user select another active endpoint and restart capture.

## Important desktop integration risk

A normal top-level window is not automatically a true desktop wallpaper. Hosting behind desktop icons requires a dedicated Windows desktop integration layer and compatibility checks across Windows 10/11 shell configurations. Prove this in an isolated prototype before treating it as solved.

## Runtime behavior

- Audio above the silence threshold feeds the live spectrum.
- Audio below the threshold transitions to a low-amplitude idle spectrum.
- Attack/release smoothing reduces jitter and makes transitions continuous.
- Audio is processed locally; this design does not upload captured sound.
