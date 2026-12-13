using BeamPoint = Eyeware.BeamEyeTracker.Point;

namespace EyeTrackerMouse;

/// <summary>
/// Detects when gaze is stationary and reduces drift.
/// Improves targeting accuracy by filtering micro-movements.
/// </summary>
internal sealed class VelocityDeadZone
{
    public bool Enabled { get; set; } = true;
    
    // Threshold in pixels/ms below which gaze is considered stationary
    public double StationaryThreshold { get; set; } = 0.5;
    
    // How much to freeze position when stationary (0-1)
    public double FreezeStrength { get; set; } = 0.3;
    
    private BeamPoint lastPoint;
    private long lastUpdateMs;
    private bool initialized;

    public (BeamPoint Point, double Velocity) Process(BeamPoint current, long currentTimeMs)
    {
        if (!initialized)
        {
            lastPoint = current;
            lastUpdateMs = currentTimeMs;
            initialized = true;
            return (current, 0);
        }

        long deltaMs = Math.Max(1, currentTimeMs - lastUpdateMs);
        double deltaX = current.X - lastPoint.X;
        double deltaY = current.Y - lastPoint.Y;

        // Velocity in pixels/ms
        double velocity = Math.Sqrt(deltaX * deltaX + deltaY * deltaY) / deltaMs;

        BeamPoint result = current;

        if (Enabled && velocity < StationaryThreshold)
        {
            // Gaze is stationary - freeze it in place to reduce drift
            result = new BeamPoint(
                (int)(lastPoint.X * FreezeStrength + current.X * (1 - FreezeStrength)),
                (int)(lastPoint.Y * FreezeStrength + current.Y * (1 - FreezeStrength))
            );
        }

        lastPoint = result;
        lastUpdateMs = currentTimeMs;

        return (result, velocity);
    }

    public void Reset()
    {
        initialized = false;
        lastPoint = new BeamPoint(0, 0);
        lastUpdateMs = 0;
    }
}
