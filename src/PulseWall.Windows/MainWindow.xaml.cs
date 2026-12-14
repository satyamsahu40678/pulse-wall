using System.Globalization;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using PulseWall.Audio;
using PulseWall.Visualization;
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
    private VisualizationStyle _style = VisualizationStyle.SpectrumBars;
    private DateTimeOffset _lastRender = DateTimeOffset.UtcNow;
    private bool _isStartingOrStopping;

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
        VisualizerCanvas.Invalidate();
        PreviewStateText.Text = snapshot.IsIdle ? "AMBIENT MODE" : "LIVE AUDIO";
        LevelBar.Value = Math.Clamp(snapshot.Rms * 400d, 0d, 100d);
        LevelText.Text = snapshot.Rms <= 0.00001f
            ? "— dB"
            : $"{20d * Math.Log10(snapshot.Rms):0.0} dB";

        if (_capture?.State == AudioCaptureState.Capturing && !snapshot.IsIdle)
        {
            StatusText.Text = "LISTENING";
            StatusIndicator.Fill = new SolidColorBrush(Color.FromArgb(255, 82, 225, 196));
            SignalHint.Text = "Windows output audio is driving the visualizer.";
        }
        else if (_capture?.State == AudioCaptureState.Faulted)
        {
            StatusText.Text = "CAPTURE ERROR";
            StatusIndicator.Fill = new SolidColorBrush(Color.FromArgb(255, 255, 145, 110));
            SignalHint.Text = _capture.LastError ?? "The audio endpoint stopped unexpectedly.";
        }
        else
        {
            StatusText.Text = "IDLE PREVIEW";
            StatusIndicator.Fill = new SolidColorBrush(Color.FromArgb(255, 112, 143, 167));
        }
    }

    private void ModeButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string mode)
            return;

        _style = mode switch
        {
            "Waveform" => VisualizationStyle.Waveform,
            "Circular" => VisualizationStyle.CircularSpectrum,
            _ => VisualizationStyle.SpectrumBars
        };

        SetModeButton(BarsButton, _style == VisualizationStyle.SpectrumBars);
        SetModeButton(WaveButton, _style == VisualizationStyle.Waveform);
        SetModeButton(CircleButton, _style == VisualizationStyle.CircularSpectrum);
        StyleLabel.Text = _style switch
        {
            VisualizationStyle.Waveform => "FLOWING WAVEFORM",
            VisualizationStyle.CircularSpectrum => "CIRCULAR SPECTRUM",
            _ => "SPECTRUM BARS"
        };
        VisualizerCanvas.Invalidate();
    }

    private static void SetModeButton(Button button, bool selected)
    {
        button.Background = new SolidColorBrush(selected
            ? Color.FromArgb(255, 21, 48, 68)
            : Color.FromArgb(255, 17, 29, 43));
        button.Foreground = new SolidColorBrush(selected
            ? Color.FromArgb(255, 112, 233, 236)
            : Color.FromArgb(255, 181, 193, 208));
        button.BorderBrush = new SolidColorBrush(selected
            ? Color.FromArgb(255, 38, 86, 106)
            : Color.FromArgb(0, 0, 0, 0));
        button.BorderThickness = new Thickness(selected ? 1 : 0);
    }

    private async void StartButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isStartingOrStopping || _capture?.State == AudioCaptureState.Capturing)
            return;

        _isStartingOrStopping = true;
        StartButton.IsEnabled = false;
        SignalHint.Text = "Starting Windows audio capture…";

        try
        {
            await StopCaptureAsync();
            var selectedDevice = DeviceComboBox.SelectedItem as AudioOutputDevice;
            _capture = new WasapiLoopbackCaptureService(new AudioCaptureOptions
            {
                DeviceId = selectedDevice?.Id,
                SampleRate = 48_000,
                Channels = 2,
                BufferLengthMilliseconds = 60,
                SilenceTimeoutMilliseconds = 140,
                SilenceFrameIntervalMilliseconds = 40,
                QueueCapacity = 8
            });

            _captureCancellation = new CancellationTokenSource();
            await _capture.StartAsync(_captureCancellation.Token);
            var capture = _capture;
            var token = _captureCancellation.Token;
            _captureReader = Task.Run(async () =>
            {
                try
                {
                    await foreach (var frame in capture.ReadFramesAsync(token).ConfigureAwait(false))
                        _visualizer.ProcessFrame(frame);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    // Expected during Stop.
                }
                catch (Exception exception)
                {
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        SignalHint.Text = $"Audio stream ended: {exception.Message}";
                        StatusText.Text = "CAPTURE ERROR";
                    });
                }
            }, CancellationToken.None);

            StopButton.IsEnabled = true;
            SignalHint.Text = $"Listening to {capture.DeviceName ?? "the default Windows output"}.";
        }
        catch (Exception exception)
        {
            await StopCaptureAsync();
            SignalHint.Text = $"Could not start capture: {exception.Message}";
            StatusText.Text = "CAPTURE ERROR";
        }
        finally
        {
            StartButton.IsEnabled = true;
            _isStartingOrStopping = false;
        }
    }

    private async void StopButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isStartingOrStopping)
            return;

        _isStartingOrStopping = true;
        StopButton.IsEnabled = false;
        try
        {
            await StopCaptureAsync();
            SignalHint.Text = "Capture stopped. Ambient animation is still running.";
            StatusText.Text = "IDLE PREVIEW";
        }
        finally
        {
            StartButton.IsEnabled = true;
            _isStartingOrStopping = false;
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
            SignalHint.Text = "Stop capture before changing the selected output device.";
    }

    private async void MainWindow_Closed(object sender, WindowEventArgs args)
    {
        _renderTimer.Stop();
        await StopCaptureAsync();
    }

    private void VisualizerCanvas_Draw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        var width = (float)sender.ActualWidth;
        var height = (float)sender.ActualHeight;
        if (width < 2f || height < 2f)
            return;

        var snapshot = _visualizer.GetSnapshot();
        var session = args.DrawingSession;
        session.Clear(Color.FromArgb(255, 3, 8, 18));

        // Soft ambient background glows give the preview depth without needing image assets.
        session.FillCircle(new System.Numerics.Vector2(width * 0.18f, height * 0.48f),
            Math.Min(width, height) * 0.24f, Color.FromArgb(12, 35, 202, 211));
        session.FillCircle(new System.Numerics.Vector2(width * 0.83f, height * 0.53f),
            Math.Min(width, height) * 0.28f, Color.FromArgb(10, 107, 74, 217));

        switch (_style)
        {
            case VisualizationStyle.Waveform:
                DrawWaveform(session, snapshot.Waveform, width, height);
                break;
            case VisualizationStyle.CircularSpectrum:
                DrawCircular(session, snapshot.Bands, width, height);
                break;
            default:
                DrawBars(session, snapshot.Bands, width, height);
                break;
        }
    }

    private static void DrawBars(CanvasDrawingSession session, float[] bands, float width, float height)
    {
        const float sidePadding = 34f;
        const float bottomPadding = 54f;
        var availableWidth = Math.Max(1f, width - (sidePadding * 2));
        var availableHeight = Math.Max(1f, height - bottomPadding - 28f);
        var gap = Math.Clamp(availableWidth / bands.Length * 0.32f, 2f, 7f);
        var barWidth = Math.Max(1f, (availableWidth - (gap * (bands.Length - 1))) / bands.Length);

        session.DrawLine(sidePadding, height - bottomPadding, width - sidePadding,
            height - bottomPadding, Color.FromArgb(60, 112, 151, 180), 1f);

        for (var index = 0; index < bands.Length; index++)
        {
            var level = Math.Clamp(bands[index], 0f, 1f);
            var minimum = 2.5f;
            var barHeight = Math.Max(minimum, level * availableHeight);
            var x = sidePadding + index * (barWidth + gap);
            var y = height - bottomPadding - barHeight;
            var color = SpectrumColor(index / (float)Math.Max(1, bands.Length - 1), (byte)(175 + (level * 80)));
            session.FillRoundedRectangle(x, y, barWidth, barHeight, barWidth * 0.45f,
                barWidth * 0.45f, color);
            if (level > 0.68f)
                session.FillCircle(new System.Numerics.Vector2(x + (barWidth / 2), y),
                    Math.Max(1.2f, barWidth * 0.35f), Color.FromArgb(100, 111, 246, 237));
        }
    }

    private static void DrawWaveform(CanvasDrawingSession session, float[] points, float width, float height)
    {
        var centerY = height * 0.52f;
        var amplitude = height * 0.34f;
        var left = 32f;
        var right = width - 32f;
        var previous = new System.Numerics.Vector2(left, centerY);

        for (var index = 0; index < points.Length; index++)
        {
            var x = left + (index / (float)(points.Length - 1)) * (right - left);
            var y = centerY - (Math.Clamp(points[index], -1f, 1f) * amplitude);
            var current = new System.Numerics.Vector2(x, y);
            if (index > 0)
            {
                session.DrawLine(previous, current,
                    SpectrumColor(index / (float)(points.Length - 1), 230), 2.8f);
            }
            previous = current;
        }

        session.DrawLine(left, centerY, right, centerY, Color.FromArgb(35, 126, 167, 190), 1f);
    }

    private static void DrawCircular(CanvasDrawingSession session, float[] bands, float width, float height)
    {
        var center = new System.Numerics.Vector2(width / 2f, height / 2f);
        var radius = Math.Min(width, height) * 0.19f;
        session.DrawEllipse(center, radius, radius, Color.FromArgb(70, 105, 160, 186), 1.5f);
        session.DrawEllipse(center, radius * 0.68f, radius * 0.68f, Color.FromArgb(50, 105, 160, 186), 1f);

        for (var index = 0; index < bands.Length; index++)
        {
            var angle = ((Math.PI * 2d * index) / bands.Length) - (Math.PI / 2d);
            var level = Math.Clamp(bands[index], 0f, 1f);
            var inner = radius + 8f;
            var outer = inner + 8f + (level * radius * 0.62f);
            var start = new System.Numerics.Vector2(
                center.X + (float)Math.Cos(angle) * inner,
                center.Y + (float)Math.Sin(angle) * inner);
            var end = new System.Numerics.Vector2(
                center.X + (float)Math.Cos(angle) * outer,
                center.Y + (float)Math.Sin(angle) * outer);
            session.DrawLine(start, end,
                SpectrumColor(index / (float)bands.Length, (byte)(160 + (level * 95))),
                Math.Max(2f, radius * 0.028f));
            session.FillCircle(end, 1.8f, Color.FromArgb(140, 123, 237, 238));
        }

        session.FillCircle(center, 5f, Color.FromArgb(255, 93, 227, 228));
        session.FillCircle(center, 2f, Color.FromArgb(255, 225, 250, 255));
    }

    private static Color SpectrumColor(float position, byte alpha)
    {
        position = Math.Clamp(position, 0f, 1f);
        var stops = new[]
        {
            Color.FromArgb(alpha, 58, 220, 226),
            Color.FromArgb(alpha, 78, 160, 245),
            Color.FromArgb(alpha, 159, 112, 248),
            Color.FromArgb(alpha, 232, 115, 203)
        };
        var scaled = position * (stops.Length - 1);
        var first = Math.Min((int)scaled, stops.Length - 2);
        var blend = scaled - first;
        return Color.FromArgb(
            alpha,
            (byte)(stops[first].R + ((stops[first + 1].R - stops[first].R) * blend)),
            (byte)(stops[first].G + ((stops[first + 1].G - stops[first].G) * blend)),
            (byte)(stops[first].B + ((stops[first + 1].B - stops[first].B) * blend)));
    }
}
