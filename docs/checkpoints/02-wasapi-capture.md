# Checkpoint 02 — Windows system audio capture

## Goal

Capture the system output mix so PulseWall can respond to Spotify, web browsers, VLC, games, and any other application routed to the selected Windows render endpoint. No application-specific integration or audio upload is required.

## Implementation

- NAudio 3.3.0 `NAudio.Wasapi` package.
- `WasapiRecorderBuilder.WithLoopbackCapture()` for WASAPI loopback capture.
- Capture is requested as 48 kHz, stereo, IEEE float32 so the packet shape is predictable for the core analyzer.
- A bounded channel separates the real-time audio callback from DSP and rendering work.
- When WASAPI does not send packets during silence, a small silence monitor emits synthetic zero frames. This ensures the visualization can transition to its idle animation.
- Active render endpoints can be enumerated, and a specific endpoint can be selected by its opaque Windows endpoint ID.
- A console AudioProbe is included for manual hardware testing.

## Important capture behavior

WASAPI loopback captures the audio mix rendered by one output endpoint. It is not a Spotify-only or per-process capture path. Applications routed to a different output endpoint are not part of that endpoint's mix.

The loopback callback's buffer is short-lived. PulseWall copies float samples to managed memory before returning from the callback. Silent WASAPI buffers are explicitly converted to zeroes because the native buffer contents are not guaranteed to contain zeroes.

If an endpoint is unplugged or disabled during capture, the recorder reports a stop/error and PulseWall marks the capture state as faulted. Re-selecting a new endpoint and restarting capture is supported; automatic device-change switching is a follow-up improvement.

## Run the probe on Windows

List devices and capture from the default render endpoint:

    dotnet run --project src/PulseWall.AudioProbe

Choose a specific render endpoint (copy its ID from the device list):

    dotnet run --project src/PulseWall.AudioProbe -- --device "{endpoint-id}"

Play audio in Spotify, a browser, VLC, or a game. The probe reports RMS and peak levels once per second. Press Ctrl+C to stop.

## Acceptance criteria

1. The solution restores and builds on the Windows GitHub Actions runner.
2. Audio packet conversion tests pass without requiring a physical audio device.
3. The AudioProbe lists active Windows render endpoints.
4. With audio playing through the selected endpoint, the probe reports non-zero RMS / peak values.
5. When playback stops, the probe begins reporting synthetic idle frames after the configured silence timeout.
6. Pressing Ctrl+C stops the recorder cleanly.

## Not included

- UI controls for device selection.
- Automatic restart on default endpoint changes.
- Per-application process-loopback capture.
- Visual rendering or desktop wallpaper hosting.
