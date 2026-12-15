using System.Diagnostics;

namespace PulseWall.Windows.Platform;

/// <summary>
/// Applies the same four projection layouts exposed by Windows' Win+P panel.
/// Uses the built-in DisplaySwitch utility instead of reimplementing GPU topology.
/// </summary>
public sealed class DisplayProjectionService
{
    public async Task ApplyAsync(
        DisplayProjectionMode mode,
        CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Display projection is only available on Windows.");

        var executable = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "DisplaySwitch.exe");
        if (!File.Exists(executable))
            throw new FileNotFoundException("Windows DisplaySwitch.exe was not found.", executable);

        var arguments = GetArguments(mode);
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = executable,
            Arguments = arguments,
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Hidden
        }) ?? throw new InvalidOperationException("Windows did not start DisplaySwitch.exe.");

        await process.WaitForExitAsync(cancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(10), cancellationToken)
            .ConfigureAwait(false);

        if (process.ExitCode != 0)
            throw new InvalidOperationException(
                $"Windows display switching failed with exit code {process.ExitCode}.");

        // Explorer and the display driver need a short moment to publish the new topology.
        await Task.Delay(TimeSpan.FromMilliseconds(1400), cancellationToken).ConfigureAwait(false);
    }

    private static string GetArguments(DisplayProjectionMode mode)
    {
        // Current Windows 11 builds accept the numeric DisplaySwitch arguments;
        // Windows 10 uses the documented legacy switch names.
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            return mode switch
            {
                DisplayProjectionMode.PcScreenOnly => "1",
                DisplayProjectionMode.Duplicate => "2",
                DisplayProjectionMode.Extend => "3",
                DisplayProjectionMode.SecondScreenOnly => "4",
                _ => throw new ArgumentOutOfRangeException(nameof(mode))
            };
        }

        return mode switch
        {
            DisplayProjectionMode.PcScreenOnly => "/internal",
            DisplayProjectionMode.SecondScreenOnly => "/external",
            DisplayProjectionMode.Duplicate => "/clone",
            DisplayProjectionMode.Extend => "/extend",
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };
    }
}
