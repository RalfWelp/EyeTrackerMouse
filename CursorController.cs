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
    public bool Use3DGazeVector { get; set; } = false;
    public bool UseConfidenceFiltering { get; set; } = true;

    // For tracking metrics
    public int SamplesProcessed { get; private set; }
    public double LastVelocity { get; private set; }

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
        SamplesProcessed++;
        error = 0;

        // Apply velocity dead-zone first
        if (UseVelocityDeadZone && DeadZone != null)
        {
            var (deadzonedPoint, velocity) = DeadZone.Process(point, Environment.TickCount64);
            LastVelocity = velocity;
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

    public void Reset()
    {
        filterInitialized = false;
        KalmanFilter?.Reset();
        DeadZone?.Reset();
        SamplesProcessed = 0;
        LastVelocity = 0;
    }

    public string GetPipelineDescription()
    {
        var features = new List<string>();
        if (UseKalman) features.Add("Kalman");
        if (UseVelocityDeadZone) features.Add("VelocityDeadZone");
        if (UseAdaptiveSmoothing) features.Add("AdaptiveSmoothing");
        if (Use3DGazeVector) features.Add("3DGazeVector");
        if (UseConfidenceFiltering) features.Add("ConfidenceFiltering");
        
        if (features.Count == 0)
            features.Add("Legacy");

        return string.Join(" + ", features);
    }
}
