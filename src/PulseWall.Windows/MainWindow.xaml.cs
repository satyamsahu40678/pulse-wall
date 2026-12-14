using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using PulseWall.Audio;
using PulseWall.Visualization;
using PulseWall.Windows.Rendering;
using Windows.UI;

namespace PulseWall.Windows;

public sealed partial class MainWindow : Window
{
    private readonly AudioVisualizationEngine _visualizer = new();
    private readonly AudioOutputDeviceCatalog _deviceCatalog = new();
    private readonly DispatcherQueueTimer _renderTimer;

    private WasapiLoopbackCaptureService? _capture;
    private CancellationTokenSource? _captureCancellation;
    private Task? _captureReader;
    private WallpaperWindow? _wallpaperWindow;
    private VisualizationStyle _style = VisualizationStyle.AuroraSpectrum;
    private DateTimeOffset _lastRender = DateTimeOffset.UtcNow;
    private bool _isBusy;
    private bool _isClosing;

    public MainWindow()
    {
        InitializeComponent();
        Title = "PulseWall — Audio-Reactive Wallpaper";

        RefreshDevices();
        _renderTimer = DispatcherQueue.CreateTimer();
        _renderTimer.Interval = TimeSpan.FromMilliseconds(16);
        _renderTimer.IsRepeating = true;
        _renderTimer.Tick += RenderTimer_Tick;
        _renderTimer.Start();

        Closed += MainWindow_Closed;
    }

    private void RefreshDevices()
    {
        try
        {
            var devices = _deviceCatalog.GetActiveOutputDevices();
            DeviceComboBox.ItemsSource = devices;
            DeviceComboBox.DisplayMemberPath = nameof(AudioOutputDevice.Name);
            DeviceComboBox.SelectedItem = devices.FirstOrDefault(device => device.IsDefault)
                ?? devices.FirstOrDefault();

            if (devices.Count == 0)
                SignalHint.Text = "No active output device was found. Connect or enable a speaker/headphone device.";
        }
        catch (Exception exception)
        {
            SignalHint.Text = $"Unable to list audio devices: {exception.Message}";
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

        if (_wallpaperWindow?.IsAttached == true)
        {
            StatusText.Text = snapshot.IsIdle ? "WALLPAPER ACTIVE" : "LIVE WALLPAPER";
            StatusIndicator.Fill = new SolidColorBrush(Color.FromArgb(255, 82, 225, 196));
        }
        else if (_capture?.State == AudioCaptureState.Faulted)
        {
            StatusText.Text = "AUDIO ERROR";
            StatusIndicator.Fill = new SolidColorBrush(Color.FromArgb(255, 255, 145, 110));
            SignalHint.Text = _capture.LastError ?? "The audio endpoint stopped unexpectedly.";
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

        _style = mode switch
        {
            "Orbit" => VisualizationStyle.NeonOrbit,
            _ => VisualizationStyle.AuroraSpectrum
        };

        SetModeButton(AuroraButton, _style == VisualizationStyle.AuroraSpectrum);
        SetModeButton(OrbitButton, _style == VisualizationStyle.NeonOrbit);
        StyleLabel.Text = _style == VisualizationStyle.NeonOrbit ? "NEON ORBIT" : "AURORA SPECTRUM";
        _wallpaperWindow?.SetStyle(_style);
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
        if (_isBusy)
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

                if (!wallpaper.TryAttachToDesktop(out var attachError))
                {
                    wallpaper.Close();
                    throw new InvalidOperationException(attachError);
                }

                _wallpaperWindow = wallpaper;
                wallpaper.Closed += (_, _) =>
                {
                    if (ReferenceEquals(_wallpaperWindow, wallpaper))
                        _wallpaperWindow = null;
                };
            }

            RemoveButton.IsEnabled = true;
            SignalHint.Text = $"Applied {(_style == VisualizationStyle.NeonOrbit ? "Neon Orbit" : "Aurora Spectrum")} to the desktop. Play anything to make it react.";
            StatusText.Text = "WALLPAPER ACTIVE";
        }
        catch (Exception exception)
        {
            SignalHint.Text = $"Could not apply wallpaper: {exception.Message}";
            StatusText.Text = "NOT APPLIED";
            if (_wallpaperWindow is null)
                await StopCaptureAsync();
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
            SignalHint.Text = "Wallpaper removed. The normal Windows wallpaper is visible again.";
            StatusText.Text = "AMBIENT PREVIEW";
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
    }

    private void DeviceComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_capture?.State == AudioCaptureState.Capturing)
            SignalHint.Text = "Remove the wallpaper before changing the audio output device.";
    }

    private void PreviewCanvas_Draw(object sender, Microsoft.Graphics.Canvas.UI.Xaml.CanvasDrawEventArgs args)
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
