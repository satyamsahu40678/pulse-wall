using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Windowing;
using WinRT.Interop;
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
    private readonly DisplayTopologyService _displayTopology = new();
    private readonly PulseWallSettingsStore _settingsStore = new();
    private readonly DispatcherQueueTimer _renderTimer;
    private readonly DispatcherQueueTimer _displayRefreshTimer;
    private readonly Dictionary<string, WallpaperWindow> _wallpaperWindows =
        new(StringComparer.OrdinalIgnoreCase);

    private PulseWallSettings _settings = new();
    private MultiEndpointLoopbackCaptureService? _capture;
    private CancellationTokenSource? _captureCancellation;
    private Task? _captureReader;
    private WallpaperWindow? _wallpaperWindow;
    private VisualizationStyle _style = VisualizationStyle.AuroraSpectrum;
    private VisualizationStyle _activeStyle = VisualizationStyle.AuroraSpectrum;
    private WallpaperDisplayMode _displayMode = WallpaperDisplayMode.Extend;
    private WallpaperDisplayMode _activeDisplayMode = WallpaperDisplayMode.Extend;
    private DateTimeOffset _lastRender = DateTimeOffset.UtcNow;
    private bool _isBusy;
    private bool _isClosing;
    private bool _isInitializing = true;
    private bool _isSyncingWallpaperTargets;
    private bool _secondScreenFallback;
    private string? _lastAppliedDisplayTopologySignature;
    private DateTimeOffset _captureStartedAtUtc = DateTimeOffset.MinValue;
    private AppWindow? _appWindow;
    private PulseWallTrayIcon? _trayIcon;
    private bool _allowClose;

    public MainWindow(bool restoreWallpaperOnStartup = false)
    {
        InitializeComponent();
        Title = "PulseWall";
        ConfigureNativeWindowChrome();

        _settings = _settingsStore.Load();
        _style = _settings.SelectedStyle;
        _activeStyle = _settings.AppliedStyle ?? _settings.SelectedStyle;
        _displayMode = _settings.SelectedDisplayMode;
        _activeDisplayMode = _settings.AppliedDisplayMode ?? _settings.SelectedDisplayMode;
        if (restoreWallpaperOnStartup &&
            _settings.StartWithWindows &&
            _settings.RestoreWallpaperOnStartup &&
            _settings.WallpaperWasActive)
        {
            // Startup restoration must restore the last applied layout, not a
            // newly selected mode that the user never committed with Apply.
            _displayMode = _activeDisplayMode;
            _style = _activeStyle;
        }
        DisplayModeComboBox.SelectedIndex = (int)_displayMode;

        RefreshDisplaySummary();
        SetModeButton(AuroraButton, _style == VisualizationStyle.AuroraSpectrum);
        SetModeButton(OrbitButton, _style == VisualizationStyle.NeonOrbit);
        StyleLabel.Text = _style == VisualizationStyle.NeonOrbit ? "Neon Orbit" : "Aurora Spectrum";
        LaunchAtStartupCheckBox.IsChecked = _settings.StartWithWindows;
        RestoreWallpaperCheckBox.IsChecked = _settings.RestoreWallpaperOnStartup;
        _isInitializing = false;
        UpdateWallpaperActionState();

        _renderTimer = DispatcherQueue.CreateTimer();
        _renderTimer.Interval = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / 60);
        _renderTimer.IsRepeating = true;
        _renderTimer.Tick += RenderTimer_Tick;
        _renderTimer.Start();

        _displayRefreshTimer = DispatcherQueue.CreateTimer();
        _displayRefreshTimer.Interval = TimeSpan.FromSeconds(1);
        _displayRefreshTimer.IsRepeating = true;
        _displayRefreshTimer.Tick += (_, _) =>
        {
            if (!_isClosing && !_isBusy && !_isSyncingWallpaperTargets &&
                _wallpaperWindows.Count > 0 && HasDisplayTopologyChanged())
            {
                _ = SynchronizeWallpaperTargetsFromTimerAsync();
            }
        };
        _displayRefreshTimer.Start();

        Closed += MainWindow_Closed;

        if (restoreWallpaperOnStartup &&
            _settings.StartWithWindows &&
            _settings.RestoreWallpaperOnStartup &&
            _settings.WallpaperWasActive)
        {
            DispatcherQueue.TryEnqueue(() => _ = ApplyWallpaperAsync());
        }
    }

    private void ConfigureNativeWindowChrome()
    {
        // Retain the native Windows frame, resize border and caption controls.
        // Only the title-bar palette and application icon are customized.
        var hwnd = WindowNative.GetWindowHandle(this);
        var windowId = Win32Interop.GetWindowIdFromWindow(hwnd);
        var appWindow = AppWindow.GetFromWindowId(windowId);
        _appWindow = appWindow;
        appWindow.Title = "PulseWall";
        appWindow.Resize(new global::Windows.Graphics.SizeInt32(1360, 860));
        appWindow.Closing += AppWindow_Closing;
        _trayIcon = new PulseWallTrayIcon(hwnd, ShowControlWindow, ExitFromTray);

        var titleBar = appWindow.TitleBar;
        var chrome = Color.FromArgb(255, 22, 29, 39);
        var activeText = Color.FromArgb(255, 244, 248, 255);
        titleBar.ExtendsContentIntoTitleBar = false;
        titleBar.BackgroundColor = chrome;
        titleBar.ForegroundColor = activeText;
        titleBar.ButtonBackgroundColor = chrome;
        titleBar.ButtonForegroundColor = activeText;
        titleBar.ButtonHoverBackgroundColor = Color.FromArgb(255, 30, 48, 71);
        titleBar.ButtonHoverForegroundColor = activeText;
        titleBar.ButtonPressedBackgroundColor = Color.FromArgb(255, 48, 65, 94);
        titleBar.ButtonPressedForegroundColor = activeText;
        titleBar.InactiveBackgroundColor = Color.FromArgb(255, 12, 18, 30);
        titleBar.InactiveForegroundColor = Color.FromArgb(255, 139, 156, 178);
        titleBar.ButtonInactiveBackgroundColor = Color.FromArgb(255, 12, 18, 30);
        titleBar.ButtonInactiveForegroundColor = Color.FromArgb(255, 139, 156, 178);

        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "PulseWall.ico");
        if (File.Exists(iconPath))
        {
            try
            {
                appWindow.SetIcon(iconPath);
            }
            catch
            {
                // The executable's embedded icon remains available as a fallback.
            }
        }
    }

    private void AppWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        // The desktop surface and audio engine belong to this background
        // process. Closing the control window must not destroy either one.
        if (_allowClose)
            return;

        args.Cancel = true;
        sender.Hide();
    }

    private void ShowControlWindow()
    {
        if (_isClosing)
            return;

        _appWindow?.Show();
        Activate();
    }

    private void ExitFromTray()
    {
        if (_isClosing)
            return;

        _allowClose = true;
        _trayIcon?.Dispose();
        _trayIcon = null;
        Close();
    }

    private void RefreshDisplaySummary()
    {
        try
        {
            var monitors = _displayTopology.GetActiveMonitors();
            var virtualBounds = _displayTopology.GetVirtualScreenBounds();
            var displayMode = _wallpaperWindows.Count > 0 ? _activeDisplayMode : _displayMode;
            var layout = DisplayModeLabel(displayMode);
            _secondScreenFallback = IsSecondScreenFallback(monitors, displayMode);
            var suffix = _secondScreenFallback ? " · second screen unavailable — using PC screen" : string.Empty;
            DisplaySummary.Text = $"{monitors.Count} connected display(s) · wallpaper: {layout}{suffix} · virtual desktop {virtualBounds.Width} × {virtualBounds.Height}";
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
        // Once the desktop wallpaper is active, the wallpaper window is the
        // only canvas that needs continuous redraws. Keep the control app's
        // audio meters/status live without drawing the same composition twice.
        if (_wallpaperWindows.Count == 0)
            PreviewCanvas.Invalidate();
        PreviewStateText.Text = snapshot.IsIdle ? "Ambient animation" : "Reacting to audio";
        LevelBar.Value = Math.Clamp(snapshot.Rms * 400d, 0d, 100d);
        LevelText.Text = snapshot.Rms <= 0.00001f
            ? "Idle"
            : $"{20d * Math.Log10(snapshot.Rms):0.0} dB";

        if (_capture is not null && _capture.ActiveEndpointCount == 0 && _capture.LastError is not null)
        {
            StatusText.Text = "Checking audio";
            StatusIndicator.Fill = new SolidColorBrush(Color.FromArgb(255, 255, 183, 112));
            SignalHint.Text = _capture.LastError;
            AudioEndpointSummary.Text = "Waiting for an available Windows playback output…";
            AudioDiagnosticsText.Text = "No output endpoint is currently available.";
        }
        else if (_capture is not null)
        {
            var packetCount = _capture.PacketsReceived;
            var lastPacket = _capture.LastPacketAtUtc;
            var endpointCount = _capture.ActiveEndpointCount;
            AudioEndpointSummary.Text = endpointCount == 1
                ? "Automatically monitoring 1 output device"
                : $"Automatically monitoring {endpointCount} output devices";

            if (packetCount == 0 || lastPacket is null)
            {
                var waitSeconds = _captureStartedAtUtc == DateTimeOffset.MinValue
                    ? 0d
                    : (now - _captureStartedAtUtc).TotalSeconds;
                AudioDiagnosticsText.Text = $"{packetCount:N0} packets · waiting for audio on any output";

                if (waitSeconds >= 2d)
                    SignalHint.Text = "Play audio on any active Windows output. PulseWall will follow the device carrying sound.";
            }
            else
            {
                var packetAgeMs = (now - lastPacket.Value).TotalMilliseconds;
                AudioDiagnosticsText.Text = $"{packetCount:N0} packets · {_capture.LastPacketRms:0.000} RMS · {packetAgeMs:0} ms ago";
                if (packetAgeMs > 2_000)
                    SignalHint.Text = "Listening to all active outputs. Waiting for the next audible stream…";
                else if (_wallpaperWindow?.IsAttached == true)
                    SignalHint.Text = $"Live audio detected from {_capture.ActiveDeviceName ?? "a Windows output"}.";
            }
        }
        else
        {
            AudioEndpointSummary.Text = "Audio monitoring starts automatically when you apply.";
            AudioDiagnosticsText.Text = "No audio monitoring running";
        }

        if (_wallpaperWindows.Count > 0 && _wallpaperWindows.Values.All(window => window.IsAttached))
        {
            StatusText.Text = snapshot.IsIdle ? "Wallpaper active" : "Live wallpaper";
            StatusIndicator.Fill = new SolidColorBrush(Color.FromArgb(255, 82, 225, 196));
            var fallbackLabel = _secondScreenFallback ? " · second screen unavailable — using PC screen" : string.Empty;
            DisplaySummary.Text = $"{DisplayModeLabel(_activeDisplayMode)} · {_wallpaperWindows.Count} wallpaper surface(s) active{fallbackLabel}";

            var attachError = _wallpaperWindows.Values
                .Select(window => window.LastAttachError)
                .FirstOrDefault(error => !string.IsNullOrWhiteSpace(error));
            if (!string.IsNullOrWhiteSpace(attachError))
                SignalHint.Text = $"Wallpaper re-attach: {attachError}";
        }
        else
        {
            StatusText.Text = "Preview mode";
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
        StyleLabel.Text = _style == VisualizationStyle.NeonOrbit ? "Neon Orbit" : "Aurora Spectrum";
        SaveSettings(_settings with { SelectedStyle = _style });
        PreviewCanvas.Invalidate();
        UpdateWallpaperActionState();
    }

    private void SetModeButton(Button button, bool selected)
    {
        button.Background = new SolidColorBrush(selected
            ? Color.FromArgb(255, 35, 60, 66)
            : Color.FromArgb(255, 32, 43, 53));
        button.Foreground = new SolidColorBrush(selected
            ? Color.FromArgb(255, 241, 251, 250)
            : Color.FromArgb(255, 217, 225, 231));
        button.BorderBrush = new SolidColorBrush(selected
            ? Color.FromArgb(255, 90, 157, 152)
            : Color.FromArgb(255, 57, 71, 84));
        button.BorderThickness = new Thickness(1);

        if (button.Tag is string mode)
        {
            var selectedMark = mode == "Orbit" ? OrbitSelectedMark : AuroraSelectedMark;
            selectedMark.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private async void ApplyButton_Click(object sender, RoutedEventArgs e)
    {
        await ApplyWallpaperAsync();
    }

    private bool IsWallpaperApplied =>
        _wallpaperWindows.Count > 0 && _wallpaperWindows.Values.All(window => window.IsAttached);

    private void UpdateWallpaperActionState()
    {
        var hasWallpaperSurface = _wallpaperWindows.Count > 0;
        var isApplied = IsWallpaperApplied;
        var hasPendingChanges = isApplied &&
            (_activeDisplayMode != _displayMode || _activeStyle != _style);

        ApplyButton.IsEnabled = !_isBusy && (!isApplied || hasPendingChanges);
        RemoveButton.IsEnabled = hasWallpaperSurface && !_isBusy;
        ApplyButtonLabel.Text = _isBusy
            ? "Please wait…"
            : !isApplied
                ? "Apply wallpaper"
                : hasPendingChanges
                    ? "Apply changes"
                    : "Wallpaper applied";

        WallpaperStateHeading.Text = _isBusy
            ? "Updating your desktop…"
            : !hasWallpaperSurface
                ? "No wallpaper applied"
                : isApplied
                    ? "Wallpaper is applied"
                    : "Wallpaper needs attention";

        WallpaperStateSummary.Text = _isBusy
            ? "PulseWall is updating the desktop wallpaper surface."
            : !hasWallpaperSurface
                ? "Your normal Windows wallpaper is visible. Apply a wallpaper when you are ready."
                : !isApplied
                    ? "The wallpaper surface is not currently attached to the desktop. Remove it or try applying again."
                    : $"{(_activeStyle == VisualizationStyle.NeonOrbit ? "Neon Orbit" : "Aurora Spectrum")} · {DisplayModeLabel(_activeDisplayMode)}. " +
                      (hasPendingChanges ? "You have unapplied changes." : "Your live wallpaper is running behind desktop icons.");
    }

    private async Task ApplyWallpaperAsync()
    {
        if (_isBusy || _isClosing)
            return;

        _isBusy = true;
        UpdateWallpaperActionState();
        SignalHint.Text = "Starting audio capture and applying your wallpaper…";

        try
        {
            await StartCaptureAsync();
            await SynchronizeWallpaperTargetsAsync(_displayMode, _style);

            SaveCurrentPreferences(wallpaperWasActive: IsWallpaperApplied);
            SignalHint.Text = _secondScreenFallback
                ? "Second screen is not connected, so PulseWall is using the PC screen. Windows display settings were not changed."
                : $"Applied {(_style == VisualizationStyle.NeonOrbit ? "Neon Orbit" : "Aurora Spectrum")} to {DisplayModeLabel(_displayMode)}. Windows display settings were not changed.";
            StatusText.Text = "Wallpaper active";
            RefreshDisplaySummary();
        }
        catch (Exception exception)
        {
            SignalHint.Text = $"Could not apply wallpaper: {exception.Message} Audio capture remains active so the preview can still be tested.";
            StatusText.Text = "Apply failed";
            // Keep WASAPI running when Explorer refuses the wallpaper HWND.
            // This separates the two failure domains and lets the user verify
            // loopback audio through the live preview before retrying desktop attach.
            SaveCurrentPreferences(wallpaperWasActive: IsWallpaperApplied);
        }
        finally
        {
            _isBusy = false;
            UpdateWallpaperActionState();
        }
    }

    private async Task StartCaptureAsync()
    {
        if (_capture?.ActiveEndpointCount > 0)
            return;

        await StopCaptureAsync();

        var capture = new MultiEndpointLoopbackCaptureService(new AudioCaptureOptions
        {
            SampleRate = 48_000,
            Channels = 2,
            BufferLengthMilliseconds = 60,
            SilenceTimeoutMilliseconds = 60,
            SilenceFrameIntervalMilliseconds = 16,
            QueueCapacity = 8
        });

        var cancellation = new CancellationTokenSource();
        _capture = capture;
        _captureCancellation = cancellation;

        try
        {
            await capture.StartAsync(cancellation.Token);
            _captureStartedAtUtc = DateTimeOffset.UtcNow;
            AudioEndpointSummary.Text = capture.ActiveEndpointCount == 1
                ? "Automatically monitoring 1 output device"
                : $"Automatically monitoring {capture.ActiveEndpointCount} output devices";
            AudioDiagnosticsText.Text = "Waiting for audio on any active output…";
            if (capture.ActiveEndpointCount == 0 && capture.LastError is not null)
                SignalHint.Text = capture.LastError;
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
                        StatusText.Text = "Audio error";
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
        UpdateWallpaperActionState();
        try
        {
            foreach (var wallpaper in _wallpaperWindows.Values.ToArray())
                wallpaper.Close();
            _wallpaperWindows.Clear();
            _wallpaperWindow = null;
            await StopCaptureAsync();
            SaveCurrentPreferences(wallpaperWasActive: false);
            SignalHint.Text = "Wallpaper removed. The normal Windows wallpaper is visible again.";
            StatusText.Text = "Preview mode";
            RefreshDisplaySummary();
        }
        catch (Exception exception)
        {
            SignalHint.Text = $"Wallpaper removal reported an issue: {exception.Message}";
        }
        finally
        {
            _isBusy = false;
            RefreshDisplaySummary();
            UpdateWallpaperActionState();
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

    private void DisplayModeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || DisplayModeComboBox.SelectedIndex < 0)
            return;

        _displayMode = (WallpaperDisplayMode)DisplayModeComboBox.SelectedIndex;
        SaveSettings(_settings with { SelectedDisplayMode = _displayMode });
        SignalHint.Text = $"{DisplayModeLabel(_displayMode)} selected. Apply changes to update the desktop; Windows display settings stay unchanged.";
        UpdateWallpaperActionState();

        // Selection is a pending preference. The running desktop wallpaper
        // changes only when Apply is pressed.
    }

    private static string DisplayModeLabel(WallpaperDisplayMode mode) =>
        mode switch
        {
            WallpaperDisplayMode.PcScreenOnly => "PC screen only",
            WallpaperDisplayMode.SecondScreenOnly => "Second screen only",
            WallpaperDisplayMode.Duplicate => "Duplicate on each screen",
            WallpaperDisplayMode.Extend => "Extend across screens",
            _ => "Extend across screens"
        };

    private static bool IsSecondScreenFallback(
        IReadOnlyList<DisplayMonitor> monitors,
        WallpaperDisplayMode mode) =>
        mode == WallpaperDisplayMode.SecondScreenOnly &&
        !monitors.Any(monitor => !monitor.IsPrimary);

    private WallpaperTarget ResolveWallpaperTargets(WallpaperDisplayMode mode)
    {
        var monitors = _displayTopology.GetActiveMonitors();
        if (monitors.Count == 0)
            throw new InvalidOperationException("Windows did not report any active displays.");

        _secondScreenFallback = IsSecondScreenFallback(monitors, mode);
        var virtualBounds = _displayTopology.GetVirtualScreenBounds();
        return WallpaperTargetResolver.Resolve(monitors, mode, virtualBounds);
    }

    private string GetDisplayTopologySignature()
    {
        var monitors = _displayTopology.GetActiveMonitors();
        return string.Join("|", monitors
            .OrderBy(monitor => monitor.DeviceName, StringComparer.OrdinalIgnoreCase)
            .Select(monitor =>
                $"{monitor.DeviceName}:{monitor.Bounds.X},{monitor.Bounds.Y}," +
                $"{monitor.Bounds.Width}x{monitor.Bounds.Height}:{monitor.IsPrimary}"));
    }

    private bool HasDisplayTopologyChanged()
    {
        try
        {
            return !string.Equals(
                _lastAppliedDisplayTopologySignature,
                GetDisplayTopologySignature(),
                StringComparison.Ordinal);
        }
        catch
        {
            return false;
        }
    }

    private async Task SynchronizeWallpaperTargetsFromTimerAsync()
    {
        try
        {
            // Display topology can change while a different mode is merely
            // selected in the UI. Hot-plug reconciliation preserves the layout
            // that was actually applied until the user presses Apply.
            await SynchronizeWallpaperTargetsAsync(_activeDisplayMode, _activeStyle);
        }
        catch (Exception exception)
        {
            SignalHint.Text = $"Display target update: {exception.Message}";
        }
    }

    private async Task SynchronizeWallpaperTargetsAsync(WallpaperDisplayMode mode, VisualizationStyle style)
    {
        if (_isSyncingWallpaperTargets || _isClosing)
            return;

        _isSyncingWallpaperTargets = true;
        try
        {
            var resolvedTarget = ResolveWallpaperTargets(mode);
            var targets = new[] { resolvedTarget };
            var desiredKeys = targets.Select(item => item.Key)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var stale in _wallpaperWindows.Keys
                         .Where(key => !desiredKeys.Contains(key))
                         .ToArray())
            {
                var window = _wallpaperWindows[stale];
                _wallpaperWindows.Remove(stale);
                window.Close();
            }

            foreach (var target in targets)
            {
                if (_wallpaperWindows.TryGetValue(target.Key, out var existing))
                {
                    existing.SetStyle(style);
                    if (!existing.SetTargetLayout(
                            target.Bounds,
                            target.Mode,
                            target.Monitors,
                            out var attachError))
                        throw new InvalidOperationException(attachError);
                    continue;
                }

                var wallpaper = new WallpaperWindow(
                    _visualizer,
                    style,
                    target.Bounds,
                    target.Mode,
                    target.Monitors);
                wallpaper.Activate();
                try
                {
                    await wallpaper.WaitUntilReadyAsync();
                    if (!wallpaper.TryAttachToDesktop(out var attachError))
                        throw new InvalidOperationException(attachError);

                    _wallpaperWindows[target.Key] = wallpaper;
                    wallpaper.Closed += (_, _) =>
                    {
                        if (_wallpaperWindows.TryGetValue(target.Key, out var current) &&
                            ReferenceEquals(current, wallpaper))
                            _wallpaperWindows.Remove(target.Key);

                        UpdatePrimaryWallpaperWindow();
                        UpdateWallpaperActionState();
                    };
                }
                catch
                {
                    wallpaper.Close();
                    throw;
                }
            }

            UpdatePrimaryWallpaperWindow();
            _lastAppliedDisplayTopologySignature = GetDisplayTopologySignature();
            _activeDisplayMode = mode;
            _activeStyle = style;
            RefreshDisplaySummary();
            UpdateWallpaperActionState();
        }
        finally
        {
            _isSyncingWallpaperTargets = false;
        }
    }

    private void UpdatePrimaryWallpaperWindow()
    {
        _wallpaperWindow = _wallpaperWindows.Values.FirstOrDefault();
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
        SaveSettings(_settings with
        {
            SelectedStyle = _style,
            SelectedDisplayMode = _displayMode,
            AppliedDisplayMode = _activeDisplayMode,
            AppliedStyle = _activeStyle,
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
        _trayIcon?.Dispose();
        _trayIcon = null;
        _renderTimer.Stop();
        _displayRefreshTimer.Stop();
        foreach (var wallpaper in _wallpaperWindows.Values.ToArray())
            wallpaper.Close();
        _wallpaperWindows.Clear();
        _wallpaperWindow = null;
        await StopCaptureAsync();
    }
}
