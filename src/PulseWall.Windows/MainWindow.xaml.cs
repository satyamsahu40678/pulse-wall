using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using PulseWall.Audio;
using PulseWall.Visualization;
using PulseWall.Windows.Platform;
using PulseWall.Windows.Rendering;
using PulseWall.Windows.Settings;
using Windows.UI;

namespace PulseWall.Windows;

public sealed partial class MainWindow : Window
{
    private readonly AudioVisualizationEngine _visualizer = new();
    private readonly AudioOutputDeviceCatalog _deviceCatalog = new();
    private readonly DisplayTopologyService _displayTopology = new();
    private readonly PulseWallSettingsStore _settingsStore = new();
    private readonly DispatcherQueueTimer _renderTimer;

    private PulseWallSettings _settings = new();
    private WasapiLoopbackCaptureService? _capture;
    private CancellationTokenSource? _captureCancellation;
    private Task? _captureReader;
    private WallpaperWindow? _wallpaperWindow;
    private VisualizationStyle _style = VisualizationStyle.AuroraSpectrum;
    private DateTimeOffset _lastRender = DateTimeOffset.UtcNow;
    private bool _isBusy;
    private bool _isClosing;
    private bool _isInitializing = true;
    private DateTimeOffset _captureStartedAtUtc = DateTimeOffset.MinValue;

    public MainWindow(bool restoreWallpaperOnStartup = false)
    {
        InitializeComponent();
        Title = "PulseWall — Audio-Reactive Wallpaper";

        _settings = _settingsStore.Load();
        _style = _settings.SelectedStyle;

        RefreshDevices();
        RefreshDisplaySummary();
        SetModeButton(AuroraButton, _style == VisualizationStyle.AuroraSpectrum);
        SetModeButton(OrbitButton, _style == VisualizationStyle.NeonOrbit);
        StyleLabel.Text = _style == VisualizationStyle.NeonOrbit ? "NEON ORBIT" : "AURORA SPECTRUM";
        LaunchAtStartupCheckBox.IsChecked = _settings.StartWithWindows;
        RestoreWallpaperCheckBox.IsChecked = _settings.RestoreWallpaperOnStartup;
        _isInitializing = false;

        _renderTimer = DispatcherQueue.CreateTimer();
        _renderTimer.Interval = TimeSpan.FromMilliseconds(16);
        _renderTimer.IsRepeating = true;
        _renderTimer.Tick += RenderTimer_Tick;
        _renderTimer.Start();

        Closed += MainWindow_Closed;

        if (restoreWallpaperOnStartup &&
            _settings.StartWithWindows &&
            _settings.RestoreWallpaperOnStartup &&
            _settings.WallpaperWasActive)
        {
            DispatcherQueue.TryEnqueue(() => _ = ApplyWallpaperAsync());
        }
    }

    private void RefreshDevices()
    {
        try
        {
            var devices = _deviceCatalog.GetActiveOutputDevices();
            DeviceComboBox.ItemsSource = devices;
            DeviceComboBox.DisplayMemberPath = nameof(AudioOutputDevice.Name);

            var savedDevice = string.IsNullOrWhiteSpace(_settings.AudioDeviceId)
                ? null
                : devices.FirstOrDefault(device =>
                    string.Equals(device.Id, _settings.AudioDeviceId, StringComparison.OrdinalIgnoreCase));

            var selected = savedDevice
                ?? devices.FirstOrDefault(device => device.IsDefault)
                ?? devices.FirstOrDefault();

            DeviceComboBox.SelectedItem = selected;

            if (selected is null)
                SignalHint.Text = "No active output device was found. Connect or enable a speaker/headphone device.";
        }
        catch (Exception exception)
        {
            SignalHint.Text = $"Unable to list audio devices: {exception.Message}";
        }
    }

    private void RefreshDisplaySummary()
    {
        try
        {
            var monitors = _displayTopology.GetActiveMonitors();
            var virtualBounds = _displayTopology.GetVirtualScreenBounds();
            DisplaySummary.Text = monitors.Count == 1
                ? $"1 display · {virtualBounds.Width} × {virtualBounds.Height}"
                : $"{monitors.Count} displays · {virtualBounds.Width} × {virtualBounds.Height} virtual desktop";
        }
        catch (Exception exception)
        {
            DisplaySummary.Text = "Display detection unavailable";
            SignalHint.Text = $"Display information: {exception.Message}";
        }
    }

