using System.Runtime.InteropServices;

namespace PulseWall.Windows.Platform;

public sealed record DisplayMonitor(string DeviceName, DisplayBounds Bounds, bool IsPrimary);

public readonly record struct DisplayBounds(int X, int Y, int Width, int Height)
{
    public int Right => checked(X + Width);
    public int Bottom => checked(Y + Height);

    public static DisplayBounds FromEdges(int left, int top, int right, int bottom)
    {
        if (right <= left) throw new ArgumentOutOfRangeException(nameof(right), "Right must be greater than left.");
        if (bottom <= top) throw new ArgumentOutOfRangeException(nameof(bottom), "Bottom must be greater than top.");
        return new DisplayBounds(left, top, right - left, bottom - top);
    }
}

/// <summary>Enumerates active desktop monitors and the full virtual-screen rectangle.</summary>
public sealed class DisplayTopologyService
{
    private const int SmXVirtualScreen = 76;
    private const int SmYVirtualScreen = 77;
    private const int SmCxVirtualScreen = 78;
    private const int SmCyVirtualScreen = 79;

    public IReadOnlyList<DisplayMonitor> GetActiveMonitors()
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Display enumeration is only available on Windows.");

        var monitors = new List<DisplayMonitor>();
        MonitorEnumProc callback = (monitor, _, _, _) =>
        {
            var info = new MonitorInfoEx
            {
                Size = Marshal.SizeOf<MonitorInfoEx>(),
                DeviceName = string.Empty
            };

            if (GetMonitorInfo(monitor, ref info))
            {
                monitors.Add(new DisplayMonitor(
                    info.DeviceName.TrimEnd('\0'),
                    DisplayBounds.FromEdges(
                        info.Monitor.Left,
                        info.Monitor.Top,
                        info.Monitor.Right,
                        info.Monitor.Bottom),
                    (info.Flags & 1) != 0));
            }

            return true;
        };

        if (!EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero))
            throw new InvalidOperationException($"Windows could not enumerate displays (error {Marshal.GetLastWin32Error()}).");

        return monitors
            .OrderByDescending(monitor => monitor.IsPrimary)
            .ThenBy(monitor => monitor.DeviceName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public DisplayBounds GetVirtualScreenBounds()
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Display metrics are only available on Windows.");

        var x = GetSystemMetrics(SmXVirtualScreen);
        var y = GetSystemMetrics(SmYVirtualScreen);
        var width = GetSystemMetrics(SmCxVirtualScreen);
        var height = GetSystemMetrics(SmCyVirtualScreen);

        if (width <= 0 || height <= 0)
            throw new InvalidOperationException("Windows returned an invalid virtual-screen size.");

        // Prefer the union of monitor rectangles. It remains correct when
        // monitors are arranged left/above the primary display or use mixed DPI.
        var monitors = GetActiveMonitors();
        if (monitors.Count > 0)
        {
            var left = monitors.Min(monitor => monitor.Bounds.X);
            var top = monitors.Min(monitor => monitor.Bounds.Y);
            var right = monitors.Max(monitor => monitor.Bounds.Right);
            var bottom = monitors.Max(monitor => monitor.Bounds.Bottom);
            return DisplayBounds.FromEdges(left, top, right, bottom);
        }

        return new DisplayBounds(x, y, width, height);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfoEx
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
    }

    private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr deviceContext, IntPtr monitorRect, IntPtr data);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EnumDisplayMonitors(
        IntPtr deviceContext, IntPtr clippingRect, MonitorEnumProc callback, IntPtr data);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfoEx info);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);
}
