namespace EyeTrackerMouse;

// Timing of the debug overlay, summarised per second: how often it painted, how old the
// game data was when painted (receipt to paint), and how long a paint took.
internal readonly record struct OverlayTimingSummary(int Paints, double AgeMeanMs, double AgeMaxMs,
    double PaintMeanMs, double PaintMaxMs)
{
    public string Label() => string.Create(System.Globalization.CultureInfo.InvariantCulture,
        $"overlay {Paints}/s | data age {AgeMeanMs:0} ms (max {AgeMaxMs:0}) | paint {PaintMeanMs:0.0} ms (max {PaintMaxMs:0.0})");
}

internal sealed class OverlayTiming(long ticksPerSecond)
{
    private long windowStart = long.MinValue;
    private int paints;
    private double ageSum, ageMax, paintSum, paintMax;

    public OverlayTimingSummary? Last { get; private set; }

    public void Add(long nowTicks, long dataTicks, long paintTicks)
    {
        if (windowStart == long.MinValue) windowStart = nowTicks;
        else if (nowTicks - windowStart >= ticksPerSecond)
        {
            Last = paints == 0 ? null : new OverlayTimingSummary(paints, ageSum / paints, ageMax,
                paintSum / paints, paintMax);
            windowStart = nowTicks;
            paints = 0;
            ageSum = ageMax = paintSum = paintMax = 0;
        }
        double age = Math.Max(0, nowTicks - dataTicks) * 1000.0 / ticksPerSecond;
        double paint = Math.Max(0, paintTicks) * 1000.0 / ticksPerSecond;
        paints++;
        ageSum += age;
        ageMax = Math.Max(ageMax, age);
        paintSum += paint;
        paintMax = Math.Max(paintMax, paint);
    }
}
