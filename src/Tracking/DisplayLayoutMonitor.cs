using System.Drawing;

namespace EyeTrackerMouse;

internal enum DisplayLayoutCheck { NotDue, Unchanged, Changed }

internal sealed class DisplayLayoutMonitor(Func<long> timestamp, Func<Rectangle> virtualScreen, int intervalMs = 1000)
{
    private long nextCheck;

    public DisplayLayoutCheck Check(Rectangle trackingBounds)
    {
        long now = timestamp();
        if (now < nextCheck) return DisplayLayoutCheck.NotDue;
        nextCheck = now + intervalMs;
        return trackingBounds != virtualScreen() ? DisplayLayoutCheck.Changed : DisplayLayoutCheck.Unchanged;
    }
}
