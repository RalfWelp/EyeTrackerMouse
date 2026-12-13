using Eyeware.BeamEyeTracker;

namespace EyeTrackerMouse;

/// <summary>
/// Dynamically adjusts filter parameters based on tracking confidence.
/// Better confidence = trust signal more, smooth less.
/// Worse confidence = filter more noise.
/// </summary>
internal sealed class AdaptiveFilterConfig
{
    public double SmoothingLow { get; set; } = 0.65;    // LOW confidence: heavy smoothing
    public double SmoothingMedium { get; set; } = 0.45; // MEDIUM confidence: normal
    public double SmoothingHigh { get; set; } = 0.25;   // HIGH confidence: light smoothing

    public double ProcessNoiseLow { get; set; } = 0.3;
    public double ProcessNoiseMedium { get; set; } = 0.15;
    public double ProcessNoiseHigh { get; set; } = 0.08;

    public double MeasurementNoiseLow { get; set; } = 8.0;
    public double MeasurementNoiseMedium { get; set; } = 5.0;
    public double MeasurementNoiseHigh { get; set; } = 2.0;

    public (double Smoothing, double ProcessNoise, double MeasurementNoise) GetConfig(TrackingConfidence confidence)
    {
        return confidence switch
        {
            TrackingConfidence.High => (SmoothingHigh, ProcessNoiseHigh, MeasurementNoiseHigh),
            TrackingConfidence.Medium => (SmoothingMedium, ProcessNoiseMedium, MeasurementNoiseMedium),
            TrackingConfidence.Low => (SmoothingLow, ProcessNoiseLow, MeasurementNoiseLow),
            TrackingConfidence.LostTracking => (1.0, 1.0, 20.0),
            _ => (0.35, 0.1, 5.0)
        };
    }

    public string Describe(TrackingConfidence confidence)
    {
        var (smooth, pNoise, mNoise) = GetConfig(confidence);
        return $"Smoothing: {smooth:F2}, ProcNoise: {pNoise:F2}, MeasNoise: {mNoise:F2}";
    }
}
