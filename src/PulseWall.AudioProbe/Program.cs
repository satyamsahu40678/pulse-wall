using PulseWall.Audio;

if (!OperatingSystem.IsWindows())
{
    Console.Error.WriteLine("PulseWall Audio Probe must be run on Windows.");
    return 1;
}

var devices = new AudioOutputDeviceCatalog().GetActiveOutputDevices();
Console.WriteLine("PulseWall — Windows system audio probe");
Console.WriteLine();
Console.WriteLine("Active output devices:");
for (var index = 0; index < devices.Count; index++)
{
    var device = devices[index];
    var defaultLabel = device.IsDefault ? " (default media output)" : string.Empty;
    Console.WriteLine($"  [{index}] {device.Name}{defaultLabel}");
    Console.WriteLine($"      Endpoint: {device.Id}");
}

var selectedDeviceId = ReadArgument(args, "--device");
var captureOptions = new AudioCaptureOptions
{
    DeviceId = selectedDeviceId,
    BufferLengthMilliseconds = 60,
    SampleRate = 48_000,
    Channels = 2
};

await using var capture = new WasapiLoopbackCaptureService(captureOptions);
capture.StateChanged += (_, status) =>
{
    Console.WriteLine($"[{DateTime.Now:T}] {status.State}: {status.DeviceName ?? "no device"}");
    if (!string.IsNullOrWhiteSpace(status.ErrorMessage))
        Console.WriteLine($"  {status.ErrorMessage}");
};

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};

try
{
    await capture.StartAsync(cancellation.Token);
    Console.WriteLine();
    Console.WriteLine($"Capture opened: {capture.DeviceName}");
    Console.WriteLine($"Format: {capture.ActiveSampleRate} Hz, {capture.ActiveChannels} channel(s), float32");
    Console.WriteLine("Play sound through this exact Windows output. Press Ctrl+C to stop.");
    Console.WriteLine("The probe reports real WASAPI packets separately from generated silence frames.");
    Console.WriteLine();

    var lastReport = DateTime.UtcNow;
    await foreach (var frame in capture.ReadFramesAsync(cancellation.Token))
    {
        if ((DateTime.UtcNow - lastReport).TotalSeconds < 1)
            continue;

        var lastPacket = capture.LastPacketAtUtc;
        var packetAge = lastPacket is null
            ? "none yet"
            : $"{(DateTimeOffset.UtcNow - lastPacket.Value).TotalMilliseconds:0} ms ago";

        Console.WriteLine(
            $"Real packets: {capture.PacketsReceived,7} | Sample frames: {capture.SampleFramesReceived,10} | " +
            $"Last packet: {packetAge,-12} | Last packet RMS: {capture.LastPacketRms:0.0000} | " +
            $"Output: {frame.IsSyntheticSilence switch { true => "silent/idle", false => "live packet" }}");

        lastReport = DateTime.UtcNow;
    }
}
catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
{
    // Normal Ctrl+C shutdown.
}
catch (Exception exception)
{
    Console.Error.WriteLine($"Audio probe failed: {exception.Message}");
    return 1;
}
finally
{
    await capture.StopAsync();
}

Console.WriteLine("Capture stopped.");
return 0;

static string? ReadArgument(string[] arguments, string name)
{
    for (var index = 0; index < arguments.Length - 1; index++)
    {
        if (string.Equals(arguments[index], name, StringComparison.OrdinalIgnoreCase))
            return arguments[index + 1];
    }

    return null;
}
