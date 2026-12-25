namespace EyeTrackerMouse.Targeting;

/// <summary>
/// Running gaze offset from player hits (stage D2). When the player hits an enemy, the
/// crosshair is on it and the gaze is very likely on it too, so the raw gaze minus the hit
/// enemy's aim point measures the tracker's current offset. The recordings show an offset of
/// 150–300 px that wanders within minutes; the median of the last hits follows it, and the
/// target selection subtracts it from the gaze. A hit is damage with an own shot shortly
/// before it (other damage comes from Bosco, team mates or freezing). Only past hits are used.
/// Not thread-safe; feed it from one thread in time order.
/// </summary>
internal sealed class HitOffset
{
    public const int DefaultHits = 10;
    public const int DefaultMinHits = 5;
    public static readonly TimeSpan ShotWindow = TimeSpan.FromMilliseconds(300);
    /// <summary>The gaze at a hit is the mean of this span before it (as in the selection).</summary>
    public static readonly TimeSpan GazeSpan = TimeSpan.FromMilliseconds(40);
    /// <summary>How long gaze samples are kept, so hits handled a little later still find their gaze.</summary>
    public static readonly TimeSpan GazeBuffer = TimeSpan.FromMilliseconds(250);

    private readonly long ticksPerSecond;
    private readonly int hits;
    private readonly int minHits;
    private readonly Queue<(long Ticks, double X, double Y)> gaze = new();
    private readonly Queue<(double X, double Y)> offsets = new();
    private long lastShot = long.MinValue;

    public HitOffset(long ticksPerSecond, int hits = DefaultHits, int minHits = DefaultMinHits)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(ticksPerSecond, 0);
        if (hits < 1 || minHits < 1 || minHits > hits)
            throw new ArgumentOutOfRangeException(nameof(hits), "Hits and minimum hits must be positive, the minimum not above the hits.");
        this.ticksPerSecond = ticksPerSecond;
        this.hits = hits;
        this.minHits = minHits;
    }

    /// <summary>Hits currently in the median.</summary>
    public int Count => offsets.Count;

    /// <summary>Offset to subtract from the raw gaze (gaze minus target), or null before enough hits.</summary>
    public (double X, double Y)? Offset
    {
        get
        {
            if (offsets.Count < minHits) return null;
            return (Median(offsets.Select(offset => offset.X)), Median(offsets.Select(offset => offset.Y)));
        }
    }

    /// <summary>A usable raw gaze sample (medium or high confidence).</summary>
    public void AddGaze(long ticks, double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y)) return;
        gaze.Enqueue((ticks, x, y));
        long keep = Ticks(GazeBuffer);
        while (gaze.Count > 0 && ticks - gaze.Peek().Ticks > keep) gaze.Dequeue();
    }

    public void Shot(long ticks) => lastShot = ticks;

    /// <summary>
    /// Damage to an enemy whose aim point is (<paramref name="aimX"/>, <paramref name="aimY"/>).
    /// Counts only after an own shot and with gaze at that moment; returns whether it counted.
    /// </summary>
    public bool Damage(long ticks, double aimX, double aimY)
    {
        if (lastShot == long.MinValue || ticks < lastShot || ticks - lastShot > Ticks(ShotWindow) ||
            !double.IsFinite(aimX) || !double.IsFinite(aimY)) return false;
        long span = Ticks(GazeSpan);
        var recent = gaze.Where(sample => sample.Ticks <= ticks && ticks - sample.Ticks <= span).ToArray();
        if (recent.Length == 0) return false;
        offsets.Enqueue((recent.Average(sample => sample.X) - aimX, recent.Average(sample => sample.Y) - aimY));
        while (offsets.Count > hits) offsets.Dequeue();
        return true;
    }

    public void Reset()
    {
        gaze.Clear();
        offsets.Clear();
        lastShot = long.MinValue;
    }

    private long Ticks(TimeSpan span) => (long)(span.TotalSeconds * ticksPerSecond);

    private static double Median(IEnumerable<double> values)
    {
        double[] sorted = values.Order().ToArray();
        int middle = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }
}
