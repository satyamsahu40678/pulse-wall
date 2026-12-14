using System.Runtime.InteropServices;

namespace PulseWall.Windows.Platform;

/// <summary>
/// Hosts a borderless WinUI surface in the Explorer WorkerW desktop layer. The
/// window covers the virtual desktop and uses a layered transparent style so
/// mouse input continues to reach the desktop icons below it.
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

    private const uint SwpNoActivate = 0x0010;
    private const uint SwpShowWindow = 0x0040;
    private const uint SwpFrameChanged = 0x0020;
    private const uint LwaAlpha = 0x00000002;

    private readonly DisplayTopologyService _displayTopology = new();
    private IntPtr _windowHandle;
    private IntPtr _parentHandle;
    private DisplayBounds? _lastBounds;
    private bool _disposed;

    public bool HasWindowHandle => _windowHandle != IntPtr.Zero;
    public bool IsAttached { get; private set; }
    public IReadOnlyList<DisplayMonitor> ActiveMonitors { get; private set; } = Array.Empty<DisplayMonitor>();

    public bool Attach(IntPtr windowHandle, out string error)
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

            var virtualBounds = _displayTopology.GetVirtualScreenBounds();
            var worker = FindWallpaperWorker();
            if (worker == IntPtr.Zero)
            {
                error = "Windows Explorer did not expose the desktop wallpaper surface. Restart Explorer or try again.";
                IsAttached = false;
                return false;
            }

            var style = GetWindowLongPtr(_windowHandle, GwlStyle).ToInt64();
            style &= ~(WsPopup | WsCaption | WsThickFrame | WsSystemMenu | WsMinimizeBox | WsMaximizeBox);
            style |= WsChild | WsVisible;
            SetWindowLongPtr(_windowHandle, GwlStyle, new IntPtr(style));

            var extendedStyle = GetWindowLongPtr(_windowHandle, GwlExStyle).ToInt64();
            extendedStyle |= WsExLayered | WsExTransparent | WsExToolWindow | WsExNoActivate;
            SetWindowLongPtr(_windowHandle, GwlExStyle, new IntPtr(extendedStyle));

            // Opaque visual content, but WS_EX_TRANSPARENT on a layered window passes
            // mouse input through to desktop icons and other windows underneath.
            if (!SetLayeredWindowAttributes(_windowHandle, 0, 255, LwaAlpha))
            {
                error = $"Windows could not enable click-through wallpaper rendering (error {Marshal.GetLastWin32Error()}).";
                IsAttached = false;
                return false;
            }

            if (GetParent(_windowHandle) != worker)
            {
                SetParent(_windowHandle, worker);
                if (GetParent(_windowHandle) != worker)
                {
                    error = $"Windows refused to attach the wallpaper surface (error {Marshal.GetLastWin32Error()}).";
                    IsAttached = false;
                    return false;
                }
            }

            var origin = new NativePoint { X = virtualBounds.X, Y = virtualBounds.Y };
            if (!ScreenToClient(worker, ref origin))
            {
                error = $"Windows could not map virtual-screen coordinates (error {Marshal.GetLastWin32Error()}).";
                IsAttached = false;
                return false;
            }

            var parentChanged = _parentHandle != worker;
            var boundsChanged = _lastBounds != virtualBounds;
            if (parentChanged || boundsChanged || !IsAttached)
            {
                var placed = SetWindowPos(
                    _windowHandle,
                    IntPtr.Zero,
                    origin.X,
                    origin.Y,
                    virtualBounds.Width,
                    virtualBounds.Height,
                    SwpNoActivate | SwpShowWindow | SwpFrameChanged);

                if (!placed)
                {
                    error = $"Windows could not size the wallpaper surface (error {Marshal.GetLastWin32Error()}).";
                    IsAttached = false;
                    return false;
                }
            }

            _parentHandle = worker;
            _lastBounds = virtualBounds;
            IsAttached = true;
            error = string.Empty;
            return true;
        }
        catch (Exception exception) when (exception is InvalidOperationException or PlatformNotSupportedException)
        {
            error = exception.Message;
            IsAttached = false;
            return false;
        }
    }

    private static IntPtr FindWallpaperWorker()
    {
        var programManager = FindWindow("Progman", null);
        if (programManager == IntPtr.Zero)
            return IntPtr.Zero;

        SendMessageTimeout(
            programManager,
            SpawnWorkerMessage,
            IntPtr.Zero,
            IntPtr.Zero,
            SmtoNormal,
            1000,
            out _);

        // Explorer normally places SHELLDLL_DefView under Progman or a WorkerW.
        var iconView = FindWindowEx(programManager, IntPtr.Zero, "SHELLDLL_DefView", null);
        if (iconView != IntPtr.Zero)
        {
            var nextWorker = FindWindowEx(IntPtr.Zero, programManager, "WorkerW", null);
            if (nextWorker != IntPtr.Zero)
                return nextWorker;
        }

        var current = IntPtr.Zero;
        while (true)
        {
            current = FindWindowEx(IntPtr.Zero, current, "WorkerW", null);
            if (current == IntPtr.Zero)
                break;

            iconView = FindWindowEx(current, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (iconView != IntPtr.Zero)
            {
                var nextWorker = FindWindowEx(IntPtr.Zero, current, "WorkerW", null);
                if (nextWorker != IntPtr.Zero)
                    return nextWorker;
            }
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        IsAttached = false;
        _windowHandle = IntPtr.Zero;
        _parentHandle = IntPtr.Zero;
        _lastBounds = null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindWindow(string? className, string? windowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string? className, string? windowName);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr window, uint message, IntPtr wParam, IntPtr lParam,
        uint flags, uint timeout, out IntPtr result);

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
