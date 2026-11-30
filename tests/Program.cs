using System.Text.Json;
using EyeTrackerMouse;

string directory = Path.Combine(Path.GetTempPath(), $"eyetracker-settings-test-{Guid.NewGuid():N}");
string profile = Path.Combine(directory, "profile.json");
Directory.CreateDirectory(directory);
try
{
    AppSettings original = AppSettings.CreateDefault() with
    {
        PauseKey = Keys.F7, Control = true, Shift = true,
        DefaultMode = MovementMode.HoldF9, Smoothing = 0.12m, TrackingTimeoutMs = 1200, Theme = AppTheme.Light
    };
    SettingsStore.Save(profile, original);
    Check(SettingsStore.Load(profile) == original, "profile round-trip");
    SettingsStore.Save(profile, AppSettings.CreateDefault());
    Check(SettingsStore.Load(profile) == AppSettings.CreateDefault(), "overwrite");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { PauseKey = Keys.F9 }), "reserved F9");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { Smoothing = 0 }), "smoothing bounds");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { TrackingTimeoutMs = 99 }), "timeout bounds");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { Version = 2 }), "version");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { Theme = (AppTheme)99 }), "theme");
    Check(SettingsStore.Load(profile) == AppSettings.CreateDefault(), "invalid save leaves existing file intact");
    string oldProfile = File.ReadAllText(profile);
    using (JsonDocument document = JsonDocument.Parse(oldProfile))
    {
        var oldSettings = new Dictionary<string, JsonElement>();
        foreach (JsonProperty property in document.RootElement.EnumerateObject())
            if (property.Name != "Theme") oldSettings[property.Name] = property.Value.Clone();
        File.WriteAllText(profile, JsonSerializer.Serialize(oldSettings));
    }
    Check(SettingsStore.Load(profile).Theme == AppTheme.Dark, "older profile defaults to dark");
    File.WriteAllText(profile, "{}");
    Expect<JsonException>(() => SettingsStore.Load(profile), "missing required fields");
    File.WriteAllText(profile, "{not json");
    Expect<JsonException>(() => SettingsStore.Load(profile), "malformed JSON");
    AppSettings? registered = null;
    foreach (Keys key in new[] { Keys.F6, Keys.F7, Keys.F8, Keys.F10, Keys.F11, Keys.F12 })
    {
        var candidate = original with { PauseKey = key };
        if (WindowsInput.RegisterPauseHotkey(IntPtr.Zero, 101, candidate))
        {
            registered = candidate;
            break;
        }
    }
    Check(registered != null, "register a shortcut");
    try
    {
        bool conflictRegistered = WindowsInput.RegisterPauseHotkey(IntPtr.Zero, 102, registered!);
        if (conflictRegistered) WindowsInput.UnregisterPauseHotkey(IntPtr.Zero, 102);
        Check(!conflictRegistered, "conflicting shortcut rejected");
    }
    finally
    {
        Check(WindowsInput.UnregisterPauseHotkey(IntPtr.Zero, 101), "release shortcut");
    }
    Exception? uiError = null;
    var uiThread = new Thread(() =>
    {
        try
        {
            using var form = new SettingsForm(AppSettings.CreateDefault(), _ => null);
            Check(form.BackColor == Color.FromArgb(32, 32, 32), "settings starts dark");
            Check(FindControl(form, "Theme") != null && FindControl(form, "Apply") != null &&
                  FindControl(form, "Save As...") != null && FindControl(form, "Load...") != null,
                "settings controls available");
            ThemeManager.Apply(form, AppTheme.Light);
            Check(form.BackColor == SystemColors.Control, "light theme applied");
            ThemeManager.Apply(form, AppTheme.Dark);
            Check(form.BackColor == Color.FromArgb(32, 32, 32), "dark theme applied");
        }
        catch (Exception ex) { uiError = ex; }
    });
    uiThread.SetApartmentState(ApartmentState.STA);
    uiThread.Start();
    uiThread.Join();
    if (uiError != null) throw new Exception("UI test failed", uiError);
    Console.WriteLine("All settings tests passed.");
}
finally
{
    if (File.Exists(profile)) File.Delete(profile);
    Directory.Delete(directory);
}

static void Check(bool condition, string name)
{
    if (!condition) throw new Exception($"Failed: {name}");
    Console.WriteLine($"PASS: {name}");
}

static void Expect<T>(Action action, string name) where T : Exception
{
    try { action(); }
    catch (T) { Console.WriteLine($"PASS: {name}"); return; }
    throw new Exception($"Expected {typeof(T).Name}: {name}");
}

static Control? FindControl(Control parent, string text)
{
    foreach (Control child in parent.Controls)
    {
        if (child.Text == text) return child;
        Control? nested = FindControl(child, text);
        if (nested != null) return nested;
    }
    return null;
}
