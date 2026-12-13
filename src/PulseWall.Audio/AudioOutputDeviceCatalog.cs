using NAudio.CoreAudioApi;

namespace PulseWall.Audio;

/// <summary>Lists active Windows render endpoints without opening an audio stream.</summary>
public sealed class AudioOutputDeviceCatalog
{
    public IReadOnlyList<AudioOutputDevice> GetActiveOutputDevices()
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Windows audio endpoints are only available on Windows.");

        using var enumerator = new MMDeviceEnumerator();
        string? defaultDeviceId = null;
        if (enumerator.TryGetDefaultAudioEndpoint(DataFlow.Render, Role.Console, out var defaultDevice) &&
            defaultDevice is not null)
        {
            using (defaultDevice)
                defaultDeviceId = defaultDevice.ID;
        }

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
}
