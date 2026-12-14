# Checkpoint 05 — Audio and desktop reliability

## Why

The first packaged build exposed two critical runtime defects on a real laptop: system audio did not react, and the wallpaper did not reliably attach behind the desktop. This checkpoint prioritizes diagnostics and desktop compatibility.

## Included

### Audio capture
- Prefer the Windows multimedia-role default output, falling back to console and communications roles.
- Validate the actual WASAPI stream format and channel count.
- Use the actual returned sample rate and channel count in audio frames.
- Expose real packet count, sample-frame count, last packet time, and last packet RMS.
- Keep synthetic silence frames separate from real packet diagnostics.
- Expand AudioProbe to print endpoint, format, packet count, packet age, and RMS.
- Surface real-packet diagnostics in the WinUI app.

### Desktop attachment
- Wait for the WinUI wallpaper canvas to load before attaching its HWND.
- Use the Explorer WorkerW spawn parameters used by the maintained Lively desktop-host implementation.
- Detect raised desktop mode through Progman's `WS_EX_NOREDIRECTIONBITMAP` style.
- Support classic WorkerW and raised desktop hierarchies.
- Use the virtual-screen rectangle, including negative virtual coordinates.
- Retry attachment and expose host errors in the app.

### Visual design
- Aurora Spectrum now uses animated aurora curtains, luminous mirrored bars, waveform layers, and particles.
- Neon Orbit uses radial spectrum rays, orbital tracks, a glowing core, and particles.

### Product reliability
- Persist visualizer and selected output device.
- Add optional launch-at-sign-in and restore-wallpaper-on-sign-in.
- Show monitor count and virtual desktop size.

## Windows test procedure

1. Launch PulseWall and select the same output device shown in Windows Sound settings.
2. Click Apply and play audio in Spotify or a browser.
3. Confirm that real-packet count increases, last-packet age remains low, and RMS is non-zero.
4. If real packets remain at zero, check Windows Volume mixer for per-app output routing.
5. Confirm the wallpaper is behind desktop icons and that icons remain selectable.
6. Click Remove and confirm capture stops and the normal desktop returns.
7. On a multi-monitor system, confirm the virtual desktop is covered without hiding the taskbar or icons.
8. Restart Explorer and verify that the host retries attachment.
9. Verify both classic WorkerW and raised-desktop layouts where available.

## AudioProbe

From a Windows developer checkout:

    dotnet run --project src/PulseWall.AudioProbe

To select an exact render endpoint:

    dotnet run --project src/PulseWall.AudioProbe -- --device "{endpoint-id}"

While audio is playing through that endpoint, real packet count should increase and packet RMS should be non-zero.

## Validation boundaries

CI can restore, build, run device-independent unit tests, and publish the EXE. CI cannot validate the physical speaker/headphone endpoint, Explorer z-order, icon click-through, or mixed-DPI monitor layout. The desktop host uses Explorer's internal hierarchy and remains a compatibility risk until tested on real Windows systems.

Do not enable automatic wallpaper restoration until Apply/Remove and desktop icon interaction have been tested on the target laptop.
