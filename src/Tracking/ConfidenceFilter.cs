using Eyeware.BeamEyeTracker;

namespace EyeTrackerMouse;

/// <summary>
/// Filters and weights gaze data based on tracking confidence.
/// Important: Confidence describes tracking CONDITIONS, not accuracy!
/// </summary>
internal sealed class ConfidenceFilter
{
    public TrackingConfidence MinimumConfidence { get; set; } = TrackingConfidence.Medium;
    public bool RejectLowConfidence { get; set; } = false;

    public (bool IsValid, double Confidence) Evaluate(TrackingConfidence confidence)
    {
        bool valid = confidence != TrackingConfidence.LostTracking;

        if (RejectLowConfidence && valid && confidence == TrackingConfidence.Low)
            valid = false;

        double confidenceWeight = confidence switch
        {
            TrackingConfidence.High => 1.0,
            TrackingConfidence.Medium => 0.8,
            TrackingConfidence.Low => 0.5,
            TrackingConfidence.LostTracking => 0.0,
            _ => 0.0
        };

        return (valid, confidenceWeight);
    }

    public string GetStatus(TrackingConfidence confidence) => confidence switch
    {
        TrackingConfidence.High => "✓ Excellent tracking",
        TrackingConfidence.Medium => "○ Good tracking",
        TrackingConfidence.Low => "△ Degraded tracking",
        TrackingConfidence.LostTracking => "✗ No tracking",
        _ => "? Unknown"
    };
}
