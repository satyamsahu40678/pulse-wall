using PulseWall.Visualization;
using PulseWall.Windows.Platform;

namespace PulseWall.Windows.Settings;

public sealed record PulseWallSettings
{
    public VisualizationStyle SelectedStyle { get; init; } = VisualizationStyle.AuroraSpectrum;
    public string? AudioDeviceId { get; init; }
    public string? AudioDeviceName { get; init; }
    public WallpaperDisplayMode SelectedDisplayMode { get; init; } = WallpaperDisplayMode.Extend;
    public WallpaperDisplayMode? AppliedDisplayMode { get; init; }
    public VisualizationStyle? AppliedStyle { get; init; }
    public bool StartWithWindows { get; init; }
    public bool RestoreWallpaperOnStartup { get; init; }
    public bool WallpaperWasActive { get; init; }
}
