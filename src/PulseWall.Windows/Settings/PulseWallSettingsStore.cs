using System.Text.Json;
using System.Text.Json.Serialization;

namespace PulseWall.Windows.Settings;

/// <summary>Stores small user preferences under LocalAppData. Audio samples are never written here.</summary>
public sealed class PulseWallSettingsStore
{
    private readonly string _settingsPath;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public PulseWallSettingsStore()
    {
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PulseWall");
        Directory.CreateDirectory(directory);
        _settingsPath = Path.Combine(directory, "settings.json");
    }

    public PulseWallSettings Load()
    {
        try
        {
            if (!File.Exists(_settingsPath))
                return new PulseWallSettings();

            var json = File.ReadAllText(_settingsPath);
            return JsonSerializer.Deserialize<PulseWallSettings>(json, _jsonOptions)
                ?? new PulseWallSettings();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new PulseWallSettings();
        }
    }

    public void Save(PulseWallSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var temporaryPath = _settingsPath + ".tmp";
        var json = JsonSerializer.Serialize(settings, _jsonOptions);
        File.WriteAllText(temporaryPath, json);

        // Replace the previous settings atomically so an interrupted save cannot corrupt preferences.
        File.Move(temporaryPath, _settingsPath, overwrite: true);
    }
}
