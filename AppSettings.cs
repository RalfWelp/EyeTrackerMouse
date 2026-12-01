namespace EyeTrackerMouse;

internal enum MovementMode
{
    Continuous,
    HoldF9
}

internal enum AppTheme
{
    Dark,
    Light
}

internal sealed record AppSettings
{
    public required int Version { get; init; }
    public required Keys PauseKey { get; init; }
    public required bool Control { get; init; }
    public required bool Alt { get; init; }
    public required bool Shift { get; init; }
    public required MovementMode DefaultMode { get; init; }
    public required decimal Smoothing { get; init; }
    public required int TrackingTimeoutMs { get; init; }
    public AppTheme Theme { get; init; } = AppTheme.Dark;
    public bool AutoResume { get; init; } = true;
    public int ResumeWindowMs { get; init; } = 5000;
    public bool KeyboardClickEnabled { get; init; }
    public Keys ClickKey { get; init; } = Keys.F6;

    public static AppSettings CreateDefault() => new()
    {
        Version = 1, PauseKey = Keys.F8, Control = false, Alt = false, Shift = false,
        DefaultMode = MovementMode.Continuous, Smoothing = 0.35m, TrackingTimeoutMs = 500
    };

    public string Shortcut => string.Concat(Control ? "Ctrl+" : "", Alt ? "Alt+" : "",
        Shift ? "Shift+" : "", PauseKey.ToString());

    public void Validate()
    {
        if (Version != 1) throw new InvalidDataException($"Unsupported configuration version: {Version}.");
        if (!IsAllowedKey(PauseKey))
            throw new InvalidDataException("Pause key must be F1-F12 (except F9), A-Z, or 0-9.");
        if (!Enum.IsDefined(DefaultMode))
            throw new InvalidDataException("Invalid default movement mode.");
        if (!Enum.IsDefined(Theme))
            throw new InvalidDataException("Invalid theme.");
        if (Smoothing < 0.01m || Smoothing > 1m)
            throw new InvalidDataException("Smoothing must be between 0.01 and 1.00.");
        if (TrackingTimeoutMs < 100 || TrackingTimeoutMs > 5000)
            throw new InvalidDataException("Tracking timeout must be between 100 and 5000 ms.");
        if (ResumeWindowMs < 1000 || ResumeWindowMs > 30000)
            throw new InvalidDataException("Automatic resume window must be between 1000 and 30000 ms.");
        if (!IsAllowedKey(ClickKey))
            throw new InvalidDataException("Click key must be F1-F12 (except F9), A-Z, or 0-9.");
        if (KeyboardClickEnabled && ClickKey == PauseKey)
            throw new InvalidDataException("The click key must differ from the pause key.");
    }

    public static bool IsAllowedKey(Keys key) =>
        (key >= Keys.F1 && key <= Keys.F12 && key != Keys.F9) ||
        (key >= Keys.A && key <= Keys.Z) || (key >= Keys.D0 && key <= Keys.D9);
}
