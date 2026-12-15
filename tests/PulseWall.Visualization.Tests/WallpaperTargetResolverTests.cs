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
    public void PcScreenOnlyCreatesOnlyThePrimarySurface()
    {
        var targets = WallpaperTargetResolver.Resolve(
            new[] { Primary, Secondary },
            WallpaperDisplayMode.PcScreenOnly,
            VirtualBounds);

        var target = Assert.Single(targets);
        Assert.Equal("single", target.Key);
        Assert.Equal(Primary.Bounds, target.Bounds);
        Assert.Equal(Primary.Bounds, target.RenderBounds);
        Assert.False(target.IsExtended);
    }

    [Fact]
    public void SecondScreenOnlyTargetsTheSecondaryMonitor()
    {
        var targets = WallpaperTargetResolver.Resolve(
            new[] { Primary, Secondary },
            WallpaperDisplayMode.SecondScreenOnly,
            VirtualBounds);

        var target = Assert.Single(targets);
        Assert.Equal(Secondary.Bounds, target.Bounds);
        Assert.Equal(Secondary.Bounds, target.RenderBounds);
        Assert.False(target.IsExtended);
    }

    [Fact]
    public void SecondScreenOnlyFallsBackToPrimaryWhenNoSecondaryExists()
    {
        var targets = WallpaperTargetResolver.Resolve(
            new[] { Primary },
            WallpaperDisplayMode.SecondScreenOnly,
            Primary.Bounds);

        var target = Assert.Single(targets);
        Assert.Equal(Primary.Bounds, target.Bounds);
        Assert.Equal(Primary.Bounds, target.RenderBounds);
    }

    [Fact]
    public void DuplicateCreatesOneIndependentFullCompositionPerMonitor()
    {
        var targets = WallpaperTargetResolver.Resolve(
            new[] { Secondary, Primary },
            WallpaperDisplayMode.Duplicate,
            VirtualBounds);

        Assert.Equal(2, targets.Count);
        Assert.Equal(new[] { Primary.Bounds, Secondary.Bounds }, targets
            .OrderBy(target => target.Key, StringComparer.OrdinalIgnoreCase)
            .Select(target => target.Bounds));

        Assert.All(targets, target =>
        {
            Assert.Equal(target.Bounds, target.RenderBounds);
            Assert.False(target.IsExtended);
        });
        Assert.Equal(2, targets.Select(target => target.Key)
            .Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void ExtendCreatesPerMonitorSurfacesInOneSharedVirtualCoordinateSpace()
    {
        var targets = WallpaperTargetResolver.Resolve(
            new[] { Primary, Secondary },
            WallpaperDisplayMode.Extend,
            VirtualBounds);

        Assert.Equal(2, targets.Count);
        Assert.Contains(targets, target => target.Bounds == Primary.Bounds);
        Assert.Contains(targets, target => target.Bounds == Secondary.Bounds);
        Assert.All(targets, target =>
        {
            Assert.Equal(VirtualBounds, target.RenderBounds);
            Assert.True(target.IsExtended);
        });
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
