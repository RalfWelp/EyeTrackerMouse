using EyeTrackerMouse;

internal static class GameSelectionHotkeyTests
{
    public static void Run()
    {
        var registered = new Dictionary<int, bool>();
        var errors = new List<string>();
        int failRegister = 0, failRelease = 0;
        var keys = new GameSelectionHotkeys(
            (_, id, _, noRepeat) =>
            {
                if (id == failRegister) return (false, 123);
                if (!registered.TryAdd(id, noRepeat)) throw new Exception("Hotkey was registered twice");
                return (true, 0);
            },
            (_, id) =>
            {
                if (id == failRelease) return (false, 456);
                if (!registered.Remove(id)) throw new Exception("Unknown hotkey was released");
                return (true, 0);
            });
        var settings = AppSettings.CreateDefault();
        IntPtr handle = new(1);
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }

        failRegister = GameSelectionHotkeys.Next;
        string? failure = keys.EnsureRotation(handle, settings);
        Check(failure != null && failure.Contains("123") && !keys.RotationRegistered &&
              registered.ContainsKey(GameSelectionHotkeys.Previous), "Partial rotation registration was not reported");
        keys.ReleaseRotation(handle, settings, errors.Add);
        Check(registered.Count == 0, "Partial rotation registration was not released");

        failRegister = 0;
        Check(keys.EnsureRotation(handle, settings) == null && keys.EnsureRotation(handle, settings) == null &&
              keys.RotationRegistered && registered.Values.All(noRepeat => !noRepeat),
            "Rotation hotkeys were not registered idempotently");
        failRegister = GameSelectionHotkeys.RightClick;
        failure = keys.EnsureClicks(handle, settings);
        Check(failure != null && failure.Contains("123") && keys.AnyClickRegistered && !keys.ClicksRegistered,
            "Partial click registration was not reported");
        failRelease = GameSelectionHotkeys.LeftClick;
        keys.ReleaseClicks(handle, settings, errors.Add);
        Check(keys.AnyClickRegistered && errors.Count == 1 && errors[0].Contains("456"),
            "Failed click hotkey release was not retained and reported");
        failRelease = 0;
        keys.ReleaseClicks(handle, settings, errors.Add);
        Check(!keys.AnyClickRegistered, "Failed click hotkey release could not be retried");

        failRegister = 0;
        Check(keys.EnsureClicks(handle, settings) == null && keys.ClicksRegistered &&
              registered[GameSelectionHotkeys.LeftClick] && registered[GameSelectionHotkeys.RightClick],
            "Click hotkeys did not disable repeat");
        keys.ReleaseClicks(handle, settings, errors.Add);
        keys.ReleaseRotation(handle, settings, errors.Add);
        Check(registered.Count == 0 && !keys.RotationRegistered && !keys.ClicksRegistered,
            "Hotkeys remained registered after release");
        Console.WriteLine("PASS: game selection hotkey registration, failures and cleanup");
    }
}
