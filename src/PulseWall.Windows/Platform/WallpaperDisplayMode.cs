namespace PulseWall.Windows.Platform;

/// <summary>Controls where PulseWall draws without changing Windows display topology.</summary>
public enum WallpaperDisplayMode
{
    PcScreenOnly,
    SecondScreenOnly,
    Duplicate,
    Extend
}
