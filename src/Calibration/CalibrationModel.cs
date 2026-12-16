using System.Text.Json;

namespace EyeTrackerMouse;

internal readonly record struct CalibrationSample(PointF Gaze, PointF Click);

internal sealed class CalibrationModel
{
    public int Version { get; set; } = 1;
    public string ScreenDevice { get; set; } = "";
    public Rectangle ScreenBounds { get; set; }
    public Rectangle VirtualScreenBounds { get; set; }
    public double[] OffsetX { get; set; } = [];
    public double[] OffsetY { get; set; } = [];
    public double RootMeanSquareError { get; set; }

    public void Validate()
    {
        if (Version != 1 || string.IsNullOrWhiteSpace(ScreenDevice) ||
            ScreenBounds.Width <= 0 || ScreenBounds.Height <= 0 ||
            VirtualScreenBounds.Width <= 0 || VirtualScreenBounds.Height <= 0 ||
            !VirtualScreenBounds.Contains(ScreenBounds) ||
            OffsetX == null || OffsetY == null || OffsetX.Length != 6 || OffsetY.Length != 6 ||
            OffsetX.Any(value => !double.IsFinite(value)) || OffsetY.Any(value => !double.IsFinite(value)) ||
            !double.IsFinite(RootMeanSquareError) || RootMeanSquareError < 0)
            throw new InvalidDataException("Invalid calibration data.");
    }

    public bool MatchesScreen(string device, Rectangle bounds, Rectangle virtualBounds) =>
        string.Equals(ScreenDevice, device, StringComparison.OrdinalIgnoreCase) &&
        ScreenBounds == bounds && VirtualScreenBounds == virtualBounds;

    public PointF Correct(PointF gaze, int strengthX = 100, int strengthY = 100)
    {
        if (strengthX < 0 || strengthX > 100) throw new ArgumentOutOfRangeException(nameof(strengthX));
        if (strengthY < 0 || strengthY > 100) throw new ArgumentOutOfRangeException(nameof(strengthY));
        if (!ScreenBounds.Contains(Point.Round(gaze))) return gaze;
        double[] features = Features(gaze, ScreenBounds);
        double x = strengthX == 0 ? gaze.X : gaze.X + Dot(features, OffsetX) * (strengthX / 100.0);
        double y = strengthY == 0 ? gaze.Y : gaze.Y + Dot(features, OffsetY) * (strengthY / 100.0);
        if (!double.IsFinite(x) || !double.IsFinite(y))
            throw new InvalidDataException("Calibration produced invalid coordinates.");
        return new PointF(
            (float)(strengthX == 0 ? x : Math.Clamp(x, ScreenBounds.Left, ScreenBounds.Right - 1)),
            (float)(strengthY == 0 ? y : Math.Clamp(y, ScreenBounds.Top, ScreenBounds.Bottom - 1)));
    }

