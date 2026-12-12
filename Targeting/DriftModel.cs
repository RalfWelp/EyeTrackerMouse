namespace EyeTrackerMouse.Targeting;

internal enum DriftVariant
{
    SteadyStart,
    DriftCompass,
    DriftPilot,
    GazeMap,
    HeadCompass,
    SilentAlign
}

internal sealed class DriftModel
{
    private readonly DriftVariant variant;
    private readonly Rectangle bounds;
    private readonly double[] weightsX;
    private readonly double[] weightsY;
    private readonly double[,] covariance;
    private double offsetX;
    private double offsetY;
    private double variance = 2500;
    private double[]? referenceHead;

    public DriftModel(DriftVariant variant, Rectangle bounds)
    {
        if (!Enum.IsDefined(variant)) throw new ArgumentOutOfRangeException(nameof(variant));
        if (bounds.Width <= 0 || bounds.Height <= 0) throw new ArgumentException("Invalid screen bounds.", nameof(bounds));
        this.variant = variant;
        this.bounds = bounds;
        int size = variant == DriftVariant.HeadCompass ? 15 : 3;
        weightsX = new double[size];
        weightsY = new double[size];
        covariance = new double[size, size];
        for (int i = 0; i < size; i++) covariance[i, i] = 4;
    }

    public int Updates { get; private set; }

    public (double X, double Y) Predict(double x, double y, GazeHeadPoseSample? head)
    {
        if (variant == DriftVariant.SteadyStart) return (0, 0);
        if (variant is DriftVariant.DriftCompass or DriftVariant.DriftPilot or DriftVariant.SilentAlign)
            return (offsetX, offsetY);
        double[] features = Features(x, y, head);
        return (Math.Clamp(Dot(weightsX, features), -300, 300),
            Math.Clamp(Dot(weightsY, features), -300, 300));
    }

    public void Observe(double x, double y, double targetX, double targetY,
        double targetWidth, double targetHeight, GazeHeadPoseSample? head, double weight = 1)
    {
        if (variant == DriftVariant.SteadyStart) return;
        if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(targetX) ||
            !double.IsFinite(targetY) || !double.IsFinite(targetWidth) || !double.IsFinite(targetHeight) ||
            targetWidth <= 0 || targetHeight <= 0 || !double.IsFinite(weight) || weight <= 0 || weight > 1)
            throw new ArgumentException("Invalid drift observation.");
        if (variant == DriftVariant.HeadCompass && !TryHead(head, out _)) return;
        if (variant == DriftVariant.HeadCompass && referenceHead == null)
        {
            TryHead(head, out double[] values);
            referenceHead = values;
        }
        double[] features = Features(x, y, head);
        (double px, double py) = Predict(x, y, head);
        double residualX = targetX - x - px;
        double residualY = targetY - y - py;
        double magnitude = Math.Sqrt(residualX * residualX + residualY * residualY);
        double robust = magnitude > 200 ? 200 / magnitude : 1;
        double quality = weight * robust * Math.Clamp(1600 / (1600 + (targetWidth * targetWidth + targetHeight * targetHeight) / 16), 0.05, 1);
        if (variant == DriftVariant.DriftCompass || variant == DriftVariant.SilentAlign)
        {
            offsetX = Math.Clamp(offsetX + 0.25 * quality * residualX, -300, 300);
            offsetY = Math.Clamp(offsetY + 0.25 * quality * residualY, -300, 300);
        }
        else if (variant == DriftVariant.DriftPilot)
        {
            variance += 25;
            double gain = variance / (variance + 1600 / quality);
            offsetX = Math.Clamp(offsetX + gain * residualX, -300, 300);
            offsetY = Math.Clamp(offsetY + gain * residualY, -300, 300);
            variance *= 1 - gain;
        }
        else
        {
            int n = features.Length;
            var pTimesX = new double[n];
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++) pTimesX[i] += covariance[i, j] * features[j];
            double denominator = 0.995 / quality + Dot(features, pTimesX);
            if (!double.IsFinite(denominator) || denominator <= 0)
                throw new InvalidOperationException("Drift model covariance became invalid.");
            var gain = pTimesX.Select(value => value / denominator).ToArray();
            for (int i = 0; i < n; i++)
            {
                weightsX[i] = Math.Clamp(weightsX[i] + gain[i] * residualX, -300, 300);
                weightsY[i] = Math.Clamp(weightsY[i] + gain[i] * residualY, -300, 300);
                for (int j = 0; j < n; j++)
                    covariance[i, j] = (covariance[i, j] - gain[i] * pTimesX[j]) / 0.995;
            }
            double maximumDiagonal = 0;
            for (int i = 0; i < n; i++)
            {
                maximumDiagonal = Math.Max(maximumDiagonal, covariance[i, i]);
                for (int j = 0; j < i; j++)
                    covariance[i, j] = covariance[j, i] = (covariance[i, j] + covariance[j, i]) / 2;
            }
            if (maximumDiagonal > 100)
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < n; j++) covariance[i, j] *= 100 / maximumDiagonal;
        }
        Updates++;
    }

    private double[] Features(double x, double y, GazeHeadPoseSample? head)
    {
        var features = new double[weightsX.Length];
        features[0] = 1;
        features[1] = Math.Clamp(2 * (x - bounds.Left) / bounds.Width - 1, -2, 2);
        features[2] = Math.Clamp(2 * (y - bounds.Top) / bounds.Height - 1, -2, 2);
        if (features.Length > 3 && referenceHead != null && TryHead(head, out double[] values))
            for (int i = 0; i < values.Length; i++)
                features[i + 3] = Math.Clamp(values[i] - referenceHead[i], -1, 1);
        return features;
    }

    private static bool TryHead(GazeHeadPoseSample? head, out double[] values)
    {
        values = [];
        if (head == null || head.Confidence is not ("High" or "Medium") ||
            head.RotationFromHcsToWcs is not { Length: 9 } matrix ||
            !float.IsFinite(head.TranslationX) || !float.IsFinite(head.TranslationY) ||
            !float.IsFinite(head.TranslationZ) || matrix.Any(value => !float.IsFinite(value))) return false;
        values = [head.TranslationX, head.TranslationY, head.TranslationZ, .. matrix.Select(value => (double)value)];
        return true;
    }

    public static bool HasUsableHead(GazeHeadPoseSample? head) => TryHead(head, out _);

    private static double Dot(double[] a, double[] b)
    {
        double sum = 0;
        for (int i = 0; i < a.Length; i++) sum += a[i] * b[i];
        return sum;
    }
}
