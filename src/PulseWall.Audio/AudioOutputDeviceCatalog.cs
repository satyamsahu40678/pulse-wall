using NAudio.CoreAudioApi;

namespace PulseWall.Audio;

/// <summary>Lists active Windows render endpoints and marks the default media output.</summary>
public sealed class AudioOutputDeviceCatalog
{
    public IReadOnlyList<AudioOutputDevice> GetActiveOutputDevices()
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Windows audio endpoints are only available on Windows.");

        using var enumerator = new MMDeviceEnumerator();
        var defaultDeviceId = GetDefaultDeviceId(enumerator, Role.Multimedia)
            ?? GetDefaultDeviceId(enumerator, Role.Console)
            ?? GetDefaultDeviceId(enumerator, Role.Communications);

        using var endpoints = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
        var devices = new List<AudioOutputDevice>(endpoints.Count);

        for (var index = 0; index < endpoints.Count; index++)
        {
            using var endpoint = endpoints[index];
            devices.Add(new AudioOutputDevice(
                endpoint.ID,
                endpoint.FriendlyName,
                string.Equals(endpoint.ID, defaultDeviceId, StringComparison.OrdinalIgnoreCase)));
        }

        return devices.AsReadOnly();
    }

    private static string? GetDefaultDeviceId(MMDeviceEnumerator enumerator, Role role)
    {
        if (!enumerator.TryGetDefaultAudioEndpoint(DataFlow.Render, role, out var device) ||
            device is null)
            return null;

        using (device)
            return device.ID;
    }
}
