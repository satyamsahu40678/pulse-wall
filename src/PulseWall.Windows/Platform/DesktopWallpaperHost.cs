using System.Runtime.InteropServices;

namespace PulseWall.Windows.Platform;

public enum DesktopHostMode
{
    None,
    WorkerWindow,
    RaisedProgman
}

/// <summary>
/// Hosts the wallpaper HWND in the correct Explorer desktop layer.
/// Windows 11 24H2+ can use the raised Progman desktop; older shells generally
/// use a top-level WorkerW behind the desktop icon view.
/// </summary>
internal sealed class DesktopWallpaperHost : IDisposable
{
    private const uint SpawnWorkerMessage = 0x052C;
    private const uint SmtoNormal = 0x0000;

    private const int GwlStyle = -16;
    private const int GwlExStyle = -20;

    private const long WsChild = 0x40000000L;
    private const long WsVisible = 0x10000000L;
    private const long WsPopup = unchecked((long)0x80000000);
    private const long WsCaption = 0x00C00000L;
    private const long WsThickFrame = 0x00040000L;
    private const long WsSystemMenu = 0x00080000L;
    private const long WsMinimizeBox = 0x00020000L;
    private const long WsMaximizeBox = 0x00010000L;

    private const long WsExLayered = 0x00080000L;
    private const long WsExTransparent = 0x00000020L;
    private const long WsExToolWindow = 0x00000080L;
    private const long WsExNoActivate = 0x08000000L;
    private const long WsExNoRedirectionBitmap = 0x00200000L;

    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpShowWindow = 0x0040;
    private const uint SwpFrameChanged = 0x0020;
    private const uint SwpNoOwnerZOrder = 0x0200;
    private const uint LwaAlpha = 0x00000002;

    private readonly DisplayTopologyService _displayTopology = new();
    private IntPtr _windowHandle;
    private IntPtr _parentHandle;
    private IntPtr _shellViewHandle;
    private IntPtr _backgroundWorkerHandle;
    private DisplayBounds? _lastBounds;
    private DisplayBounds? _targetBounds;
    private DesktopHostMode _mode;
    private bool _disposed;

    public bool HasWindowHandle => _windowHandle != IntPtr.Zero;
    public bool IsAttached { get; private set; }
    public DesktopHostMode Mode => _mode;
    public DisplayBounds? TargetBounds => _targetBounds;
    public IReadOnlyList<DisplayMonitor> ActiveMonitors { get; private set; } = Array.Empty<DisplayMonitor>();

    public bool Attach(IntPtr windowHandle, DisplayBounds targetBounds, out string error)
    {
        if (_disposed)
        {
            error = "Wallpaper host has already been disposed.";
            return false;
        }

        if (windowHandle == IntPtr.Zero || !IsWindow(windowHandle))
        {
            error = "Windows did not provide a valid wallpaper window handle.";
            return false;
        }

        _windowHandle = windowHandle;
        _targetBounds = targetBounds;
        return AttachExisting(out error);
    }