    private void RenderTimer_Tick(DispatcherQueueTimer sender, object args)
    {
        var now = DateTimeOffset.UtcNow;
        var elapsed = now - _lastRender;
        _lastRender = now;
        _visualizer.Tick(elapsed, now);

        var snapshot = _visualizer.GetSnapshot();
        PreviewCanvas.Invalidate();
        PreviewStateText.Text = snapshot.IsIdle ? "AMBIENT ANIMATION" : "REACTING TO AUDIO";
        LevelBar.Value = Math.Clamp(snapshot.Rms * 400d, 0d, 100d);
        LevelText.Text = snapshot.Rms <= 0.00001f
            ? "IDLE"
            : $"{20d * Math.Log10(snapshot.Rms):0.0} dB";

        if (_capture?.State == AudioCaptureState.Faulted)
        {
            StatusText.Text = "AUDIO ERROR";
            StatusIndicator.Fill = new SolidColorBrush(Color.FromArgb(255, 255, 145, 110));
            SignalHint.Text = _capture.LastError ?? "The audio endpoint stopped unexpectedly.";
            AudioDiagnosticsText.Text = "WASAPI capture faulted. Check the selected output and re-apply the wallpaper.";
        }
        else if (_capture?.State == AudioCaptureState.Capturing)
        {
            var packetCount = _capture.PacketsReceived;
            var lastPacket = _capture.LastPacketAtUtc;

            if (packetCount == 0)
            {
                var waitSeconds = _captureStartedAtUtc == DateTimeOffset.MinValue
                    ? 0d
                    : (now - _captureStartedAtUtc).TotalSeconds;
                AudioDiagnosticsText.Text = $"0 real audio packets · {_capture.ActiveSampleRate} Hz · waiting for sound";

                if (waitSeconds >= 2d)
                {
                    SignalHint.Text = $"Capture is open on {_capture.DeviceName ?? "the selected output"}, but Windows has not sent audio packets. Confirm music is routed to this exact output device.";
                }
            }
            else
            {
                var packetAgeMs = lastPacket is null
                    ? double.PositiveInfinity
                    : (now - lastPacket.Value).TotalMilliseconds;
                AudioDiagnosticsText.Text = $"{packetCount:N0} real packets · {_capture.ActiveSampleRate} Hz · RMS {_capture.LastPacketRms:0.000} · last {packetAgeMs:0} ms ago";

                if (packetAgeMs > 2_000)
                    SignalHint.Text = "No fresh audio packet recently. Check the selected Windows output device and per-app audio routing.";
                else if (_wallpaperWindow?.IsAttached == true)
                    SignalHint.Text = "Live system audio is reaching PulseWall.";
            }
        }
        else
        {
            AudioDiagnosticsText.Text = "No WASAPI capture running";
        }

        if (_wallpaperWindow?.IsAttached == true)
        {
            var displayCount = _wallpaperWindow.MonitorCount;
            StatusText.Text = snapshot.IsIdle ? "WALLPAPER ACTIVE" : "LIVE WALLPAPER";
            StatusIndicator.Fill = new SolidColorBrush(Color.FromArgb(255, 82, 225, 196));
            DisplaySummary.Text = displayCount <= 1
                ? $"Wallpaper active · {_wallpaperWindow.HostMode}"
                : $"Wallpaper spans {displayCount} displays · {_wallpaperWindow.HostMode}";

            if (!string.IsNullOrWhiteSpace(_wallpaperWindow.LastAttachError))
                SignalHint.Text = $"Wallpaper re-attach: {_wallpaperWindow.LastAttachError}";
        }
        else
        {
            StatusText.Text = "AMBIENT PREVIEW";
            StatusIndicator.Fill = new SolidColorBrush(Color.FromArgb(255, 112, 143, 167));
        }
    }

