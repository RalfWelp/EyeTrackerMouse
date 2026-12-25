namespace EyeTrackerMouse.Targeting;

/// <summary>
/// Gaze binding for moving targets (docs/ROADMAP.md, section 3.6, "Verweilen statt
/// Fixation"). Each observation names the candidate nearest to the gaze at that moment
/// (or none). A target is bound when it was nearest in at least <c>share</c> of the
/// observations of the last <c>window</c> and for at least that share of its duration, whether the gaze rests or follows the target;
/// a fixation is not required. Switching needs that same majority (hysteresis), and the
/// bound target is released after <c>release</c> without being nearest, or at once when
/// it disappears.
/// </summary>
internal sealed class GazeDwell
{
    public static readonly TimeSpan DefaultWindow = TimeSpan.FromMilliseconds(150);
    public static readonly TimeSpan DefaultRelease = TimeSpan.FromMilliseconds(300);
    public const double DefaultShare = 0.6;

    private readonly long window;
    private readonly long release;
    private readonly double share;
    private readonly Queue<(long Ticks, string? Id)> observations = new();
    private long boundLastNearest;

    public GazeDwell(long ticksPerSecond) : this(DefaultWindow, DefaultShare, DefaultRelease, ticksPerSecond) { }

    public GazeDwell(TimeSpan window, double share, TimeSpan release, long ticksPerSecond)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(ticksPerSecond, 0);
        if (window <= TimeSpan.Zero || release < TimeSpan.Zero || !(share > 0.5 && share <= 1))
            throw new ArgumentOutOfRangeException(nameof(window), "Window must be positive, release not negative, share in (0.5, 1].");
        this.window = (long)(window.TotalSeconds * ticksPerSecond);
        this.release = (long)(release.TotalSeconds * ticksPerSecond);
        this.share = share;
    }

    public string? Bound { get; private set; }

    /// <summary>Adds one observation; <paramref name="present"/> tells whether a target still exists.</summary>
    public string? Update(long nowTicks, string? nearestId, Func<string, bool> present)
    {
        observations.Enqueue((nowTicks, nearestId));
        while (observations.Count > 0 && nowTicks - observations.Peek().Ticks > window)
            observations.Dequeue();

        if (Bound != null && !present(Bound)) Bound = null;
        if (Bound != null && nearestId == Bound) boundLastNearest = nowTicks;
        if (Bound != null && nowTicks - boundLastNearest > release) Bound = null;

        var best = observations.Where(entry => entry.Id != null)
            .GroupBy(entry => entry.Id!, StringComparer.Ordinal)
            .Select(group => (Id: group.Key, Count: group.Count(), First: group.Min(entry => entry.Ticks)))
            .OrderByDescending(entry => entry.Count)
            .ThenBy(entry => entry.Id == Bound ? 0 : 1)
            .FirstOrDefault();
        // A majority of the window, held for at least that share of the window's duration
        // (so a single observation right after a reset does not bind).
        if (best.Id != null && best.Id != Bound && best.Count >= share * observations.Count &&
            nowTicks - best.First >= share * window && present(best.Id))
        {
            Bound = best.Id;
            boundLastNearest = nowTicks;
        }
        return Bound;
    }

    public void Reset()
    {
        observations.Clear();
        Bound = null;
        boundLastNearest = 0;
    }
}
