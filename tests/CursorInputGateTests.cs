using EyeTrackerMouse;

internal static class CursorInputGateTests
{
    public static void Run()
    {
        var gate = new CursorInputGate();
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }

        Check(!gate.IsBlocked, "Cursor input should start unblocked");
        gate.SetConfigurationPageActive(true);
        Check(gate.IsBlocked, "A configuration page should block cursor input");
        using (gate.EnterModal())
        {
            gate.SetConfigurationPageActive(false);
            Check(gate.IsBlocked, "Closing the configuration page must not unblock an active modal");
            IDisposable nested = gate.EnterModal();
            IDisposable outer = gate.EnterModal();
            nested.Dispose();
            Check(gate.IsBlocked, "Disposing one modal must not unblock another modal");
            outer.Dispose();
            Check(gate.IsBlocked, "Nested modal disposal must preserve the enclosing modal block");
        }
        Check(!gate.IsBlocked, "Disposing the last modal must restore cursor input");
        gate.SetConfigurationPageActive(true);
        using (gate.EnterModal())
            gate.SetConfigurationPageActive(false);
        Check(!gate.IsBlocked, "The configuration page state should survive modal scope restoration");
        Console.WriteLine("PASS: cursor input gate preserves page and nested modal safety");
    }
}
