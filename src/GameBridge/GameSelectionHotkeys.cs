namespace EyeTrackerMouse;

internal sealed class GameSelectionHotkeys(
    Func<IntPtr, int, Keys, bool, (bool Success, int Error)> register,
    Func<IntPtr, int, (bool Success, int Error)> unregister)
{
    public const int Previous = 0x5401;
    public const int Next = 0x5402;
    public const int LeftClick = 0x5403;
    public const int RightClick = 0x5404;
    public const int ModeToggle = 0x5405;

    private bool previous;
    private bool next;
    private bool left;
    private bool right;
    private bool mode;

    public bool RotationRegistered => previous && next;
    public bool ClicksRegistered => left && right;
    public bool AnyClickRegistered => left || right;
    public bool ModeRegistered => mode;

    public string? EnsureMode(IntPtr handle, AppSettings settings)
    {
        if (mode) return null;
        var result = register(handle, ModeToggle, settings.GameModeKey, false);
        if (!result.Success) return Failure(settings.GameModeKey, result.Error);
        mode = true;
        return null;
    }

    public void ReleaseMode(IntPtr handle, AppSettings settings, Action<string> report) =>
        Release(handle, ModeToggle, settings.GameModeKey, ref mode, report);

    public string? EnsureRotation(IntPtr handle, AppSettings settings)
    {
        if (!previous)
        {
            var result = register(handle, Previous, settings.GameRotateLeftKey, false);
            if (!result.Success) return Failure(settings.GameRotateLeftKey, result.Error);
            previous = true;
        }
        if (!next)
        {
            var result = register(handle, Next, settings.GameRotateRightKey, false);
            if (!result.Success) return Failure(settings.GameRotateRightKey, result.Error);
            next = true;
        }
        return null;
    }

    public string? EnsureClicks(IntPtr handle, AppSettings settings)
    {
        if (!left)
        {
            var result = register(handle, LeftClick, settings.GameLeftClickKey, true);
            if (!result.Success) return Failure(settings.GameLeftClickKey, result.Error);
            left = true;
        }
        if (!right)
        {
            var result = register(handle, RightClick, settings.GameRightClickKey, true);
            if (!result.Success) return Failure(settings.GameRightClickKey, result.Error);
            right = true;
        }
        return null;
    }

    public void ReleaseClicks(IntPtr handle, AppSettings settings, Action<string> report)
    {
        Release(handle, LeftClick, settings.GameLeftClickKey, ref left, report);
        Release(handle, RightClick, settings.GameRightClickKey, ref right, report);
    }

    public void ReleaseRotation(IntPtr handle, AppSettings settings, Action<string> report)
    {
        Release(handle, Previous, settings.GameRotateLeftKey, ref previous, report);
        Release(handle, Next, settings.GameRotateRightKey, ref next, report);
    }

    public void HandleDestroyed() => previous = next = left = right = mode = false;

    private void Release(IntPtr handle, int id, Keys key, ref bool registered, Action<string> report)
    {
        if (!registered) return;
        var result = unregister(handle, id);
        if (result.Success) registered = false;
        else report($"Could not release {key} (Windows error {result.Error}). Restart the application.");
    }

    private static string Failure(Keys key, int error) =>
        $"Could not register {key} (Windows error {error}). Check for conflicting shortcuts.";
}
