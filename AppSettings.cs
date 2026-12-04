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

internal enum GazeCorrectionMode
{
    Calibrated,
    Manual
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
    public bool UseKalman { get; init; } = true;
    public bool UseAdaptiveSmoothing { get; init; } = true;
    public bool UseVelocityDeadZone { get; init; } = true;
    public decimal KalmanProcessNoise { get; init; } = 0.1m;
    public decimal KalmanMeasurementNoise { get; init; } = 4m;
    public decimal AdaptiveProcessNoiseLow { get; init; } = 0.3m;
    public decimal AdaptiveProcessNoiseMedium { get; init; } = 0.15m;
    public decimal AdaptiveProcessNoiseHigh { get; init; } = 0.08m;
    public decimal AdaptiveMeasurementNoiseLow { get; init; } = 8m;
    public decimal AdaptiveMeasurementNoiseMedium { get; init; } = 5m;
    public decimal AdaptiveMeasurementNoiseHigh { get; init; } = 2m;
    public decimal DeadZoneThreshold { get; init; } = 0.5m;
    public decimal DeadZoneFreezeStrength { get; init; } = 0.3m;
    public int GazeOffsetStrengthX { get; init; } = 100;
    public int GazeOffsetStrengthY { get; init; } = 100;
    public GazeCorrectionMode CorrectionMode { get; init; } = GazeCorrectionMode.Calibrated;
    public int ManualXStart { get; init; }
    public int ManualXEnd { get; init; } = 100;
    public int ManualYStart { get; init; }
    public int ManualYEnd { get; init; } = 100;
    public int ManualXExpo { get; init; }
    public int ManualYExpo { get; init; }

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
        if (new[] { KalmanProcessNoise, KalmanMeasurementNoise, AdaptiveProcessNoiseLow,
                    AdaptiveProcessNoiseMedium, AdaptiveProcessNoiseHigh, AdaptiveMeasurementNoiseLow,
                    AdaptiveMeasurementNoiseMedium, AdaptiveMeasurementNoiseHigh }.Any(value => value < 0.01m || value > 100m))
            throw new InvalidDataException("Kalman noise values must be between 0.01 and 100.00.");
        if (DeadZoneThreshold < 0.01m || DeadZoneThreshold > 10m)
            throw new InvalidDataException("Dead-zone threshold must be between 0.01 and 10.00 px/ms.");
        if (DeadZoneFreezeStrength < 0m || DeadZoneFreezeStrength > 1m)
            throw new InvalidDataException("Dead-zone freeze strength must be between 0.00 and 1.00.");
        if (GazeOffsetStrengthX < 0 || GazeOffsetStrengthX > 100 ||
            GazeOffsetStrengthY < 0 || GazeOffsetStrengthY > 100)
            throw new InvalidDataException("Gaze offset strength must be between 0 and 100 percent.");
        if (!Enum.IsDefined(CorrectionMode))
            throw new InvalidDataException("Invalid gaze correction mode.");
        if (ManualXStart < 0 || ManualXEnd > 100 || ManualXStart >= ManualXEnd ||
            ManualYStart < 0 || ManualYEnd > 100 || ManualYStart >= ManualYEnd ||
            ManualXExpo < -100 || ManualXExpo > 100 || ManualYExpo < -100 || ManualYExpo > 100)
            throw new InvalidDataException("Manual curve endpoints must be ordered within 0–100%, and expo within -100–100%.");
        if (CorrectionMode == GazeCorrectionMode.Manual &&
            (ManualXStart > 50 || ManualXEnd < 50 || ManualYStart > 50 || ManualYEnd < 50))
            throw new InvalidDataException("Manual curve starts must be at or below 50%, and ends at or above 50%.");
    }

    public static bool IsAllowedKey(Keys key) =>
        (key >= Keys.F1 && key <= Keys.F12 && key != Keys.F9) ||
        (key >= Keys.A && key <= Keys.Z) || (key >= Keys.D0 && key <= Keys.D9);
}
