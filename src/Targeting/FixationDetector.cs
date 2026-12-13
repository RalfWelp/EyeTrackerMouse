namespace EyeTrackerMouse.Targeting;

internal enum FixationConfidence
{
    LostTracking,
    Low,
    Medium,
    High
}

internal readonly record struct FixationInput(long Ticks, double X, double Y, FixationConfidence Confidence);

internal readonly record struct Fixation(
    long StartTicks,
    long EndTicks,
    double CenterX,
    double CenterY,
    double DispersionPixels,
    int SampleCount);

internal sealed class FixationDetector
{
    private readonly double minimumDurationTicks;
    private readonly double maximumGapTicks;
    private readonly double maximumDispersion;
    private readonly List<FixationInput> pending = [];
    private FixationInput? lastInput;
    private bool established;
    private long startTicks;
    private long endTicks;
    private int count;
    private double sumX;
    private double sumY;
    private double minX;
    private double maxX;
    private double minY;
    private double maxY;

    public FixationDetector(long ticksPerSecond, double minimumDurationMs = 100,
        double maximumDispersionPixels = 40, double maximumGapMs = 100)
    {
        if (ticksPerSecond <= 0) throw new ArgumentOutOfRangeException(nameof(ticksPerSecond));
        if (!double.IsFinite(minimumDurationMs) || minimumDurationMs <= 0)
            throw new ArgumentOutOfRangeException(nameof(minimumDurationMs));
        if (!double.IsFinite(maximumDispersionPixels) || maximumDispersionPixels < 0)
            throw new ArgumentOutOfRangeException(nameof(maximumDispersionPixels));
        if (!double.IsFinite(maximumGapMs) || maximumGapMs <= 0)
            throw new ArgumentOutOfRangeException(nameof(maximumGapMs));
        minimumDurationTicks = minimumDurationMs * ticksPerSecond / 1000.0;
        maximumGapTicks = maximumGapMs * ticksPerSecond / 1000.0;
        maximumDispersion = maximumDispersionPixels;
    }

    public Fixation? Add(FixationInput input)
    {
        if (input.Ticks < 0 || !double.IsFinite(input.X) || !double.IsFinite(input.Y) ||
            !Enum.IsDefined(input.Confidence))
            throw new ArgumentException("Invalid fixation sample.", nameof(input));
        if (lastInput is FixationInput previous && input.Ticks < previous.Ticks)
            throw new ArgumentException("Fixation samples must be in timestamp order.", nameof(input));

        Fixation? completed = null;
        if (lastInput is FixationInput last && input.Ticks - last.Ticks > maximumGapTicks)
            completed = EndWindow();
        lastInput = input;

        if (input.Confidence is FixationConfidence.Low or FixationConfidence.LostTracking)
            return EndWindow() ?? completed;

        if (established)
        {
            double dispersion = Math.Max(maxX, input.X) - Math.Min(minX, input.X) +
                                Math.Max(maxY, input.Y) - Math.Min(minY, input.Y);
            if (dispersion > maximumDispersion)
                completed = EndWindow();
            else
            {
                AddToAggregate(input);
                return completed;
            }
        }

        pending.Add(input);
        while (pending.Count > 1 && PendingDispersion() > maximumDispersion)
            pending.RemoveAt(0);
        if (pending.Count > 1 && pending[^1].Ticks - pending[0].Ticks >= minimumDurationTicks)
        {
            foreach (FixationInput sample in pending) AddToAggregate(sample);
            pending.Clear();
            established = true;
        }
        return completed;
    }

    public Fixation? Complete()
    {
        Fixation? result = EndWindow();
        lastInput = null;
        return result;
    }

    public Fixation? Current =>
        established ? new Fixation(startTicks, endTicks, sumX / count, sumY / count,
            maxX - minX + maxY - minY, count) : null;

    private double PendingDispersion()
    {
        double lowX = pending[0].X, highX = lowX, lowY = pending[0].Y, highY = lowY;
        foreach (FixationInput sample in pending)
        {
            lowX = Math.Min(lowX, sample.X);
            highX = Math.Max(highX, sample.X);
            lowY = Math.Min(lowY, sample.Y);
            highY = Math.Max(highY, sample.Y);
        }
        return highX - lowX + highY - lowY;
    }

    private void AddToAggregate(FixationInput sample)
    {
        if (count == 0)
        {
            startTicks = sample.Ticks;
            minX = maxX = sample.X;
            minY = maxY = sample.Y;
        }
        endTicks = sample.Ticks;
        count++;
        sumX += sample.X;
        sumY += sample.Y;
        minX = Math.Min(minX, sample.X);
        maxX = Math.Max(maxX, sample.X);
        minY = Math.Min(minY, sample.Y);
        maxY = Math.Max(maxY, sample.Y);
    }

    private Fixation? EndWindow()
    {
        Fixation? result = established
            ? new Fixation(startTicks, endTicks, sumX / count, sumY / count,
                maxX - minX + maxY - minY, count)
            : null;
        established = false;
        pending.Clear();
        count = 0;
        sumX = sumY = 0;
        return result;
    }
}
