using EyeTrackerMouse;
using Eyeware.BeamEyeTracker;
using BeamPoint = Eyeware.BeamEyeTracker.Point;
using PointF = System.Drawing.PointF;

internal static class CursorMovementTests
{
    public static void Run()
    {
        bool enabled = false, keyDown = false, moveSucceeds = true;
        int keyChecks = 0, resets = 0, moves = 0;
        BeamPoint movedPoint = default;
        TrackingConfidence movedConfidence = default;
        bool Move(BeamPoint point, TrackingConfidence confidence, out int error)
        {
            moves++;
            movedPoint = point;
            movedConfidence = confidence;
            error = moveSucceeds ? 0 : 123;
            return moveSucceeds;
        }
        var movement = new CursorMovement(() => enabled, () => { keyChecks++; return keyDown; },
            () => resets++, Move);
        var raw = new BeamPoint(10, 20);
        var corrected = new PointF(10.6f, 19.4f);
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }

        Check(movement.Process(raw, corrected, TrackingConfidence.High, true, out int error) &&
              error == 0 && resets == 1 && moves == 0 && keyChecks == 0,
            "Disabled cursor must reset the filter without checking the move key");
        enabled = true;
        Check(movement.Process(raw, corrected, TrackingConfidence.High, true, out error) &&
              resets == 2 && moves == 0 && keyChecks == 1,
            "Released hold key must reset the filter without moving");
        keyDown = true;
        Check(movement.Process(raw, corrected, TrackingConfidence.High, true, out error) &&
              resets == 2 && moves == 1 && keyChecks == 2 &&
              movedPoint.X == 11 && movedPoint.Y == 19 && movedConfidence == TrackingConfidence.High,
            "Held move key must move using the rounded corrected point and confidence");
        keyDown = false;
        Check(movement.Process(raw, new PointF(raw.X, raw.Y), TrackingConfidence.Low, false, out error) &&
              moves == 2 && keyChecks == 2 && movedPoint.X == raw.X && movedPoint.Y == raw.Y &&
              movedConfidence == TrackingConfidence.Low,
            "Continuous mode must move the original point without checking the move key");
        Check(movement.Process(raw, new PointF(-10.5f, 20.5f), TrackingConfidence.High, false, out error) &&
              movedPoint.X == -10 && movedPoint.Y == 20,
            "Corrected coordinates must retain midpoint rounding, including negative values");
        moveSucceeds = false;
        Check(!movement.Process(raw, corrected, TrackingConfidence.High, false, out error) &&
              error == 123 && resets == 2,
            "Movement failure and its error must be returned to the caller");
    }
}
