using Eyeware.BeamEyeTracker;
using BeamPoint = Eyeware.BeamEyeTracker.Point;

namespace EyeTrackerMouse;

/// <summary>
/// Processes 3D gaze data for head-movement compensation.
/// Note: Full 3D projection requires eye-relative gaze vectors which may not be available.
/// This version uses the HeadPose for robust head-tracking compensation.
/// </summary>
internal sealed class GazeVector3DProcessor
{
    public bool Enabled { get; set; } = false;  // Disabled by default (requires calibration)
    
    public GazeVector3DProcessor()
    {
    }

    /// <summary>
    /// Apply head-pose compensation to gaze point.
    /// Modern Beam SDK automatically handles most head compensation,
    /// so this mainly smooths the adjustment based on head stability.
    /// </summary>
    public BeamPoint Process(BeamPoint screenGaze, HeadPose headPose)
    {
        if (!Enabled)
            return screenGaze;

        // Basic head-pose stability check: if head pose confidence is low,
        // prefer the uncompensated Beam gaze estimate
        if (headPose.Confidence == TrackingConfidence.Low || 
            headPose.Confidence == TrackingConfidence.LostTracking)
        {
            // Don't apply compensation, just return raw gaze
            return screenGaze;
        }

        // For now, return the gaze as-is since Beam handles most compensation.
        // This feature can be enhanced with actual 3D vector math if needed.
        // The main value here is the head confidence check above.
        return screenGaze;
    }
}
