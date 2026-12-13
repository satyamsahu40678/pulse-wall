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
foreach (var device in devices)
{
    var defaultLabel = device.IsDefault ? " (default)" : string.Empty;
    Console.WriteLine($"  {device.Name}{defaultLabel}");
    Console.WriteLine($"    ID: {device.Id}");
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
    Console.WriteLine("Listening to the Windows output mix. Press Ctrl+C to stop.");
    Console.WriteLine("Play audio in Spotify, a browser, VLC, a game, or another application.");

    var lastReport = DateTime.UtcNow;
    var packetCount = 0;
    await foreach (var frame in capture.ReadFramesAsync(cancellation.Token))
    {
        packetCount++;
        var samples = frame.Samples.Span;
        double squareSum = 0;
        var peak = 0f;
        for (var index = 0; index < samples.Length; index++)
        {
            var sample = samples[index];
            squareSum += sample * sample;
            peak = Math.Max(peak, Math.Abs(sample));
        }

        if ((DateTime.UtcNow - lastReport).TotalSeconds >= 1)
        {
            var rms = samples.Length == 0 ? 0 : Math.Sqrt(squareSum / samples.Length);
            Console.WriteLine(
                $"Packets: {packetCount,5} | RMS: {rms:0.0000} | Peak: {peak:0.0000} | " +
                $"Samples: {samples.Length,5} | Idle frame: {frame.IsSyntheticSilence}");
            lastReport = DateTime.UtcNow;
            packetCount = 0;
        }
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
