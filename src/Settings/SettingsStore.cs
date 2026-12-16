using System.Text.Json;
using System.Text.Json.Nodes;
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
        JsonNode root = JsonNode.Parse(File.ReadAllText(path))
            ?? throw new InvalidDataException("The configuration file is empty.");
        if (root is not JsonObject profile)
            throw new InvalidDataException("The configuration root must be a JSON object.");
        MigrateLegacyManualCurves(profile);
        AppSettings settings = JsonSerializer.Deserialize<AppSettings>(profile.ToJsonString(), Options)
            ?? throw new InvalidDataException("The configuration file is empty.");
        settings.Validate();
        return settings;
    }

    private static void MigrateLegacyManualCurves(JsonObject profile)
    {
        string[] legacyProperties =
        [
            "ManualXStart", "ManualXEnd", "ManualYStart", "ManualYEnd"
        ];
        if (!legacyProperties.Any(profile.ContainsKey)) return;
        string[] currentProperties =
        [
            "ManualXLeftGainPercent", "ManualXRightGainPercent",
            "ManualYLeftGainPercent", "ManualYRightGainPercent"
        ];
        if (currentProperties.Any(profile.ContainsKey))
            throw new InvalidDataException("Configuration mixes legacy and current manual curve settings.");

        (int xLeft, int xRight) = MigrateLegacyAxis(profile, "ManualXStart", "ManualXEnd");
        (int yLeft, int yRight) = MigrateLegacyAxis(profile, "ManualYStart", "ManualYEnd");
        foreach (string property in legacyProperties) profile.Remove(property);
        profile["ManualXLeftGainPercent"] = xLeft;
        profile["ManualXRightGainPercent"] = xRight;
        profile["ManualYLeftGainPercent"] = yLeft;
        profile["ManualYRightGainPercent"] = yRight;
        profile["ManualXExpo"] = MigrateLegacyExpo(profile, "ManualXExpo");
        profile["ManualYExpo"] = MigrateLegacyExpo(profile, "ManualYExpo");
    }

    private static (int Left, int Right) MigrateLegacyAxis(JsonObject profile, string startName, string endName)
    {
        if (profile[startName] is not JsonValue startValue || !startValue.TryGetValue<int>(out int start) ||
            profile[endName] is not JsonValue endValue || !endValue.TryGetValue<int>(out int end) ||
            start < 0 || end > 100 || start >= end)
            throw new InvalidDataException("Legacy manual curve endpoints are invalid.");
        return (Math.Clamp(100 - 2 * start, 100, 200), Math.Clamp(2 * end - 100, 100, 200));
    }

    private static int MigrateLegacyExpo(JsonObject profile, string property)
    {
        if (profile[property] is not JsonValue value || !value.TryGetValue<int>(out int expo))
            throw new InvalidDataException("Legacy manual curve expo is invalid.");
        if (expo == int.MinValue) throw new InvalidDataException("Legacy manual curve expo is outside the supported range.");
        return Math.Abs(expo);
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

    public static void SaveProfile(string path, AppSettings settings)
    {
        string fullPath = Path.GetFullPath(path);
        if (string.Equals(fullPath, Path.GetFullPath(StartupPath), StringComparison.OrdinalIgnoreCase) ||
            string.Equals(fullPath, Path.GetFullPath(CalibrationStore.StartupPath), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Use Apply to save startup data; choose another file for a profile.");
        Save(path, settings);
    }
}
