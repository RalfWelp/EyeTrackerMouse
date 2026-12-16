using EyeTrackerMouse;

internal static class PauseHotkeyHostTests
{
    public static void Run()
    {
        var calls = new List<string>();
        bool release = false;
        var host = new PauseHotkeyHost(
            (window, id, _) => { calls.Add($"register:{window}:{id}"); return true; },
            (window, id) => { calls.Add($"unregister:{window}:{id}"); return release; });
        void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        Check(!host.Register(1, AppSettings.CreateDefault()), "An unattached host must not register a hotkey");
        IntPtr window = new(1234);
        host.Attach(window);
        Check(host.Register(1, AppSettings.CreateDefault()) &&
              calls.SequenceEqual(new[] { "register:1234:1" }),
            "The pause hotkey must register against its owning window");
        Check(host.IsHotkeyMessage(WindowsInput.HotkeyMessage, (IntPtr)1) &&
              !host.IsHotkeyMessage(WindowsInput.HotkeyMessage, (IntPtr)2) &&
              !host.IsHotkeyMessage(0, (IntPtr)1),
            "Only registered pause-hotkey messages may be handled");
        Check(!host.Unregister(1) && host.IsHotkeyMessage(WindowsInput.HotkeyMessage, (IntPtr)1),
            "A failed unregister must retain the registration for rollback and diagnostics");
        release = true;
        Check(host.Unregister(1) && !host.IsHotkeyMessage(WindowsInput.HotkeyMessage, (IntPtr)1),
            "A successful unregister must stop dispatching the hotkey");
        host.Detach();
        Check(!host.IsAttached && !host.Register(1, AppSettings.CreateDefault()),
            "A detached host must not accept registrations");
        Console.WriteLine("PASS: pause hotkey window ownership and registration state");
    }
}
