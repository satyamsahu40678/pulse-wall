namespace PulseWall.Windows.Platform;

/// <summary>
/// Resolves one desktop HWND target. The wallpaper host is intentionally singular:
/// Explorer's WorkerW/Progman layering is not reliable when several WinUI top-level
/// windows are independently parented into shell surfaces.
/// </summary>
public sealed record WallpaperTarget(
    string Key,
    DisplayBounds Bounds,
    WallpaperDisplayMode Mode,
    IReadOnlyList<DisplayMonitor> Monitors);

/// <summary>Pure, deterministic layout selection for all four wallpaper modes.</summary>
public static class WallpaperTargetResolver
{
    public static WallpaperTarget Resolve(
        IReadOnlyList<DisplayMonitor> monitors,
        WallpaperDisplayMode mode,
        DisplayBounds virtualBounds)
    {
        ArgumentNullException.ThrowIfNull(monitors);
        if (monitors.Count == 0)
            throw new ArgumentException("At least one active monitor is required.", nameof(monitors));

        var ordered = monitors
            .OrderByDescending(monitor => monitor.IsPrimary)
            .ThenBy(monitor => monitor.DeviceName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var primary = ordered.FirstOrDefault(monitor => monitor.IsPrimary) ?? ordered[0];
        var secondary = ordered.FirstOrDefault(monitor => !monitor.IsPrimary);

        // PC-only/second-only use one monitor-sized surface. Duplicate and Extend
        // use one virtual-desktop-sized surface so the shell hosts it only once.
        var bounds = mode switch
        {
            WallpaperDisplayMode.PcScreenOnly => primary.Bounds,
            WallpaperDisplayMode.SecondScreenOnly => (secondary ?? primary).Bounds,
            WallpaperDisplayMode.Duplicate => virtualBounds,
            WallpaperDisplayMode.Extend => virtualBounds,
            _ => primary.Bounds
        };

        return new WallpaperTarget("single", bounds, mode, ordered);
    }
}
