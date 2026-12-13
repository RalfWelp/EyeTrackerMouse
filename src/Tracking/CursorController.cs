using Eyeware.BeamEyeTracker;
using BeamPoint = Eyeware.BeamEyeTracker.Point;

namespace EyeTrackerMouse;

internal sealed class CursorController
{
    // Legacy exponential filter (for comparison)
    public double Smoothing { get; set; } = 0.35;

    // New advanced filtering pipeline
    public KalmanFilter2D? KalmanFilter { get; set; }
    public VelocityDeadZone? DeadZone { get; set; }
    public AdaptiveFilterConfig? AdaptiveConfig { get; set; }

    // Feature toggles
    public bool UseKalman { get; set; } = true;
    public bool UseAdaptiveSmoothing { get; set; } = true;
    public bool UseVelocityDeadZone { get; set; } = true;
    public double KalmanProcessNoise { get; set; } = 0.1;
    public double KalmanMeasurementNoise { get; set; } = 4.0;

    private double filteredX;
    private double filteredY;
    private bool filterInitialized;

    public CursorController()
    {
        KalmanFilter = new KalmanFilter2D();
        DeadZone = new VelocityDeadZone();
        AdaptiveConfig = new AdaptiveFilterConfig();
    }

    public bool Move(BeamPoint point, TrackingConfidence confidence, out int error)
    {
        error = 0;

        // Apply velocity dead-zone first
        if (UseVelocityDeadZone && DeadZone != null)
        {
            var (deadzonedPoint, _) = DeadZone.Process(point, Environment.TickCount64);
            point = deadzonedPoint;
        }

        double resultX, resultY;

        if (UseKalman && KalmanFilter != null)
        {
            // Adaptive Kalman based on confidence
            if (UseAdaptiveSmoothing && AdaptiveConfig != null)
            {
                var (_, procNoise, measNoise) = AdaptiveConfig.GetConfig(confidence);
                KalmanFilter.ProcessNoise = procNoise;
                KalmanFilter.MeasurementNoise = measNoise;
            }
            else
            {
                KalmanFilter.ProcessNoise = KalmanProcessNoise;
                KalmanFilter.MeasurementNoise = KalmanMeasurementNoise;
            }

            var (kx, ky) = KalmanFilter.Update(point.X, point.Y);
            resultX = kx;
            resultY = ky;
        }
        else if (!filterInitialized)
        {
            // Legacy exponential filter
            filteredX = point.X;
            filteredY = point.Y;
            filterInitialized = true;
            resultX = filteredX;
            resultY = filteredY;
        }
        else
        {
            filteredX += Smoothing * (point.X - filteredX);
            filteredY += Smoothing * (point.Y - filteredY);
            resultX = filteredX;
            resultY = filteredY;
        }

        return WindowsInput.SetCursorPosition(
            (int)Math.Round(resultX), (int)Math.Round(resultY), out error);
    }

    public void ApplySettings(AppSettings settings)
    {
        Smoothing = (double)settings.Smoothing;
        UseKalman = settings.UseKalman;
        UseAdaptiveSmoothing = settings.UseAdaptiveSmoothing;
        UseVelocityDeadZone = settings.UseVelocityDeadZone;
        KalmanProcessNoise = (double)settings.KalmanProcessNoise;
        KalmanMeasurementNoise = (double)settings.KalmanMeasurementNoise;
        if (AdaptiveConfig != null)
        {
            AdaptiveConfig.ProcessNoiseLow = (double)settings.AdaptiveProcessNoiseLow;
            AdaptiveConfig.ProcessNoiseMedium = (double)settings.AdaptiveProcessNoiseMedium;
            AdaptiveConfig.ProcessNoiseHigh = (double)settings.AdaptiveProcessNoiseHigh;
            AdaptiveConfig.MeasurementNoiseLow = (double)settings.AdaptiveMeasurementNoiseLow;
            AdaptiveConfig.MeasurementNoiseMedium = (double)settings.AdaptiveMeasurementNoiseMedium;
            AdaptiveConfig.MeasurementNoiseHigh = (double)settings.AdaptiveMeasurementNoiseHigh;
        }
        if (DeadZone != null)
        {
            DeadZone.StationaryThreshold = (double)settings.DeadZoneThreshold;
            DeadZone.FreezeStrength = (double)settings.DeadZoneFreezeStrength;
        }
        Reset();
    }

    public void Reset()
    {
        filterInitialized = false;
        KalmanFilter?.Reset();
        DeadZone?.Reset();
    }
}
