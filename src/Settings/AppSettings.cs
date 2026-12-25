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
    Manual,
    Off
}

internal sealed record OverlayProfile(
    [property: System.Text.Json.Serialization.JsonRequired] string Name,
    [property: System.Text.Json.Serialization.JsonRequired] int StartRgb,
    [property: System.Text.Json.Serialization.JsonRequired] int EndRgb,
    [property: System.Text.Json.Serialization.JsonRequired] int Opacity,
    [property: System.Text.Json.Serialization.JsonRequired] int BorderWidth,
    [property: System.Text.Json.Serialization.JsonRequired] int CornerRadius)
{
    public static OverlayProfile FromSettings(string name, AppSettings settings) =>
        new(name, settings.SelectionGradientStartRgb, settings.SelectionGradientEndRgb,
            settings.SelectionOpacityPercent, settings.SelectionBorderWidth, settings.SelectionCornerRadius);

    public AppSettings ApplyTo(AppSettings settings) => settings with
    {
        SelectionGradientStartRgb = StartRgb, SelectionGradientEndRgb = EndRgb,
        SelectionOpacityPercent = Opacity, SelectionBorderWidth = BorderWidth, SelectionCornerRadius = CornerRadius
    };

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Name) || Name != Name.Trim() || Name.Length > 40 || Name.Any(char.IsControl))
            throw new InvalidDataException("Overlay profile names must contain 1–40 characters without surrounding whitespace.");
        if (StartRgb is < 0 or > 0xFFFFFF || EndRgb is < 0 or > 0xFFFFFF ||
            Opacity is < 10 or > 100 || BorderWidth is < 1 or > 12 || CornerRadius is < 0 or > 40)
            throw new InvalidDataException($"Invalid overlay settings in profile '{Name}'.");
    }
}

internal sealed class OverlayProfileSet : IEquatable<OverlayProfileSet>
{
    public required OverlayProfile[] Profiles { get; init; }
    public required string ActiveName { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public OverlayProfile Active => Profiles.First(profile => profile.Name == ActiveName);

    public void Validate()
    {
        if (Profiles == null || Profiles.Length == 0 || Profiles.Length > 100 || string.IsNullOrWhiteSpace(ActiveName))
            throw new InvalidDataException("Overlay profiles must contain 1–100 entries and an active profile.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (OverlayProfile? profile in Profiles)
        {
            if (profile == null) throw new InvalidDataException("Overlay profiles cannot contain empty entries.");
            profile.Validate();
            if (!names.Add(profile.Name)) throw new InvalidDataException($"Duplicate overlay profile name: {profile.Name}.");
        }
        if (!Profiles.Any(profile => profile.Name == ActiveName))
            throw new InvalidDataException("The active overlay profile does not exist.");
    }

    public bool Equals(OverlayProfileSet? other) =>
        other != null && ActiveName == other.ActiveName && Profiles.SequenceEqual(other.Profiles);
    public override bool Equals(object? obj) => obj is OverlayProfileSet other && Equals(other);
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(ActiveName);
        foreach (OverlayProfile profile in Profiles) hash.Add(profile);
        return hash.ToHashCode();
    }
}

internal sealed record AppSettings
{
    public required int Version { get; init; }
    public required Keys PauseKey { get; init; }
    public Keys MoveKey { get; init; } = Keys.F9;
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
    public Keys GameRotateLeftKey { get; init; } = Keys.F14;
    public Keys GameRotateRightKey { get; init; } = Keys.F16;
    public Keys GameLeftClickKey { get; init; } = Keys.F17;
    public Keys GameRightClickKey { get; init; } = Keys.F18;
    // Aim-lock profiles (DRG): toggles the gaze selection preview in game. These profiles
    // have no target clicks, so it may share a key with them.
    public Keys GameModeKey { get; init; } = Keys.F18;
    // Aim-lock profiles: triggers the lock in the Hold and Tap modes. Polled, not registered,
    // so the game still sees it; may share a key with the target clicks like the mode key.
    public Keys GameLockKey { get; init; } = Keys.F17;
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
    public int ManualXLeftGainPercent { get; init; } = 100;
    public int ManualXRightGainPercent { get; init; } = 100;
    public int ManualYLeftGainPercent { get; init; } = 100;
    public int ManualYRightGainPercent { get; init; } = 100;
    public int ManualXExpo { get; init; }
    public int ManualYExpo { get; init; }
    public int SelectionGradientStartRgb { get; init; } = 0x32D7FF;
    public int SelectionGradientEndRgb { get; init; } = 0x965BFF;
    public int SelectionOpacityPercent { get; init; } = 85;
    public int SelectionBorderWidth { get; init; } = 4;
    public int SelectionCornerRadius { get; init; } = 14;
    public OverlayProfileSet? OverlayProfiles { get; init; }

    /// <summary>
    /// Active game profile id (see GameProfileRegistry). Older settings files lack it and
    /// load as Slay the Spire 2. The Slay the Spire 2 hotkeys stay at the top level for
    /// compatibility; settings of later profiles get their own node.
    /// </summary>
    public string GameProfile { get; init; } = Sts2Profile.ProfileId;

