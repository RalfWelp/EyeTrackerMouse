using EyeTrackerMouse;
using Eyeware.BeamEyeTracker;
using System.Drawing;
using PointF = System.Drawing.PointF;

internal static class TrackingGazeDisplayStateTests
{
    public static void Run()
    {
        long now = 1000;
        int timeout = 500;
        bool connected = true;
        var freshness = new TrackingFreshness(-1);
        var display = new TrackingGazeDisplayState(freshness, () => now, () => connected, () => timeout);
        var sample = new StatusGazeSample(new PointF(10, 20), new PointF(11, 19),
            TrackingConfidence.High, new Rectangle(-100, 0, 200, 100));
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }

        Check(display.Set(sample) && display.Current == null, "A sample without fresh tracking must be hidden");
        freshness.Observe(1, now);
        Check(display.Current == sample && !display.Set(sample with { }),
            "Fresh gaze should be visible without treating equal samples as changed");
        var corrected = sample with { Corrected = new PointF(12, 19) };
        Check(display.Set(corrected) && display.Current == corrected, "Changed gaze should replace the displayed sample");
        connected = false;
        Check(display.Current == null, "Disconnected or faulted tracking must hide gaze");
        connected = true;
        now = 1500;
        Check(display.Current == corrected, "Gaze should remain fresh at the timeout boundary");
        now++;
        Check(display.Current == null, "Gaze should be hidden after the timeout");
        timeout = 501;
        Check(display.Current == corrected, "Updated timeout should be used when reading gaze");
        freshness.Invalidate();
        Check(display.Current == null, "Invalidated tracking must hide gaze");
        freshness.Observe(2, now);
        display.Clear();
        Check(display.Current == null && display.Set(sample) && display.Current == sample,
            "Clearing gaze must discard the previous sample without resetting tracking freshness");
    }
}
