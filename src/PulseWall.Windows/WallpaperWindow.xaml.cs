using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using PulseWall.Visualization;
using PulseWall.Windows.Platform;
using PulseWall.Windows.Rendering;
using System.Numerics;

namespace PulseWall.Windows;

public sealed partial class WallpaperWindow : Window
{
    private readonly AudioVisualizationEngine _visualizer;
    private readonly DispatcherQueueTimer _renderTimer;
    private readonly DispatcherQueueTimer _hostCheckTimer;
    private readonly DesktopWallpaperHost _desktopHost;
    private readonly TaskCompletionSource<bool> _canvasReady =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private VisualizationStyle _style;
    private DisplayBounds _targetBounds;
    private WallpaperDisplayMode _displayMode;
    private IReadOnlyList<DisplayMonitor> _monitors;
    private DateTimeOffset _lastHostCheck = DateTimeOffset.MinValue;

    public WallpaperWindow(
        AudioVisualizationEngine visualizer,
        VisualizationStyle style,
        DisplayBounds targetBounds,
        WallpaperDisplayMode displayMode,
        IReadOnlyList<DisplayMonitor> monitors)
    {
        _visualizer = visualizer ?? throw new ArgumentNullException(nameof(visualizer));
        _style = style;
        _targetBounds = targetBounds;
        _displayMode = displayMode;
        _monitors = monitors?.ToArray() ?? throw new ArgumentNullException(nameof(monitors));

        InitializeComponent();
        Title = "PulseWall Desktop Wallpaper";

        _desktopHost = new DesktopWallpaperHost();
        _renderTimer = DispatcherQueue.CreateTimer();
        _renderTimer.Interval = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / 60);
        _renderTimer.IsRepeating = true;
        _renderTimer.Tick += (_, _) => WallpaperCanvas.Invalidate();
        _renderTimer.Start();

        _hostCheckTimer = DispatcherQueue.CreateTimer();
        _hostCheckTimer.Interval = TimeSpan.FromSeconds(3);
        _hostCheckTimer.IsRepeating = true;
        _hostCheckTimer.Tick += (_, _) =>
        {
            if (DateTimeOffset.UtcNow - _lastHostCheck < TimeSpan.FromSeconds(2))
                return;

            _lastHostCheck = DateTimeOffset.UtcNow;
            if (!EnsureAttached(out var error))
                LastAttachError = error;
        };

        Closed += (_, _) =>
        {
            _renderTimer.Stop();
            _hostCheckTimer.Stop();
            _desktopHost.Dispose();
        };
    }

    public bool IsAttached => _desktopHost.IsAttached;
    public int MonitorCount => _desktopHost.ActiveMonitors.Count;
    public DisplayBounds TargetBounds => _targetBounds;
    public string? LastAttachError { get; private set; }
    public DesktopHostMode HostMode => _desktopHost.Mode;

    public Task WaitUntilReadyAsync(CancellationToken cancellationToken = default) =>
        _canvasReady.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

    private void WallpaperCanvas_Loaded(object sender, RoutedEventArgs e) =>
        _canvasReady.TrySetResult(true);

    public void SetStyle(VisualizationStyle style)
    {
        _style = style;
        WallpaperCanvas.Invalidate();
    }

    public bool SetTargetLayout(
        DisplayBounds targetBounds,
        WallpaperDisplayMode displayMode,
        IReadOnlyList<DisplayMonitor> monitors,
        out string error)
    {
        var layoutChanged = _targetBounds != targetBounds ||
                            _displayMode != displayMode ||
                            !_monitors.SequenceEqual(monitors);
        if (!layoutChanged)
            return EnsureAttached(out error);

        _targetBounds = targetBounds;
        _displayMode = displayMode;
        _monitors = monitors.ToArray();
        _desktopHost.SetTargetBounds(targetBounds);

        var attached = EnsureAttached(out error);
        WallpaperCanvas.Invalidate();
        return attached;
    }

    public bool TryAttachToDesktop(out string error)
    {
        var handle = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var attached = _desktopHost.Attach(handle, _targetBounds, out error);
        LastAttachError = attached ? null : error;

        if (attached)
        {
            _hostCheckTimer.Start();
            WallpaperCanvas.Invalidate();
        }

        return attached;
    }

    public bool EnsureAttached(out string error)
    {
        if (!_desktopHost.HasWindowHandle)
        {
            error = "The wallpaper window handle is not available.";
            LastAttachError = error;
            return false;
        }

        var attached = _desktopHost.AttachExisting(out error);
        LastAttachError = attached ? null : error;

        if (attached)
            WallpaperCanvas.Invalidate();

        return attached;
    }

    private void WallpaperCanvas_Draw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        var width = (float)WallpaperCanvas.ActualWidth;
        var height = (float)WallpaperCanvas.ActualHeight;
        if (width < 2f || height < 2f)
            return;

        var snapshot = _visualizer.GetSnapshot();
        if (_displayMode != WallpaperDisplayMode.Duplicate)
        {
            // Extend is one composition across the full virtual desktop.
            // PC-only and second-only are monitor-sized single surfaces.
            WallpaperRenderer.Draw(args.DrawingSession, snapshot, _style, width, height);
            return;
        }

        // Duplicate repeats the same design once inside every physical monitor
        // rectangle, all painted by this single desktop HWND. The layout is
        // independent of Explorer's per-monitor WorkerW implementation.
        var scaleX = width / Math.Max(1f, _targetBounds.Width);
        var scaleY = height / Math.Max(1f, _targetBounds.Height);
        var originalTransform = args.DrawingSession.Transform;

        try
        {
            var clearCanvas = true;
            foreach (var monitor in _monitors)
            {
                var offsetX = (monitor.Bounds.X - _targetBounds.X) * scaleX;
                var offsetY = (monitor.Bounds.Y - _targetBounds.Y) * scaleY;
                args.DrawingSession.Transform =
                    Matrix3x2.CreateScale(scaleX, scaleY) *
                    Matrix3x2.CreateTranslation(offsetX, offsetY) *
                    originalTransform;

                WallpaperRenderer.Draw(
                    args.DrawingSession,
                    snapshot,
                    _style,
                    monitor.Bounds.Width,
                    monitor.Bounds.Height,
                    clearCanvas);

                clearCanvas = false;
            }
        }
        finally
        {
            args.DrawingSession.Transform = originalTransform;
        }
    }
}
