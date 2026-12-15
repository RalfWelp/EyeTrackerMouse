using System.ComponentModel;

namespace EyeTrackerMouse;

internal sealed class SettingsTransaction(
    Func<int, AppSettings, bool> registerHotkey,
    Func<int, bool> unregisterHotkey,
    Action<bool, Keys> configureClick,
    Action<AppSettings> save)
{
    internal sealed record Result(
        string? Error, bool Applied, bool HotkeyRegistered, int HotkeyId,
        bool RefreshUi = false, bool DisableControl = false);

    public Result Apply(AppSettings current, AppSettings candidate, bool recording, bool clickKeyHeld,
        bool clickInstalled, bool hotkeyRegistered, int hotkeyId)
    {
        Result Failure(string error, bool refreshUi = false, bool disableControl = false) =>
            new(error, false, hotkeyRegistered, hotkeyId, refreshUi, disableControl);

        if (recording) return Failure("Stop the recording before applying settings.");
        candidate.Validate();
        if (clickKeyHeld) return Failure("Release the click key before applying settings.");

        bool shortcutChanged = candidate.PauseKey != current.PauseKey || candidate.Control != current.Control ||
                               candidate.Alt != current.Alt || candidate.Shift != current.Shift;
        bool registerNew = shortcutChanged || !hotkeyRegistered;
        int newId = hotkeyId == 1 ? 2 : 1;
        if (registerNew && !registerHotkey(newId, candidate))
            return Failure($"Cannot register {candidate.Shortcut}. Choose a different shortcut; the previous settings remain active.");

        bool clickChanged = candidate.KeyboardClickEnabled != current.KeyboardClickEnabled ||
                            candidate.ClickKey != current.ClickKey ||
                            candidate.KeyboardClickEnabled != clickInstalled;
        if (clickChanged)
        {
            try { configureClick(candidate.KeyboardClickEnabled, candidate.ClickKey); }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
            {
                string releaseError = registerNew && !unregisterHotkey(newId)
                    ? " Could not release the new shortcut; restart the application." : "";
                try { configureClick(current.KeyboardClickEnabled, current.ClickKey); }
                catch (Exception rollback) when (rollback is Win32Exception or InvalidOperationException)
                {
                    return Failure($"Could not configure keyboard clicking: {ex.Message} Restoring it also failed: {rollback.Message}{releaseError}", refreshUi: true);
                }
                return Failure($"Could not configure keyboard clicking: {ex.Message}{releaseError}");
            }
        }
        try { save(candidate); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            if (clickChanged)
            {
                try { configureClick(current.KeyboardClickEnabled, current.ClickKey); }
                catch (Exception rollback) when (rollback is Win32Exception or InvalidOperationException)
                {
                    string releaseError = registerNew && !unregisterHotkey(newId)
                        ? " Could not release the new shortcut; restart the application." : "";
                    return Failure($"Could not save settings: {ex.Message} Restoring keyboard clicking also failed: {rollback.Message}{releaseError}", refreshUi: true);
                }
            }
            if (registerNew && !unregisterHotkey(newId))
                return Failure($"Could not save settings: {ex.Message} Also could not release the new shortcut; restart the application.");
            return Failure($"Could not save settings: {ex.Message} The previous settings remain active.");
        }
        if (registerNew)
        {
            if (hotkeyRegistered && !unregisterHotkey(hotkeyId))
            {
                string releaseError = !unregisterHotkey(newId)
                    ? " The new shortcut could not be released either." : "";
                return new Result($"Could not release the previous shortcut. Control is disabled; restart the application. The new settings were saved.{releaseError}",
                    false, false, hotkeyId, DisableControl: true);
            }
            hotkeyId = newId;
            hotkeyRegistered = true;
        }
        return new Result(null, true, hotkeyRegistered, hotkeyId);
    }
}
