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
    private DisplayBounds _renderBounds;
    private bool _isExtended;
    private DateTimeOffset _lastHostCheck = DateTimeOffset.MinValue;

    public WallpaperWindow(
        AudioVisualizationEngine visualizer,
        VisualizationStyle style,
        DisplayBounds targetBounds,
        DisplayBounds renderBounds,
        bool isExtended)
    {
        _visualizer = visualizer ?? throw new ArgumentNullException(nameof(visualizer));
        _style = style;
        _targetBounds = targetBounds;
        _renderBounds = renderBounds;
        _isExtended = isExtended;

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

    public bool SetTargetBounds(
        DisplayBounds targetBounds,
        DisplayBounds renderBounds,
        bool isExtended,
        out string error)
    {
        var placementChanged = _targetBounds != targetBounds;
        var renderChanged = _renderBounds != renderBounds || _isExtended != isExtended;
        if (!placementChanged && !renderChanged)
            return EnsureAttached(out error);

        _targetBounds = targetBounds;
        _renderBounds = renderBounds;
        _isExtended = isExtended;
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
        if (!_isExtended)
        {
            WallpaperRenderer.Draw(args.DrawingSession, snapshot, _style, width, height);
            return;
        }

        // Each monitor owns a correctly clipped desktop surface. For Extend,
        // draw the same virtual-desktop composition into each surface with the
        // monitor's virtual offset translated out of view. This avoids relying
        // on one Explorer WorkerW being large enough to cover every display.
        var scaleX = width / Math.Max(1f, _targetBounds.Width);
        var scaleY = height / Math.Max(1f, _targetBounds.Height);
        var offsetX = (_targetBounds.X - _renderBounds.X) * scaleX;
        var offsetY = (_targetBounds.Y - _renderBounds.Y) * scaleY;
        var previousTransform = args.DrawingSession.Transform;
        args.DrawingSession.Transform =
            Matrix3x2.CreateTranslation(-offsetX, -offsetY) * previousTransform;
        try
        {
            WallpaperRenderer.Draw(
                args.DrawingSession,
                snapshot,
                _style,
                _renderBounds.Width * scaleX,
                _renderBounds.Height * scaleY);
        }
        finally
        {
            args.DrawingSession.Transform = previousTransform;
        }
    }
}