    private void ModeButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string mode)
            return;

        _style = mode == "Orbit"
            ? VisualizationStyle.NeonOrbit
            : VisualizationStyle.AuroraSpectrum;

        SetModeButton(AuroraButton, _style == VisualizationStyle.AuroraSpectrum);
        SetModeButton(OrbitButton, _style == VisualizationStyle.NeonOrbit);
        StyleLabel.Text = _style == VisualizationStyle.NeonOrbit ? "NEON ORBIT" : "AURORA SPECTRUM";
        _wallpaperWindow?.SetStyle(_style);

        SaveSettings(_settings with { SelectedStyle = _style });
        PreviewCanvas.Invalidate();
    }

    private static void SetModeButton(Button button, bool selected)
    {
        button.Background = new SolidColorBrush(selected
            ? Color.FromArgb(255, 20, 45, 61)
            : Color.FromArgb(255, 17, 28, 43));
        button.Foreground = new SolidColorBrush(selected
            ? Color.FromArgb(255, 234, 251, 255)
            : Color.FromArgb(255, 198, 210, 224));
        button.BorderBrush = new SolidColorBrush(selected
            ? Color.FromArgb(255, 59, 137, 148)
            : Color.FromArgb(255, 34, 51, 73));
        button.BorderThickness = new Thickness(1);
    }

    private async void ApplyButton_Click(object sender, RoutedEventArgs e)
    {
        await ApplyWallpaperAsync();
    }

    private async Task ApplyWallpaperAsync()
    {
        if (_isBusy || _isClosing)
            return;

        _isBusy = true;
        ApplyButton.IsEnabled = false;
        SignalHint.Text = "Starting audio capture and applying your wallpaper…";

        try
        {
            await StartCaptureAsync();

            if (_wallpaperWindow is not null)
            {
                _wallpaperWindow.SetStyle(_style);
                if (!_wallpaperWindow.EnsureAttached(out var reattachError))
                    throw new InvalidOperationException(reattachError);
            }
            else
            {
                var wallpaper = new WallpaperWindow(_visualizer, _style);
                wallpaper.Activate();

                try
                {
                    await wallpaper.WaitUntilReadyAsync();

                    if (!wallpaper.TryAttachToDesktop(out var attachError))
                        throw new InvalidOperationException(attachError);

                    _wallpaperWindow = wallpaper;
                    wallpaper.Closed += (_, _) =>
                    {
                        if (ReferenceEquals(_wallpaperWindow, wallpaper))
                        {
                            _wallpaperWindow = null;
                            RemoveButton.IsEnabled = false;
                        }
                    };
                }
                catch
                {
                    wallpaper.Close();
                    throw;
                }
            }

            RemoveButton.IsEnabled = true;
            SaveCurrentPreferences(wallpaperWasActive: true);
            SignalHint.Text = $"Applied {(_style == VisualizationStyle.NeonOrbit ? "Neon Orbit" : "Aurora Spectrum")} across the Windows desktop. Play anything to make it react.";
            StatusText.Text = "WALLPAPER ACTIVE";
            RefreshDisplaySummary();
        }
        catch (Exception exception)
        {
            SignalHint.Text = $"Could not apply wallpaper: {exception.Message} Audio capture remains active so the preview can still be tested.";
            StatusText.Text = "WALLPAPER NOT APPLIED";
            // Keep WASAPI running when Explorer refuses the wallpaper HWND.
            // This separates the two failure domains and lets the user verify
            // loopback audio through the live preview before retrying desktop attach.
            SaveCurrentPreferences(wallpaperWasActive: false);
        }
        finally
        {
            ApplyButton.IsEnabled = true;
            _isBusy = false;
        }
    }

    private async Task StartCaptureAsync()
    {
        if (_capture?.State == AudioCaptureState.Capturing)
            return;

        await StopCaptureAsync();

        var selectedDevice = DeviceComboBox.SelectedItem as AudioOutputDevice;
        var capture = new WasapiLoopbackCaptureService(new AudioCaptureOptions
        {
            DeviceId = selectedDevice?.Id,
            SampleRate = 48_000,
            Channels = 2,
            BufferLengthMilliseconds = 60,
            SilenceTimeoutMilliseconds = 140,
            SilenceFrameIntervalMilliseconds = 40,
            QueueCapacity = 8
        });

        var cancellation = new CancellationTokenSource();
        _capture = capture;
        _captureCancellation = cancellation;

        try
        {
            await capture.StartAsync(cancellation.Token);
            _captureStartedAtUtc = DateTimeOffset.UtcNow;
            AudioDiagnosticsText.Text = $"Opened {capture.DeviceName} · {capture.ActiveSampleRate} Hz float32";
            var token = cancellation.Token;
            _captureReader = Task.Run(async () =>
            {
                try
                {
                    await foreach (var frame in capture.ReadFramesAsync(token).ConfigureAwait(false))
                        _visualizer.ProcessFrame(frame);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    // Expected during removal or application shutdown.
                }
                catch (Exception exception)
                {
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        SignalHint.Text = $"Audio stream ended: {exception.Message}";
                        StatusText.Text = "AUDIO ERROR";
                    });
                }
            }, CancellationToken.None);
        }
        catch
        {
            await StopCaptureAsync();
            throw;
        }
    }

    private async void RemoveButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy)
            return;

        _isBusy = true;
        RemoveButton.IsEnabled = false;
        try
        {
            _wallpaperWindow?.Close();
            _wallpaperWindow = null;
            await StopCaptureAsync();
            SaveCurrentPreferences(wallpaperWasActive: false);
            SignalHint.Text = "Wallpaper removed. The normal Windows wallpaper is visible again.";
            StatusText.Text = "AMBIENT PREVIEW";
            RefreshDisplaySummary();
        }
        catch (Exception exception)
        {
            SignalHint.Text = $"Wallpaper removal reported an issue: {exception.Message}";
        }
        finally
        {
            _isBusy = false;
        }
    }

    private async Task StopCaptureAsync()
    {
        var cancellation = _captureCancellation;
        _captureCancellation = null;
        cancellation?.Cancel();

        var capture = _capture;
        _capture = null;
        if (capture is not null)
        {
            try
            {
                await capture.StopAsync();
            }
            catch
            {
                // Disposal below still releases native capture resources.
            }

            await capture.DisposeAsync();
        }

        var reader = _captureReader;
        _captureReader = null;
        if (reader is not null)
        {
            try { await reader; }
            catch (OperationCanceledException) { }
        }

        cancellation?.Dispose();
        _captureStartedAtUtc = DateTimeOffset.MinValue;
    }

    private void DeviceComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing)
            return;

        if (DeviceComboBox.SelectedItem is AudioOutputDevice device)
        {
            SaveSettings(_settings with
            {
                AudioDeviceId = device.Id,
                AudioDeviceName = device.Name
            });
        }

        if (_capture?.State == AudioCaptureState.Capturing)
            SignalHint.Text = "The new output device is saved. Remove and re-apply the wallpaper to switch the active capture stream.";
    }

    private void StartupOptions_Click(object sender, RoutedEventArgs e)
    {
        if (_isInitializing)
            return;

        var launchAtStartup = LaunchAtStartupCheckBox.IsChecked == true;
        var restoreWallpaper = RestoreWallpaperCheckBox.IsChecked == true;

        if (restoreWallpaper && !launchAtStartup)
        {
            launchAtStartup = true;
            LaunchAtStartupCheckBox.IsChecked = true;
        }

        try
        {
            PulseWallStartupManager.SetEnabled(launchAtStartup, restoreWallpaper);
            SaveSettings(_settings with
            {
                StartWithWindows = launchAtStartup,
                RestoreWallpaperOnStartup = restoreWallpaper
            });

            SignalHint.Text = restoreWallpaper
                ? "PulseWall will launch at sign-in and restore your last applied wallpaper."
                : launchAtStartup
                    ? "PulseWall will launch at sign-in. Wallpaper restoration is disabled."
                    : "PulseWall has been removed from Windows startup.";
        }
        catch (Exception exception)
        {
            _isInitializing = true;
            LaunchAtStartupCheckBox.IsChecked = _settings.StartWithWindows;
            RestoreWallpaperCheckBox.IsChecked = _settings.RestoreWallpaperOnStartup;
            _isInitializing = false;
            SignalHint.Text = $"Could not update Windows startup: {exception.Message}";
        }
    }

    private void SaveCurrentPreferences(bool wallpaperWasActive)
    {
        var selectedDevice = DeviceComboBox.SelectedItem as AudioOutputDevice;
        SaveSettings(_settings with
        {
            SelectedStyle = _style,
            AudioDeviceId = selectedDevice?.Id ?? _settings.AudioDeviceId,
            AudioDeviceName = selectedDevice?.Name ?? _settings.AudioDeviceName,
            WallpaperWasActive = wallpaperWasActive
        });
    }

    private void SaveSettings(PulseWallSettings settings)
    {
        _settings = settings;
        try
        {
            _settingsStore.Save(_settings);
        }
        catch (Exception exception)
        {
            SignalHint.Text = $"Could not save preferences: {exception.Message}";
        }
    }

    private void PreviewCanvas_Draw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        var width = (float)PreviewCanvas.ActualWidth;
        var height = (float)PreviewCanvas.ActualHeight;
        if (width < 2f || height < 2f)
            return;

        WallpaperRenderer.Draw(args.DrawingSession, _visualizer.GetSnapshot(), _style, width, height);
    }

    private async void MainWindow_Closed(object sender, WindowEventArgs args)
    {
        if (_isClosing)
            return;

        _isClosing = true;
        _renderTimer.Stop();
        _wallpaperWindow?.Close();
        _wallpaperWindow = null;
        await StopCaptureAsync();
    }
}
