# PulseWall architecture

## Product boundary

PulseWall is a local-first Windows application. Audio capture, analysis, animation, wallpaper hosting, and settings run on the user's PC. The core experience does not require a cloud service.

## Runtime pipeline

Windows render endpoint -> WASAPI loopback capture (NAudio) -> float32 frame copy -> bounded packet channel -> PulseWall.Core spectrum analysis -> smoothing / idle generator -> PulseWall.Visualization snapshot -> Win2D renderer -> desktop preview / future wallpaper host.

## Projects

- `PulseWall.Core`: DSP and visualization data models, independent of Windows UI.
- `PulseWall.Audio`: WASAPI loopback capture, output endpoint discovery, packet framing, and silence-frame generation.
- `PulseWall.AudioProbe`: console utility for validating real Windows audio capture before the UI exists.
- `PulseWall.Visualization`: rolling sample window, spectrum/waveform snapshots, and idle transition logic.
- `PulseWall.Windows`: WinUI 3 control application with a Win2D preview renderer.
- `PulseWall.Core.Tests`, `PulseWall.Audio.Tests`, and `PulseWall.Visualization.Tests`: automated DSP, packet, and visualization tests.

## Technology decisions

- .NET 10 LTS for the shared application/runtime baseline.
- Windows App SDK 2.7.2 / WinUI 3 for the native Windows control experience.
- Microsoft.Graphics.Win2D 1.4.0 for GPU-accelerated CanvasControl drawing.
- NAudio 3 / `NAudio.Wasapi` for Windows system-output loopback.
- Request 48 kHz, stereo float32 from the shared audio engine to keep the DSP boundary stable.
- Keep DSP, packet capture, and visualization state independent from the XAML view layer.

## Audio capture behavior

- Loopback capture reads the audio mix from one Windows render endpoint. It does not identify a specific player.
- The capture callback copies its transient native buffer into a managed packet and never blocks on rendering.
- A bounded channel prevents unbounded memory growth if rendering falls behind.
- A silence monitor emits zero-valued frames when WASAPI stops producing packets during silence.
- Endpoint loss is surfaced as a fault; the UI can let the user select another active endpoint and restart capture.

## Visualization behavior

- Audio packets are downmixed to mono and written into a fixed rolling sample window.
- FFT analysis produces 64 logarithmic spectrum bands; a separate 256-point waveform is retained for the renderer.
- Live spectrum values pass through attack/release smoothing.
- If the signal remains quiet for 180 ms, the renderer switches to the animated idle spectrum and waveform.
- The renderer consumes defensive snapshots and does not share mutable audio buffers.

## Important desktop integration risk

A normal top-level window is not automatically a true desktop wallpaper. Hosting behind desktop icons requires a dedicated Windows desktop integration layer and compatibility checks across Windows 10/11 shell configurations. The visualizer preview is deliberately separate from that proof-of-concept.

## Privacy

Audio is processed locally. PulseWall does not upload or store captured audio.