    public bool AttachExisting(out string error)
    {
        if (_disposed || _windowHandle == IntPtr.Zero || !IsWindow(_windowHandle))
        {
            error = "The wallpaper window is no longer available.";
            IsAttached = false;
            return false;
        }

        try
        {
            ActiveMonitors = _displayTopology.GetActiveMonitors();
            if (ActiveMonitors.Count == 0)
                throw new InvalidOperationException("Windows did not report any active displays.");

            var targetBounds = _targetBounds ?? _displayTopology.GetVirtualScreenBounds();
            var desktop = FindDesktopTargets(targetBounds);
            if (desktop.Parent == IntPtr.Zero || desktop.ShellView == IntPtr.Zero)
            {
                error = "Explorer's desktop icon view could not be found. Restart Windows Explorer and retry Apply.";
                IsAttached = false;
                return false;
            }

            var parentChanged = _parentHandle != desktop.Parent;
            var modeChanged = _mode != desktop.Mode;

            // Convert the WinUI top-level HWND to a child before changing its parent.
            // SetParent does not update WS_CHILD/WS_POPUP automatically.
            ApplyWindowStyles(desktop.Mode, out error);
            if (!string.IsNullOrEmpty(error))
            {
                IsAttached = false;
                return false;
            }

            if (parentChanged)
            {
                SetLastError(0);
                _ = SetParent(_windowHandle, desktop.Parent);
                var actualParent = GetParent(_windowHandle);
                if (actualParent != desktop.Parent)
                {
                    var nativeError = Marshal.GetLastWin32Error();
                    error = $"Windows refused to parent PulseWall to the {desktop.Mode} desktop surface. " +
                            $"Expected parent 0x{desktop.Parent.ToInt64():X}, actual 0x{actualParent.ToInt64():X}, " +
                            $"Win32 error {nativeError}.";
                    IsAttached = false;
                    return false;
                }
            }

            var origin = new NativePoint { X = targetBounds.X, Y = targetBounds.Y };
            if (!ScreenToClient(desktop.Parent, ref origin))
            {
                error = $"Windows could not map virtual-screen coordinates (error {Marshal.GetLastWin32Error()}).";
                IsAttached = false;
                return false;
            }

            var boundsChanged = _lastBounds != targetBounds;
            var shellTargetsChanged =
                _shellViewHandle != desktop.ShellView ||
                _backgroundWorkerHandle != desktop.BackgroundWorker;

            if (parentChanged || modeChanged || boundsChanged || shellTargetsChanged || !IsAttached)
            {
                var insertAfter = desktop.Mode == DesktopHostMode.RaisedProgman
                    ? desktop.ShellView
                    : IntPtr.Zero;

                var placed = SetWindowPos(
                    _windowHandle,
                    insertAfter,
                    origin.X,
                    origin.Y,
                    targetBounds.Width,
                    targetBounds.Height,
                    SwpNoActivate | SwpShowWindow | SwpFrameChanged);

                if (!placed)
                {
                    error = $"Windows could not place the wallpaper surface (error {Marshal.GetLastWin32Error()}).";
                    IsAttached = false;
                    return false;
                }

                if (desktop.Mode == DesktopHostMode.RaisedProgman &&
                    desktop.BackgroundWorker != IntPtr.Zero)
                {
                    _ = SetWindowPos(
                        desktop.BackgroundWorker,
                        _windowHandle,
                        0,
                        0,
                        0,
                        0,
                        SwpNoMove | SwpNoSize | SwpNoActivate | SwpNoOwnerZOrder);
                }
            }

            _parentHandle = desktop.Parent;
            _shellViewHandle = desktop.ShellView;
            _backgroundWorkerHandle = desktop.BackgroundWorker;
            _lastBounds = targetBounds;
            _mode = desktop.Mode;
            IsAttached = true;
            error = string.Empty;
            return true;
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or PlatformNotSupportedException or ExternalException)
        {
            error = exception.Message;
            IsAttached = false;
            return false;
        }
    }