    public OverlayProfileSet GetOverlayProfiles() => OverlayProfiles ?? new OverlayProfileSet
    {
        ActiveName = "Current",
        Profiles =
        [
            OverlayProfile.FromSettings("Current", this),
            new("Gold", 0xE8B94F, 0xF6D991, 85, 4, 14),
            new("Beam", 0x32D7FF, 0x965BFF, 85, 4, 14),
            new("Teal", 0x22D3B6, 0x0EA5A6, 85, 4, 14)
        ]
    };

    public AppSettings SynchronizeActiveOverlay()
    {
        if (OverlayProfiles == null) return this;
        OverlayProfile updated = OverlayProfile.FromSettings(OverlayProfiles.ActiveName, this);
        return this with { OverlayProfiles = new OverlayProfileSet
        {
            ActiveName = OverlayProfiles.ActiveName,
            Profiles = OverlayProfiles.Profiles.Select(profile => profile.Name == updated.Name ? updated : profile).ToArray()
        } };
    }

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
        if (!IsAllowedKey(PauseKey) || !IsAllowedKey(MoveKey))
            throw new InvalidDataException("Direct-control keys must be F1-F24, A-Z, or 0-9.");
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
            throw new InvalidDataException("Click key must be F1-F24, A-Z, or 0-9.");
        if (new[] { PauseKey, MoveKey, ClickKey }.Distinct().Count() != 3)
            throw new InvalidDataException("Pause, move and click keys must be different.");
        Keys[] gameKeys = [GameRotateLeftKey, GameRotateRightKey, GameLeftClickKey, GameRightClickKey];
        if (gameKeys.Any(key => !IsAllowedKey(key)))
            throw new InvalidDataException("Game Bridge keys must be F1-F24, A-Z, or 0-9.");
        (Keys Key, string Action)[] shortcuts =
        [
            (GameRotateLeftKey, "Rotate to previous candidate"),
            (GameRotateRightKey, "Rotate to next candidate"),
            (GameLeftClickKey, "Left-click target"),
            (GameRightClickKey, "Right-click target"),
            (PauseKey, "Pause / enable"),
            (MoveKey, "Hold-to-move"),
            (ClickKey, "Left-click / drag")
        ];
        if (!IsAllowedKey(GameModeKey))
            throw new InvalidDataException("Game Bridge keys must be F1-F24, A-Z, or 0-9.");
        foreach (var (key, action) in shortcuts.Where(entry => entry.Key == GameModeKey &&
                     entry.Action is not ("Left-click target" or "Right-click target")))
            throw new InvalidDataException(
                $"Key '{key}' is assigned to both Aim mode toggle and {action}. Choose different keys.");
        if (!IsAllowedKey(GameLockKey))
            throw new InvalidDataException("Game Bridge keys must be F1-F24, A-Z, or 0-9.");
        if (GameLockKey == GameModeKey)
            throw new InvalidDataException($"Key '{GameLockKey}' is assigned to both Aim lock and Aim mode toggle. Choose different keys.");
        foreach (var (key, action) in shortcuts.Where(entry => entry.Key == GameLockKey &&
                     entry.Action is not ("Left-click target" or "Right-click target")))
            throw new InvalidDataException(
                $"Key '{key}' is assigned to both Aim lock and {action}. Choose different keys.");
        for (int i = 0; i < gameKeys.Length; i++)
            for (int j = i + 1; j < shortcuts.Length; j++)
                if (shortcuts[i].Key == shortcuts[j].Key)
                    throw new InvalidDataException(
                        $"Key '{shortcuts[i].Key}' is assigned to both {shortcuts[i].Action} and {shortcuts[j].Action}. Choose different keys.");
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
        if (ManualXLeftGainPercent < 100 || ManualXLeftGainPercent > 200 ||
            ManualXRightGainPercent < 100 || ManualXRightGainPercent > 200 ||
            ManualYLeftGainPercent < 100 || ManualYLeftGainPercent > 200 ||
            ManualYRightGainPercent < 100 || ManualYRightGainPercent > 200 ||
            ManualXExpo < 0 || ManualXExpo > 100 || ManualYExpo < 0 || ManualYExpo > 100)
            throw new InvalidDataException("Manual curve multipliers must be between 1.00 and 2.00, and expo between 0 and 100%.");
        if (SelectionGradientStartRgb is < 0 or > 0xFFFFFF || SelectionGradientEndRgb is < 0 or > 0xFFFFFF ||
            SelectionOpacityPercent is < 10 or > 100 || SelectionBorderWidth is < 1 or > 12 ||
            SelectionCornerRadius is < 0 or > 40)
            throw new InvalidDataException("Invalid selection overlay colours, opacity, border width or corner radius.");
        if (!GameProfileRegistry.Contains(GameProfile))
            throw new InvalidDataException($"Unknown game profile: {GameProfile}.");
        if (OverlayProfiles != null)
        {
            OverlayProfiles.Validate();
            if (OverlayProfile.FromSettings(OverlayProfiles.ActiveName, this) != OverlayProfiles.Active)
                throw new InvalidDataException("The active overlay profile does not match the selection overlay settings.");
        }
    }

    public static bool IsAllowedKey(Keys key) =>
        (key >= Keys.F1 && key <= Keys.F24) ||
        (key >= Keys.A && key <= Keys.Z) || (key >= Keys.D0 && key <= Keys.D9);
}
