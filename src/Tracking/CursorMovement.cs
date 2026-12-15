using Eyeware.BeamEyeTracker;
using BeamPoint = Eyeware.BeamEyeTracker.Point;
using PointF = System.Drawing.PointF;

namespace EyeTrackerMouse;

internal delegate bool MoveCursor(BeamPoint point, TrackingConfidence confidence, out int error);

internal sealed class CursorMovement(
    Func<bool> enabled, Func<bool> moveKeyDown, Action resetFilter, MoveCursor move)
{
    public bool Process(BeamPoint raw, PointF corrected, TrackingConfidence confidence, bool hold, out int error)
    {
        BeamPoint point = raw;
        if (corrected != new PointF(raw.X, raw.Y))
            point = new BeamPoint((int)Math.Round(corrected.X), (int)Math.Round(corrected.Y));

        if (enabled() && (!hold || moveKeyDown()))
            return move(point, confidence, out error);

        resetFilter();
        error = 0;
        return true;
    }
}
