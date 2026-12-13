namespace PulseWall.Audio;

/// <summary>A Windows render endpoint that can be used for loopback capture.</summary>
public sealed record AudioOutputDevice(string Id, string Name, bool IsDefault);
