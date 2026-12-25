namespace EyeTrackerMouse.Targeting;

/// <summary>How the aim lock is triggered (stage D3); the mode key cycles through them.</summary>
internal enum AimLockMode
{
    /// <summary>No lock; the selection preview may still run.</summary>
    Off,
    /// <summary>Lock onto the favourite while the lock key is held; release on key up.</summary>
    Hold,
    /// <summary>A key press locks onto the favourite, the next press releases.</summary>
    Tap,
    /// <summary>Lock onto every bound favourite without a key.</summary>
    Auto
}

/// <summary>One update of the aim lock.</summary>
/// <param name="Allowed">
/// False blocks and releases the lock: game not in front, stale frame or gaze, passive
/// recording, or the selection is off.
/// </param>
/// <param name="Favourite">The bound candidate of the gaze selection, or null.</param>
/// <param name="Present">Whether an enemy is still a candidate (on screen, in line of sight).</param>
/// <param name="Feedback">The mod's latest lock status, or null.</param>
internal readonly record struct AimLockInput(
    AimLockMode Mode, bool Allowed, bool KeyDown, string? Favourite, Func<string, bool> Present,
    DrgLockStatus? Feedback, double NowSeconds = 0);

/// <summary>What to send to the game after an update.</summary>
/// <param name="Lock">Lock target to (re)send, the message is also the heartbeat; null for none.</param>
/// <param name="Release">Reason to send a release for <see cref="Generation"/>, or null.</param>
internal readonly record struct AimLockCommand(string? Lock, long Generation, string? Release);

/// <summary>
/// Aim lock state machine (docs/ROADMAP.md, section 3.6): Off → ready → lock (the mod turns
/// and follows) → release → ready. Each new lock gets a new generation, so the mod can tell
/// a fresh lock from the repeats of one it already ended. A release by the mod (the player
/// moved the mouse, target lost, refused lobby) holds until the trigger changes: key up in
/// Hold, the next press in Tap, a different favourite in Auto, so the lock does not fight
/// the player. Not thread-safe.
/// </summary>
internal sealed class AimLock
{
    public const double MaxDegPerSecond = 360;
    public const double EaseDeg = 6;
    public const double ToleranceDeg = 0.3;
    /// <summary>Own mouse movement (decaying sum, degrees) that ends the lock in the mod.</summary>
    public const double OverrideDeg = 5;
    /// <summary>Auto mode: pause after the mod released the lock before locking again (own mouse movement).</summary>
    public const double AutoRelockSeconds = 0.3;

    private bool keyWasDown;
    private AimLockMode lastMode;
    private bool suppressed;
    private string? suppressedTarget;
    private double suppressedAt;

    public string? Target { get; private set; }
    /// <summary>
    /// Starts at the current Unix time in milliseconds, so the generations of a restarted
    /// Heimdall stay above those the running mod has already ended.
    /// </summary>
    public long Generation { get; private set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    /// <summary>Why the last lock ended (for the status line), or null.</summary>
    public string? LastRelease { get; private set; }

    public AimLockCommand Update(AimLockInput input)
    {
        bool pressed = input.KeyDown && !keyWasDown;
        bool releasedKey = !input.KeyDown && keyWasDown;
        keyWasDown = input.KeyDown;

        // The mod ended our current lock.
        if (Target != null && input.Feedback is { State: "released" } feedback && feedback.Lock == Generation)
        {
            LastRelease = feedback.Reason ?? "released";
            suppressed = true;
            suppressedTarget = Target;
            suppressedAt = input.NowSeconds;
            Target = null;
        }

        bool modeChanged = input.Mode != lastMode;
        lastMode = input.Mode;
        if (modeChanged)
        {
            suppressed = false;
            if (Target != null) return End("mode_change");
        }
        if (input.Mode == AimLockMode.Off || !input.Allowed)
            return End(input.Mode == AimLockMode.Off ? "mode_off" : "blocked");
        if (Target != null && !input.Present(Target))
            return End("target_lost");

        switch (input.Mode)
        {
            case AimLockMode.Hold:
                if (releasedKey || !input.KeyDown)
                {
                    suppressed = false;
                    return End("key_up");
                }
                // Holding the key before a favourite exists locks as soon as there is one.
                if (Target == null && !suppressed && input.Favourite is string holdTarget) Start(holdTarget);
                break;
            case AimLockMode.Tap:
                if (pressed)
                {
                    suppressed = false;
                    if (Target != null) return End("key");
                    if (input.Favourite is string tapTarget) Start(tapTarget);
                }
                // The lock lasts while the gaze stays on the target.
                else if (Target != null && input.Favourite != Target)
                    return End("gaze_left");
                break;
            case AimLockMode.Auto:
                // A short pause, not until the favourite changes: the gaze often stays on the
                // same enemy, and enemies close in fast.
                if (suppressed && (input.Favourite != suppressedTarget || input.NowSeconds - suppressedAt >= AutoRelockSeconds))
                    suppressed = false;
                if (suppressed) break;
                if (input.Favourite is not string autoTarget) return End("gaze_left");
                // A new generation replaces the old lock in the mod; no release needed.
                if (autoTarget != Target) Start(autoTarget);
                break;
        }
        return new(Target, Generation, null);
    }

    public void Reset()
    {
        Target = null;
        keyWasDown = false;
        lastMode = AimLockMode.Off;
        suppressed = false;
        suppressedTarget = null;
    }

    private void Start(string target)
    {
        Target = target;
        Generation++;
        LastRelease = null;
    }

    private AimLockCommand End(string reason)
    {
        if (Target == null) return new(null, Generation, null);
        Target = null;
        LastRelease = reason;
        return new(null, Generation, reason);
    }

    /// <summary>The lock message for the mod (port 47323), also its heartbeat.</summary>
    public static string LockMessage(string target, long generation) =>
        System.FormattableString.Invariant(
            $$"""{"k":"lock","v":1,"lock":{{generation}},"target_id":"{{target}}","max_deg_s":{{MaxDegPerSecond}},"ease_deg":{{EaseDeg}},"tol_deg":{{ToleranceDeg}},"override_deg":{{OverrideDeg}},"follow":true}""");

    public static string ReleaseMessage(long generation, string reason) =>
        System.FormattableString.Invariant($$"""{"k":"release","v":1,"lock":{{generation}},"reason":"{{reason}}"}""");
}
