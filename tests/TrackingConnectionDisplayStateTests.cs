using EyeTrackerMouse;

internal static class TrackingConnectionDisplayStateTests
{
    public static void Run()
    {
        var state = new TrackingConnectionDisplayState();
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }

        Check(state.Status == TrackingConnectionStatus.Disconnected && !state.Connected && !state.Faulted,
            "Connection display must start disconnected");
        state.SetConnected();
        Check(state.Status == TrackingConnectionStatus.Connected && state.Connected && !state.Faulted,
            "Connected state was not exposed");
        state.SetFaulted();
        Check(state.Status == TrackingConnectionStatus.Faulted && state.Faulted && !state.Connected,
            "Fault state was not exposed");
        state.SetDisconnected();
        Check(state.Status == TrackingConnectionStatus.Disconnected && !state.Connected && !state.Faulted,
            "Reconnect preparation did not reset the connection state");
        Console.WriteLine("PASS: tracking connection display state transitions");
    }
}
