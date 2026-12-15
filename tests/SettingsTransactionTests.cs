using EyeTrackerMouse;

internal static class SettingsTransactionTests
{
    public static void Run()
    {
        AppSettings current = AppSettings.CreateDefault();
        AppSettings candidate = current with { PauseKey = Keys.F7, KeyboardClickEnabled = true, ClickKey = Keys.F5 };
        var calls = new List<string>();
        bool failRegistration = false;
        bool failSave = false;
        bool failOldRelease = false;
        bool failNewRelease = false;
        bool failClick = false;
        var transaction = new SettingsTransaction(
            (id, _) => { calls.Add($"register:{id}"); return !failRegistration; },
            id => { calls.Add($"unregister:{id}"); return !(failOldRelease && id == 1 || failNewRelease && id == 2); },
            (active, key) =>
            {
                calls.Add($"click:{active}:{key}");
                if (active && failClick) throw new InvalidOperationException("hook failed");
            },
            _ => { calls.Add("save"); if (failSave) throw new IOException("disk failed"); });

        SettingsTransaction.Result Apply(bool recording = false) =>
            transaction.Apply(current, candidate, recording, false, false, true, 1);
        void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        var result = Apply(recording: true);
        Check(!result.Applied && result.Error!.Contains("Stop the recording") && calls.Count == 0,
            "Recording must prevent settings transaction side effects");

        failRegistration = true;
        result = Apply();
        Check(!result.Applied && result.Error!.Contains("Cannot register") &&
              calls.SequenceEqual(new[] { "register:2" }), "Hotkey conflict must leave existing settings unchanged");

        calls.Clear();
        failRegistration = false;
        failClick = true;
        result = Apply();
        Check(!result.Applied && result.Error!.Contains("hook failed") &&
              calls.SequenceEqual(new[] { "register:2", "click:True:F5", "unregister:2", "click:False:F6" }),
            "Failed click configuration must restore the previous hook and release the new hotkey");

        calls.Clear();
        failNewRelease = true;
        result = Apply();
        Check(!result.Applied && result.Error!.Contains("Could not release the new shortcut"),
            "Failure to release the new shortcut must be reported");

        calls.Clear();
        failNewRelease = false;
        failClick = false;
        failSave = true;
        result = Apply();
        Check(!result.Applied && result.HotkeyRegistered && result.HotkeyId == 1 &&
              result.Error!.Contains("disk failed") &&
              calls.SequenceEqual(new[] { "register:2", "click:True:F5", "save", "click:False:F6", "unregister:2" }),
            "Save failure must restore the previous hook and hotkey");

        calls.Clear();
        failSave = false;
        failOldRelease = true;
        result = Apply();
        Check(!result.Applied && !result.HotkeyRegistered && result.DisableControl &&
              calls.SequenceEqual(new[] { "register:2", "click:True:F5", "save", "unregister:1", "unregister:2" }),
            "Failed old-hotkey release must disable control");

        calls.Clear();
        failOldRelease = false;
        result = Apply();
        Check(result.Applied && result.Error == null && result.HotkeyRegistered && result.HotkeyId == 2 &&
              calls.SequenceEqual(new[] { "register:2", "click:True:F5", "save", "unregister:1" }),
            "Successful transaction must commit the new hotkey after saving");
        Console.WriteLine("PASS: settings transaction safeguards and rollback");
    }
}
