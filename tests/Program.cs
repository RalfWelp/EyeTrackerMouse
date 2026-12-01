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
        DefaultMode = MovementMode.HoldF9, Smoothing = 0.12m, TrackingTimeoutMs = 1200, Theme = AppTheme.Light,
        AutoResume = false, ResumeWindowMs = 8000, KeyboardClickEnabled = true, ClickKey = Keys.F5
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
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { ResumeWindowMs = 999 }), "resume window bounds");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { ClickKey = Keys.F9 }), "reserved click key");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { ClickKey = original.PauseKey }), "conflicting click and pause key");
    Check(SettingsStore.Load(profile) == AppSettings.CreateDefault(), "invalid save leaves existing file intact");
    string oldProfile = File.ReadAllText(profile);
    using (JsonDocument document = JsonDocument.Parse(oldProfile))
    {
        var oldSettings = new Dictionary<string, JsonElement>();
        foreach (JsonProperty property in document.RootElement.EnumerateObject())
            if (property.Name != "Theme" && property.Name != "AutoResume" && property.Name != "ResumeWindowMs" &&
                property.Name != "KeyboardClickEnabled" && property.Name != "ClickKey") oldSettings[property.Name] = property.Value.Clone();
        File.WriteAllText(profile, JsonSerializer.Serialize(oldSettings));
    }
    Check(SettingsStore.Load(profile).Theme == AppTheme.Dark, "older profile defaults to dark");
    AppSettings old = SettingsStore.Load(profile);
    Check(old.AutoResume && old.ResumeWindowMs == 5000 && !old.KeyboardClickEnabled && old.ClickKey == Keys.F6,
        "older profiles use safe click defaults and automatic recovery");
    var recovery = new TrackingRecovery();
    Check(!recovery.Waiting && !recovery.CanResume(100, 5000), "recovery starts paused");
    recovery.Start(1000);
    recovery.Start(2000);
    Check(recovery.CanResume(6000, 5000), "recovery within window");
    Check(recovery.Expired(6001, 5000) && !recovery.CanResume(6001, 5000), "recovery expires without extending window");
    recovery.Cancel();
    Check(!recovery.Waiting && !recovery.CanResume(2000, 5000), "manual pause cancels recovery");
    bool clickAllowed = true;
    var events = new List<bool>();
    var errors = new List<string>();
    using (var click = new KeyboardClick(() => clickAllowed, errors.Add, down => { events.Add(down); return true; }))
    {
        Check(click.ProcessKey(true, false, false) && click.ProcessKey(true, false, false),
            "click key down and repeat intercepted");
        Check(events.SequenceEqual(new[] { true }), "held key sends only one mouse down");
        Check(click.ProcessKey(false, true, false) && events.SequenceEqual(new[] { true, false }),
            "key release sends mouse up");
        click.ProcessKey(true, false, false);
        Check(click.Release() && events.SequenceEqual(new[] { true, false, true, false }),
            "tracking loss releases drag");
        clickAllowed = false;
        Check(click.ProcessKey(false, true, false), "release after interrupted drag remains intercepted");
        Check(!click.ProcessKey(true, false, false) && !click.ProcessKey(false, true, false),
            "paused click key passes through");
        clickAllowed = true;
        Check(!click.ProcessKey(true, false, true) && !click.ProcessKey(false, true, true),
            "modified shortcut does not click");
        Check(events.Count == 4 && errors.Count == 0, "no unexpected mouse events");
    }
    bool mouseUpSucceeds = false;
    using (var click = new KeyboardClick(() => true, errors.Add, down => down || mouseUpSucceeds))
    {
        click.ProcessKey(true, false, false);
        Check(!click.Release(), "mouse release failure is reported");
        mouseUpSucceeds = true;
        Check(click.Release(), "failed mouse release remains retryable");
    }
    using (var click = new KeyboardClick(() => false, errors.Add))
    {
        click.Configure(true, Keys.F6);
        Check(click.IsInstalled, "Windows keyboard hook installs");
        click.Configure(false, Keys.F6);
        Check(!click.IsInstalled, "Windows keyboard hook uninstalls");
    }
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
            Check(form.BackColor == Color.FromArgb(30, 30, 30), "settings starts dark");
            Check(FindControl(form, "Theme") != null && FindControl(form, "Apply") != null &&
                  FindControl(form, "Save As...") != null && FindControl(form, "Load...") != null,
                "settings controls available");
            var applyButton = (Button)FindControl(form, "Apply")!;
            Check(applyButton.FlatStyle == FlatStyle.Flat &&
                  applyButton.FlatAppearance.BorderColor == Color.FromArgb(80, 80, 80),
                "dark button border");
            var themePicker = FindControlOfType<ComboBox>(form)!;
            Check(themePicker.DrawMode == DrawMode.OwnerDrawFixed && themePicker.FlatStyle == FlatStyle.Flat,
                "dark dropdown styling");
            IntPtr handle = form.Handle;
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 18985))
            {
                int titleBar = 0;
                Check(Dwm.GetWindowAttribute(handle, 20, out titleBar, sizeof(int)) == 0 && titleBar == 1,
                    "dark native title bar");
            }
            ThemeManager.Apply(form, AppTheme.Light);
            Check(form.BackColor == SystemColors.Control, "light theme applied");
            Check(themePicker.DrawMode == DrawMode.Normal && themePicker.FlatStyle == FlatStyle.Standard,
                "light dropdown styling restored");
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 18985))
            {
                int titleBar = 1;
                Check(Dwm.GetWindowAttribute(handle, 20, out titleBar, sizeof(int)) == 0 && titleBar == 0,
                    "light native title bar");
            }
            ThemeManager.Apply(form, AppTheme.Dark);
            Check(form.BackColor == Color.FromArgb(30, 30, 30), "dark theme applied");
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

static T? FindControlOfType<T>(Control parent) where T : Control
{
    foreach (Control child in parent.Controls)
    {
        if (child is T match) return match;
        T? nested = FindControlOfType<T>(child);
        if (nested != null) return nested;
    }
    return null;
}

internal static class Dwm
{
    [System.Runtime.InteropServices.DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
    public static extern int GetWindowAttribute(IntPtr window, int attribute, out int value, int size);
}
