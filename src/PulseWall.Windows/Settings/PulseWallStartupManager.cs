using Microsoft.Win32;
using System.Diagnostics;

namespace PulseWall.Windows.Settings;

/// <summary>Manages the current-user Windows sign-in entry for PulseWall.</summary>
public static class PulseWallStartupManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "PulseWall";

    public static void SetEnabled(bool enabled, bool restoreWallpaper)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Windows startup registration is only available on Windows.");

        using var runKey = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true)
            ?? throw new InvalidOperationException("Unable to open the current-user Windows startup registry key.");

        if (!enabled)
        {
            runKey.DeleteValue(ValueName, throwOnMissingValue: false);
            return;
        }

        var executablePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executablePath))
            executablePath = Process.GetCurrentProcess().MainModule?.FileName;

        if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
            throw new InvalidOperationException("The PulseWall executable path could not be resolved.");

        var arguments = restoreWallpaper ? " --restore-wallpaper" : string.Empty;
        var command = $"\"{executablePath}\"{arguments}";
        if (command.Length > 259)
            throw new InvalidOperationException("The PulseWall path is too long for the Windows Run startup entry.");

        runKey.SetValue(ValueName, command, RegistryValueKind.String);
    }
}