    public void SetTargetBounds(DisplayBounds targetBounds)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(DesktopWallpaperHost));

        _targetBounds = targetBounds;
    }

    private void ApplyWindowStyles(DesktopHostMode mode, out string error)
    {
        var style = GetWindowLongPtr(_windowHandle, GwlStyle).ToInt64();
        style &= ~(WsPopup | WsCaption | WsThickFrame | WsSystemMenu | WsMinimizeBox | WsMaximizeBox);
        style |= WsChild | WsVisible;
        SetWindowLongPtr(_windowHandle, GwlStyle, new IntPtr(style));

        var extendedStyle = GetWindowLongPtr(_windowHandle, GwlExStyle).ToInt64();
        extendedStyle |= WsExToolWindow | WsExNoActivate;
        extendedStyle &= ~WsExLayered;
        extendedStyle &= ~WsExTransparent;

        if (mode == DesktopHostMode.RaisedProgman)
            extendedStyle |= WsExLayered | WsExTransparent;

        SetWindowLongPtr(_windowHandle, GwlExStyle, new IntPtr(extendedStyle));

        if (mode == DesktopHostMode.RaisedProgman &&
            !SetLayeredWindowAttributes(_windowHandle, 0, 255, LwaAlpha))
        {
            error = $"Windows could not enable layered wallpaper rendering (error {Marshal.GetLastWin32Error()}).";
            return;
        }

        error = string.Empty;
    }

    private static DesktopTargets FindDesktopTargets(DisplayBounds targetBounds)
    {
        var programManager = FindWindow("Progman", null);
        if (programManager == IntPtr.Zero)
            return default;

        _ = SendMessageTimeout(
            programManager,
            SpawnWorkerMessage,
            new IntPtr(0xD),
            new IntPtr(0x1),
            SmtoNormal,
            1000,
            out _);

        var programManagerExStyle = GetWindowLongPtr(programManager, GwlExStyle).ToInt64();
        var raisedDesktop = (programManagerExStyle & WsExNoRedirectionBitmap) != 0;

        var shellView = FindWindowEx(programManager, IntPtr.Zero, "SHELLDLL_DefView", null);
        var shellViewParent = programManager;
        if (shellView == IntPtr.Zero)
            shellView = FindShellViewInTopLevelWindows(out shellViewParent);

        if (shellView == IntPtr.Zero)
            return default;

        if (raisedDesktop)
        {
            // On Windows 11 24H2+ the raised desktop surface is Progman itself.
            // SHELLDLL_DefView may be discovered under another top-level shell
            // window, but parenting the wallpaper to that sibling is not valid.
            var backgroundWorker = FindWindowEx(programManager, IntPtr.Zero, "WorkerW", null);
            return new DesktopTargets(programManager, shellView, backgroundWorker, DesktopHostMode.RaisedProgman);
        }

        var legacyWorker = FindLegacyWorkerForBounds(targetBounds, shellViewParent);
        if (legacyWorker == IntPtr.Zero)
            return default;

        return new DesktopTargets(legacyWorker, shellView, IntPtr.Zero, DesktopHostMode.WorkerWindow);
    }

    private static IntPtr FindShellViewInTopLevelWindows(out IntPtr shellViewParent)
    {
        var result = IntPtr.Zero;
        var parentResult = IntPtr.Zero;

        EnumWindows((topLevel, _) =>
        {
            var child = FindWindowEx(topLevel, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (child == IntPtr.Zero)
                return true;

            result = child;
            parentResult = topLevel;
            return false;
        }, IntPtr.Zero);

        shellViewParent = parentResult;
        return result;
    }

    private static IntPtr FindLegacyWorkerForBounds(DisplayBounds targetBounds, IntPtr shellViewParent)
    {
        // Multi-monitor Explorer layouts can expose a different WorkerW surface
        // for each display. The old implementation always chose the first one,
        // which could leave a duplicate/extended wallpaper clipped to one screen.
        var candidates = new List<(IntPtr Handle, long Overlap, long Area)>();

        EnumWindows((window, _) =>
        {
            var className = new System.Text.StringBuilder(64);
            if (GetClassName(window, className, className.Capacity) == 0 ||
                !string.Equals(className.ToString(), "WorkerW", StringComparison.Ordinal))
                return true;

            // Do not parent to a WorkerW that owns the desktop icon view itself.
            if (FindWindowEx(window, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                return true;

            if (!GetWindowRect(window, out var rectangle))
                return true;

            var left = Math.Max(targetBounds.X, rectangle.Left);
            var top = Math.Max(targetBounds.Y, rectangle.Top);
            var right = Math.Min(targetBounds.Right, rectangle.Right);
            var bottom = Math.Min(targetBounds.Bottom, rectangle.Bottom);
            var overlapWidth = Math.Max(0, right - left);
            var overlapHeight = Math.Max(0, bottom - top);
            var overlap = (long)overlapWidth * overlapHeight;
            if (overlap <= 0)
                return true;

            var area = (long)Math.Max(0, rectangle.Right - rectangle.Left) *
                       Math.Max(0, rectangle.Bottom - rectangle.Top);
            candidates.Add((window, overlap, area));
            return true;
        }, IntPtr.Zero);

        var bestMatch = candidates
            .OrderByDescending(candidate => candidate.Overlap)
            .ThenByDescending(candidate => candidate.Area)
            .FirstOrDefault();

        return bestMatch.Handle != IntPtr.Zero
            ? bestMatch.Handle
            : FindLegacyWorkerAfterIconView(shellViewParent);
    }

    private static IntPtr FindLegacyWorkerAfterIconView(IntPtr shellViewParent)
    {
        var worker = FindWindowEx(IntPtr.Zero, shellViewParent, "WorkerW", null);
        if (worker != IntPtr.Zero)
            return worker;

        var current = IntPtr.Zero;
        while (true)
        {
            current = FindWindowEx(IntPtr.Zero, current, "WorkerW", null);
            if (current == IntPtr.Zero)
                return IntPtr.Zero;

            var child = FindWindowEx(current, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (child == IntPtr.Zero)
                continue;

            worker = FindWindowEx(IntPtr.Zero, current, "WorkerW", null);
            if (worker != IntPtr.Zero)
                return worker;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        IsAttached = false;
        _windowHandle = IntPtr.Zero;
        _parentHandle = IntPtr.Zero;
        _shellViewHandle = IntPtr.Zero;
        _backgroundWorkerHandle = IntPtr.Zero;
        _lastBounds = null;
        _targetBounds = null;
        _mode = DesktopHostMode.None;
    }

    private readonly record struct DesktopTargets(
        IntPtr Parent,
        IntPtr ShellView,
        IntPtr BackgroundWorker,
        DesktopHostMode Mode);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    private delegate bool EnumWindowsProc(IntPtr window, IntPtr parameter);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindWindow(string? className, string? windowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string? className, string? windowName);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetClassName(IntPtr window, System.Text.StringBuilder className, int maxCount);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr window, out NativeRect rectangle);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr window, uint message, IntPtr wParam, IntPtr lParam,
        uint flags, uint timeout, out IntPtr result);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern void SetLastError(uint errorCode);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetParent(IntPtr child, IntPtr newParent);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetParent(IntPtr window);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetLayeredWindowAttributes(
        IntPtr window, uint colorKey, byte alpha, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ScreenToClient(IntPtr window, ref NativePoint point);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool IsWindow(IntPtr window);
}
