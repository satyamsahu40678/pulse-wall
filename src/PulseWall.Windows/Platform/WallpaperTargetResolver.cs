namespace PulseWall.Windows.Platform;

/// <summary>
/// Describes one physical wallpaper surface and the coordinate space it renders.
/// Extend uses one surface per monitor but draws from a shared virtual-desktop
/// coordinate space, so no single Explorer WorkerW has to span every display.
/// </summary>
public sealed record WallpaperTarget(
    string Key,
    DisplayBounds Bounds,
    DisplayBounds RenderBounds,
    bool IsExtended);

/// <summary>Pure, deterministic layout selection for all four wallpaper modes.</summary>
public static class WallpaperTargetResolver
{
    public static IReadOnlyList<WallpaperTarget> Resolve(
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

        return mode switch
        {
            WallpaperDisplayMode.PcScreenOnly =>
                new[] { CreateSingle(primary) },

            WallpaperDisplayMode.SecondScreenOnly =>
                new[] { CreateSingle(secondary ?? primary) },

            WallpaperDisplayMode.Duplicate =>
                ordered.Select((monitor, index) =>
                    CreateMonitorTarget(monitor, index, monitor.Bounds, isExtended: false)).ToArray(),

            WallpaperDisplayMode.Extend =>
                ordered.Select((monitor, index) =>
                    CreateMonitorTarget(monitor, index, virtualBounds, isExtended: true)).ToArray(),

            _ => new[] { CreateSingle(primary) }
        };
    }

    private static WallpaperTarget CreateSingle(DisplayMonitor monitor) =>
        new("single", monitor.Bounds, monitor.Bounds, IsExtended: false);

    private static WallpaperTarget CreateMonitorTarget(
        DisplayMonitor monitor,
        int index,
        DisplayBounds renderBounds,
        bool isExtended)
    {
        var key = string.IsNullOrWhiteSpace(monitor.DeviceName)
            ? $"monitor-{index + 1}"
            : monitor.DeviceName;

        return new WallpaperTarget(key, monitor.Bounds, renderBounds, isExtended);
    }
}
