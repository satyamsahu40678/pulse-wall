using PulseWall.Windows.Platform;

namespace PulseWall.Visualization.Tests;

public sealed class WallpaperTargetResolverTests
{
    private static readonly DisplayMonitor Primary =
        new(@"\\.\DISPLAY1", new DisplayBounds(0, 0, 1920, 1080), IsPrimary: true);

    private static readonly DisplayMonitor Secondary =
        new(@"\\.\DISPLAY2", new DisplayBounds(1920, -180, 2560, 1440), IsPrimary: false);

    private static readonly DisplayBounds VirtualBounds =
        new(0, -180, 4480, 1440);

    [Fact]
    public void PcScreenOnlyUsesOnePrimaryMonitorSizedSurface()
    {
        var target = WallpaperTargetResolver.Resolve(
            new[] { Primary, Secondary },
            WallpaperDisplayMode.PcScreenOnly,
            VirtualBounds);

        Assert.Equal("single", target.Key);
        Assert.Equal(Primary.Bounds, target.Bounds);
        Assert.Equal(WallpaperDisplayMode.PcScreenOnly, target.Mode);
        Assert.Equal(2, target.Monitors.Count);
    }

    [Fact]
    public void SecondScreenOnlyUsesOneSecondaryMonitorSizedSurface()
    {
        var target = WallpaperTargetResolver.Resolve(
            new[] { Primary, Secondary },
            WallpaperDisplayMode.SecondScreenOnly,
            VirtualBounds);

        Assert.Equal("single", target.Key);
        Assert.Equal(Secondary.Bounds, target.Bounds);
        Assert.Equal(WallpaperDisplayMode.SecondScreenOnly, target.Mode);
    }

    [Fact]
    public void SecondScreenOnlyFallsBackToPrimaryWhenNoSecondaryExists()
    {
        var target = WallpaperTargetResolver.Resolve(
            new[] { Primary },
            WallpaperDisplayMode.SecondScreenOnly,
            Primary.Bounds);

        Assert.Equal(Primary.Bounds, target.Bounds);
    }

    [Theory]
    [InlineData(WallpaperDisplayMode.Duplicate)]
    [InlineData(WallpaperDisplayMode.Extend)]
    public void DuplicateAndExtendUseOneVirtualDesktopSizedSurface(WallpaperDisplayMode mode)
    {
        var target = WallpaperTargetResolver.Resolve(
            new[] { Secondary, Primary },
            mode,
            VirtualBounds);

        Assert.Equal("single", target.Key);
        Assert.Equal(VirtualBounds, target.Bounds);
        Assert.Equal(mode, target.Mode);
        Assert.Equal(2, target.Monitors.Count);
        Assert.Contains(target.Monitors, monitor => monitor.IsPrimary);
        Assert.Contains(target.Monitors, monitor => !monitor.IsPrimary);
    }

    [Fact]
    public void ResolverRejectsAnEmptyMonitorList()
    {
        Assert.Throws<ArgumentException>(() =>
            WallpaperTargetResolver.Resolve(
                Array.Empty<DisplayMonitor>(),
                WallpaperDisplayMode.Duplicate,
                VirtualBounds));
    }
}
