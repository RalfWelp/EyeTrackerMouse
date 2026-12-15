using System.Drawing;
using EyeTrackerMouse;

internal static class DisplayLayoutMonitorTests
{
    public static void Run()
    {
        long now = 1000;
        var screen = new Rectangle(0, 0, 1920, 1080);
        var monitor = new DisplayLayoutMonitor(() => now, () => screen, 1000);
        var bounds = new Rectangle(0, 0, 1920, 1080);
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }

        Check(monitor.Check(bounds) == DisplayLayoutCheck.Unchanged, "The first display check must run immediately");
        screen = new Rectangle(0, 0, 3840, 1080);
        now = 1999;
        Check(monitor.Check(bounds) == DisplayLayoutCheck.NotDue, "A layout change must wait for the next interval");
        now = 2000;
        Check(monitor.Check(bounds) == DisplayLayoutCheck.Changed, "A changed layout was not detected at the interval boundary");
        Check(monitor.Check(bounds) == DisplayLayoutCheck.NotDue, "A check must restart the interval");
        now = 3000;
        Check(monitor.Check(screen) == DisplayLayoutCheck.Unchanged, "A reconnected layout should compare to the new bounds");
        Console.WriteLine("PASS: display layout monitor checks on schedule");
    }
}
