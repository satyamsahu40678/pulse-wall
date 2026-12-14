using Microsoft.UI.Xaml;

namespace PulseWall.Windows;

public partial class App : Application
{
    private Window? _window;

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var restoreWallpaper = Environment.GetCommandLineArgs()
            .Any(argument => string.Equals(argument, "--restore-wallpaper", StringComparison.OrdinalIgnoreCase));

        _window = new MainWindow(restoreWallpaperOnStartup: restoreWallpaper);
        _window.Activate();
    }
}
