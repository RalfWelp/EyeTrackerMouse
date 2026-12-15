using EyeTrackerMouse;

internal static class TrackingUpdateTimerTests
{
    public static void Run()
    {
        int thread = Environment.CurrentManagedThreadId;
        int ticks = 0;
        bool wrongThread = false;
        using var timer = new TrackingUpdateTimer();
        timer.Tick += (_, _) =>
        {
            wrongThread |= Environment.CurrentManagedThreadId != thread;
            ticks++;
        };
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        bool PumpUntil(Func<bool> condition, int timeoutMs = 3000)
        {
            long deadline = Environment.TickCount64 + timeoutMs;
            while (Environment.TickCount64 < deadline)
            {
                Application.DoEvents();
                if (condition()) return true;
                Thread.Sleep(5);
            }
            return false;
        }

        timer.Start();
        Check(PumpUntil(() => ticks >= 2) && !wrongThread,
            "Tracking timer did not tick on the WinForms UI thread");
        timer.Stop();
        int stoppedTicks = ticks;
        Check(!PumpUntil(() => ticks != stoppedTicks, 150),
            "Tracking timer kept ticking after it stopped");
        timer.Interval = 5;
        timer.Start();
        Check(PumpUntil(() => ticks > stoppedTicks),
            "Tracking timer did not resume after its interval changed");
        timer.Dispose();
        int disposedTicks = ticks;
        Check(!PumpUntil(() => ticks != disposedTicks, 150),
            "Disposed tracking timer kept ticking");
        try { timer.Start(); throw new Exception("Disposed tracking timer restarted"); }
        catch (ObjectDisposedException) { }
        Console.WriteLine("PASS: tracking timer runs on the UI thread and stops safely");
    }
}
