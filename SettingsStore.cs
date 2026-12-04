using System.Text.Json;
using System.Text.Json.Serialization;

namespace EyeTrackerMouse;

internal static class SettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string StartupPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "EyeTrackerMouse", "settings.json");

    public static AppSettings Load(string path)
    {
        AppSettings settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options)
            ?? throw new InvalidDataException("The configuration file is empty.");
        settings.Validate();
        return settings with { ManualXExpo = Math.Abs(settings.ManualXExpo), ManualYExpo = Math.Abs(settings.ManualYExpo) };
    }

    public static void Save(string path, AppSettings settings)
    {
        settings.Validate();
        string fullPath = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(fullPath)
            ?? throw new InvalidDataException("Configuration path has no parent directory.");
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, $".{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(settings, Options));
            File.Move(temporary, fullPath, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