    public static CalibrationModel Fit(IReadOnlyList<CalibrationSample> samples, string device, Rectangle bounds, Rectangle virtualBounds)
    {
        if (samples.Count != 25 || bounds.Width <= 0 || bounds.Height <= 0)
            throw new InvalidDataException("Calibration requires 25 samples and valid screen bounds.");

        int count = samples.Count;
        var columns = new double[6][];
        for (int j = 0; j < columns.Length; j++) columns[j] = new double[count];
        var targetX = new double[count];
        var targetY = new double[count];
        for (int i = 0; i < count; i++)
        {
            var sample = samples[i];
            if (!float.IsFinite(sample.Gaze.X) || !float.IsFinite(sample.Gaze.Y) ||
                !float.IsFinite(sample.Click.X) || !float.IsFinite(sample.Click.Y) ||
                !bounds.Contains(Point.Round(sample.Click)))
                throw new InvalidDataException("Calibration contains an invalid sample.");
            double[] features = Features(sample.Gaze, bounds);
            for (int j = 0; j < columns.Length; j++) columns[j][i] = features[j];
            targetX[i] = sample.Click.X - sample.Gaze.X;
            targetY[i] = sample.Click.Y - sample.Gaze.Y;
        }

        // Modified Gram-Schmidt QR avoids solving the less stable normal equations.
        var r = new double[6, 6];
        for (int j = 0; j < 6; j++)
        {
            double norm = Math.Sqrt(Dot(columns[j], columns[j]));
            if (!double.IsFinite(norm) || norm < 1e-8)
                throw new InvalidDataException("Calibration points do not provide enough distinct gaze positions. Please retry.");
            r[j, j] = norm;
            for (int i = 0; i < count; i++) columns[j][i] /= norm;
            for (int k = j + 1; k < 6; k++)
            {
                r[j, k] = Dot(columns[j], columns[k]);
                for (int i = 0; i < count; i++) columns[k][i] -= r[j, k] * columns[j][i];
            }
        }
        double[] xCoefficients = Solve(columns, r, targetX);
        double[] yCoefficients = Solve(columns, r, targetY);
        double sumSquared = 0;
        foreach (var sample in samples)
        {
            double[] features = Features(sample.Gaze, bounds);
            double dx = sample.Gaze.X + Dot(features, xCoefficients) - sample.Click.X;
            double dy = sample.Gaze.Y + Dot(features, yCoefficients) - sample.Click.Y;
            sumSquared += dx * dx + dy * dy;
        }
        var model = new CalibrationModel
        {
            ScreenDevice = device, ScreenBounds = bounds, VirtualScreenBounds = virtualBounds,
            OffsetX = xCoefficients, OffsetY = yCoefficients,
            RootMeanSquareError = Math.Sqrt(sumSquared / count)
        };
        model.Validate();
        return model;
    }

    private static double[] Features(PointF gaze, Rectangle bounds)
    {
        double x = 2.0 * (gaze.X - bounds.Left) / bounds.Width - 1;
        double y = 2.0 * (gaze.Y - bounds.Top) / bounds.Height - 1;
        return [1, x, y, x * x, x * y, y * y];
    }

    private static double Dot(double[] left, double[] right)
    {
        double sum = 0;
        for (int i = 0; i < left.Length; i++) sum += left[i] * right[i];
        return sum;
    }

    private static double[] Solve(double[][] q, double[,] r, double[] target)
    {
        var result = new double[6];
        for (int j = 5; j >= 0; j--)
        {
            double value = Dot(q[j], target);
            for (int k = j + 1; k < 6; k++) value -= r[j, k] * result[k];
            result[j] = value / r[j, j];
        }
        return result;
    }
}

internal static class CalibrationStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    public static string StartupPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EyeTrackerMouse", "calibration.json");

    public static CalibrationModel Load(string path)
    {
        var model = JsonSerializer.Deserialize<CalibrationModel>(File.ReadAllText(path), Options)
            ?? throw new InvalidDataException("The calibration file is empty.");
        model.Validate();
        return model;
    }

    public static void Save(string path, CalibrationModel model)
    {
        model.Validate();
        SaveText(path, JsonSerializer.Serialize(model, Options));
    }

    public static void SaveText(string path, string content)
    {
        string fullPath = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(fullPath) ?? throw new InvalidDataException("Calibration path has no parent directory.");
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, $".{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, content);
            File.Move(temporary, fullPath, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}

internal sealed class CalibrationSampleWindow
{
    internal const int RequiredSamples = 3;
    internal const long RecentWindowMilliseconds = 250;

    private readonly Queue<(long Time, PointF Point)> samples = new();
    public void Add(long time, PointF point)
    {
        samples.Enqueue((time, point));
        Trim(time);
    }

    public bool TryAverage(long time, out PointF point)
    {
        Trim(time);
        if (samples.Count < RequiredSamples)
        {
            point = default;
            return false;
        }
        point = new PointF((float)samples.Average(sample => (double)sample.Point.X),
            (float)samples.Average(sample => (double)sample.Point.Y));
        return true;
    }

    public void Clear() => samples.Clear();
    private void Trim(long time)
    {
        while (samples.Count > 0 &&
               (time - samples.Peek().Time > RecentWindowMilliseconds || time < samples.Peek().Time))
            samples.Dequeue();
    }
}
