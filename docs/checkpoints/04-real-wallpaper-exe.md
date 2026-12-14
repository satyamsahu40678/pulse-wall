# Checkpoint 04 — Real desktop wallpaper and EXE package

## Product definition

The first usable PulseWall build should do exactly this:

1. Start one Windows desktop application.
2. Choose one of two polished visualizers: Aurora Spectrum or Neon Orbit.
3. Choose the Windows audio output to observe.
4. Click Apply as wallpaper.
5. The selected visualizer fills the Windows desktop behind desktop icons and reacts to system-output audio.
6. When audio is quiet, a low-energy ambient animation continues.
7. Click Remove wallpaper to close the wallpaper surface and stop capture.

The app does not require a Spotify account or a Spotify integration. It analyzes the selected Windows render endpoint's output mix.

## Desktop integration

The application creates a dedicated borderless WinUI window and reparents its HWND onto the Explorer WorkerW surface that sits below the desktop icon view. The host uses the Progman 0x052C message to request WorkerW creation, then locates the WorkerW sibling after the SHELLDLL_DefView-containing window.

The wallpaper surface is non-activating and click-through so desktop icons remain interactive. A periodic health check retries attachment if Explorer recreates its desktop windows.

This is an Explorer-shell integration technique, not a formally documented public wallpaper-host API. Test it on the supported Windows 10/11 builds and shell configurations. The first release targets the primary display; multi-monitor placement is a later checkpoint.

## Two visualizers

- Aurora Spectrum: animated spectrum bars with a cool-to-violet neon palette, subtle glow, and a fine audio waveform.
- Neon Orbit: a circular spectrum with illuminated radial bars, orbital rings, and small accent particles.

Both use the same 64-band FFT data and transition to the low-amplitude idle animation when no audio is detected.

## EXE distribution

The WinUI app is unpackaged and uses self-contained Windows App SDK deployment plus .NET self-contained publishing. The win-x64 publish profile enables single-file publishing. WinUI's single-file mode extracts native/runtime dependencies to a temporary directory on first launch; this is a single distributable EXE, not a zero-extraction native binary.

Run from a Windows developer environment:

    make package

Or use PowerShell directly:

    powershell -NoProfile -ExecutionPolicy Bypass -File scripts/package.ps1

The resulting archive is artifacts/PulseWall-win-x64.zip. It contains PulseWall.exe and a short first-run guide. GitHub Actions also uploads this package as a downloadable workflow artifact after a successful Windows build and test.

## Acceptance criteria

- All solution projects restore and build on a Windows runner.
- Unit tests pass.
- The WinUI app publishes to one PulseWall.exe for win-x64.
- Applying either design starts WASAPI loopback capture automatically.
- The wallpaper window attaches below desktop icons and does not intercept icon clicks.
- Audio causes the selected design to animate.
- Silence returns the design to a gentle idle animation.
- Removing the wallpaper restores the normal static Windows wallpaper and releases audio capture.

## Known boundaries

- The WorkerW technique depends on Explorer's desktop window hierarchy and needs manual testing on real Windows machines.
- First build supports one primary display.
- The first EXE is unsigned; SmartScreen reputation warnings are possible until the app is code-signed.