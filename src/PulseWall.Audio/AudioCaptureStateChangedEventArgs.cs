namespace PulseWall.Audio;

public sealed class AudioCaptureStateChangedEventArgs : EventArgs
{
    public AudioCaptureStateChangedEventArgs(AudioCaptureState state, string? deviceName, string? deviceId, string? errorMessage)
    {
        State = state;
        DeviceName = deviceName;
        DeviceId = deviceId;
        ErrorMessage = errorMessage;
    }

    public AudioCaptureState State { get; }
    public string? DeviceName { get; }
    public string? DeviceId { get; }
    public string? ErrorMessage { get; }
}
