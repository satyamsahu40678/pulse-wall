using System.Runtime.InteropServices;

namespace PulseWall.Windows.Platform;

/// <summary>
/// Keeps PulseWall reachable after its control window is hidden and exposes
/// explicit Open and Exit commands from the Windows notification area.
/// </summary>
internal sealed class PulseWallTrayIcon : IDisposable
{
    private const uint CallbackMessage = 0x8000 + 0x51;
    private const uint WmLeftButtonUp = 0x0202;
    private const uint WmLeftButtonDoubleClick = 0x0203;
    private const uint WmRightButtonUp = 0x0205;
    private const uint WmContextMenu = 0x007B;
    private const uint NimAdd = 0x00000000;
    private const uint NimDelete = 0x00000002;
    private const uint NifMessage = 0x00000001;
    private const uint NifIcon = 0x00000002;
    private const uint NifTip = 0x00000004;
    private const uint ImageIcon = 1;
    private const uint LrLoadFromFile = 0x0010;
    private const uint TpmRightButton = 0x0002;
    private const uint TpmReturnCommand = 0x0100;
    private const uint MfString = 0x00000000;
    private const uint MfSeparator = 0x00000800;
    private const uint MenuOpen = 1001;
    private const uint MenuExit = 1002;

    private readonly IntPtr _window;
    private readonly Action _open;
    private readonly Action _exit;
    private readonly SubclassProc _subclassProc;
    private readonly UIntPtr _subclassId = new(0x50554C53);
    private IntPtr _icon;
    private bool _added;
    private bool _disposed;

    public PulseWallTrayIcon(IntPtr window, Action open, Action exit)
    {
        if (window == IntPtr.Zero)
            throw new ArgumentException("A valid PulseWall window handle is required.", nameof(window));

        _window = window;
        _open = open ?? throw new ArgumentNullException(nameof(open));
        _exit = exit ?? throw new ArgumentNullException(nameof(exit));
        _subclassProc = WindowSubclass;

        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "PulseWall.ico");
        if (File.Exists(iconPath))
            _icon = LoadImage(IntPtr.Zero, iconPath, ImageIcon, 0, 0, LrLoadFromFile);

        if (_icon == IntPtr.Zero)
            _icon = LoadIcon(IntPtr.Zero, new IntPtr(32512));

        if (!SetWindowSubclass(_window, _subclassProc, _subclassId, UIntPtr.Zero))
            throw new InvalidOperationException($"Could not install the PulseWall tray callback (Win32 error {Marshal.GetLastWin32Error()}).");

        var data = new NotifyIconData
        {
            Size = (uint)Marshal.SizeOf<NotifyIconData>(),
            Window = _window,
            Id = 1,
            Flags = NifMessage | NifIcon | NifTip,
            CallbackMessage = CallbackMessage,
            Icon = _icon,
            Tip = "PulseWall — live wallpaper"
        };

        _added = ShellNotifyIcon(NimAdd, ref data);
        if (!_added)
        {
            RemoveWindowSubclass(_window, _subclassProc, _subclassId);
            if (_icon != IntPtr.Zero)
                DestroyIcon(_icon);
            throw new InvalidOperationException($"Windows could not add the PulseWall notification icon (Win32 error {Marshal.GetLastWin32Error()}).");
        }
    }

    private IntPtr WindowSubclass(
        IntPtr window,
        uint message,
        UIntPtr wParam,
        IntPtr lParam,
        UIntPtr subclassId,
        UIntPtr referenceData)
    {
        if (message == CallbackMessage)
        {
            var notification = unchecked((uint)lParam.ToInt64());
            if (notification is WmLeftButtonUp or WmLeftButtonDoubleClick)
                _open();
            else if (notification is WmRightButtonUp or WmContextMenu)
                ShowContextMenu();

            return IntPtr.Zero;
        }

        return DefSubclassProc(window, message, wParam, lParam);
    }

    private void ShowContextMenu()
    {
        var menu = CreatePopupMenu();
        if (menu == IntPtr.Zero)
            return;

        try
        {
            AppendMenu(menu, MfString, MenuOpen, "Open PulseWall");
            AppendMenu(menu, MfSeparator, 0, string.Empty);
            AppendMenu(menu, MfString, MenuExit, "Exit PulseWall");

            _ = GetCursorPos(out var point);
            _ = SetForegroundWindow(_window);
            var selected = TrackPopupMenu(
                menu,
                TpmRightButton | TpmReturnCommand,
                point.X,
                point.Y,
                0,
                _window,
                IntPtr.Zero);

            if (selected == MenuOpen)
                _open();
            else if (selected == MenuExit)
                _exit();

            _ = PostMessage(_window, 0, IntPtr.Zero, IntPtr.Zero);
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (_added)
        {
            var data = new NotifyIconData
            {
                Size = (uint)Marshal.SizeOf<NotifyIconData>(),
                Window = _window,
                Id = 1,
                Tip = string.Empty,
                Info = string.Empty,
                InfoTitle = string.Empty
            };
            _ = ShellNotifyIcon(NimDelete, ref data);
            _added = false;
        }

        _ = RemoveWindowSubclass(_window, _subclassProc, _subclassId);
        if (_icon != IntPtr.Zero)
        {
            _ = DestroyIcon(_icon);
            _icon = IntPtr.Zero;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public uint Size;
        public IntPtr Window;
        public uint Id;
        public uint Flags;
        public uint CallbackMessage;
        public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Tip;
        public uint State;
        public uint StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string Info;
        public uint TimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string InfoTitle;
        public uint InfoFlags;
        public Guid ItemGuid;
        public IntPtr BalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    private delegate IntPtr SubclassProc(
        IntPtr window, uint message, UIntPtr wParam, IntPtr lParam,
        UIntPtr subclassId, UIntPtr referenceData);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool ShellNotifyIcon(uint message, ref NotifyIconData data);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool SetWindowSubclass(IntPtr window, SubclassProc callback, UIntPtr subclassId, UIntPtr referenceData);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool RemoveWindowSubclass(IntPtr window, SubclassProc callback, UIntPtr subclassId);

    [DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(IntPtr window, uint message, UIntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadImage(IntPtr instance, string name, uint type, int width, int height, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadIcon(IntPtr instance, IntPtr name);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool AppendMenu(IntPtr menu, uint flags, uint id, string text);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint TrackPopupMenu(IntPtr menu, uint flags, int x, int y, int reserved, IntPtr window, IntPtr rectangle);

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr menu);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
}
