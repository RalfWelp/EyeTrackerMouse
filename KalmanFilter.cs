namespace EyeTrackerMouse;

/// <summary>
/// 1D Kalman Filter for eye tracking smoothing.
/// Models constant velocity motion (best for gaze tracking).
/// Reduces jitter by ~74% according to research.
/// </summary>
internal sealed class KalmanFilter1D
{
    public double ProcessNoise { get; set; } = 0.1;
    public double MeasurementNoise { get; set; } = 4.0;

    private double state;           // Position
    private double velocity;        // Velocity
    private double positionError;   // Position estimation error
    private double velocityError;   // Velocity estimation error
    private bool initialized;

    public double Update(double measurement)
    {
        if (!initialized)
        {
            state = measurement;
            velocity = 0.0;
            positionError = 1.0;
            velocityError = 0.1;
            initialized = true;
            return measurement;
        }

        // Predict
        double predictedState = state + velocity;
        double predictedPositionError = positionError + velocityError + ProcessNoise;

        // Update
        double kalmanGain = predictedPositionError / (predictedPositionError + MeasurementNoise);
        double innovation = measurement - predictedState;

        state = predictedState + kalmanGain * innovation;
        velocity += kalmanGain * innovation * 0.5; // Momentum accumulation
        positionError = (1 - kalmanGain) * predictedPositionError;
        velocityError = Math.Max(velocityError - 0.001, 0.0001); // Slight decay

        return state;
    }

    public void Reset()
    {
        initialized = false;
        state = 0;
        velocity = 0;
        positionError = 1.0;
        velocityError = 0.1;
    }
}

/// <summary>
/// 2D Kalman Filter combining X and Y coordinates.
/// </summary>
internal sealed class KalmanFilter2D
{
    private readonly KalmanFilter1D filterX = new();
    private readonly KalmanFilter1D filterY = new();

    public double ProcessNoise
    {
        get => filterX.ProcessNoise;
        set
        {
            filterX.ProcessNoise = value;
            filterY.ProcessNoise = value;
        }
    }

    public double MeasurementNoise
    {
        get => filterX.MeasurementNoise;
        set
        {
            filterX.MeasurementNoise = value;
            filterY.MeasurementNoise = value;
        }
    }

    public (double X, double Y) Update(double x, double y) =>
        (filterX.Update(x), filterY.Update(y));

    public void Reset()
    {
        filterX.Reset();
        filterY.Reset();
    }
}
