namespace EyeTrackerMouse.Targeting;

/// <summary>
/// Line of sight of one target after the hold: <see cref="Visible"/> is what target
/// selection uses; <see cref="Held"/> marks a target that is only visible because of the
/// hold, <see cref="SinceSeenMs"/> how long it has been out of direct sight.
/// </summary>
internal readonly record struct HeldVisibility(bool Visible, bool Held, double SinceSeenMs);

/// <summary>
/// Bridges short line-of-sight gaps (stage D2): a target counts as visible at once, but as
/// hidden only after it has been out of sight for the whole hold time. Movement of the
/// player and the enemies often breaks the sight line for a few frames only; without the
/// hold, the target selection would drop and re-pick such targets. Not thread-safe; feed
/// it from one thread in frame order.
/// </summary>
internal sealed class VisibilityHold
{
    /// <summary>Start value; to be tuned from recordings.</summary>
    public static readonly TimeSpan DefaultHold = TimeSpan.FromMilliseconds(200);

    private readonly Dictionary<string, long> lastSeen = new(StringComparer.Ordinal);
    private readonly long holdTicks;
    private readonly long ticksPerSecond;

    /// <param name="hold">How long a target stays visible after its sight line broke.</param>
    /// <param name="ticksPerSecond">Clock of the ticks passed to Update (Stopwatch.Frequency).</param>
    public VisibilityHold(TimeSpan hold, long ticksPerSecond)
    {
        if (hold < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(hold));
        if (ticksPerSecond <= 0) throw new ArgumentOutOfRangeException(nameof(ticksPerSecond));
        this.ticksPerSecond = ticksPerSecond;
        holdTicks = (long)(hold.TotalSeconds * ticksPerSecond);
    }

    /// <summary>Targets that were visible within the hold time (for tests and diagnostics).</summary>
    public int Tracked => lastSeen.Count;

    /// <summary>
    /// Applies one frame: each target's direct line of sight at <paramref name="nowTicks"/>.
    /// Targets missing from the frame keep their last sighting until the hold runs out.
    /// </summary>
    public IReadOnlyDictionary<string, HeldVisibility> Update(
        IEnumerable<(string Id, bool Visible)> targets, long nowTicks)
    {
        var result = new Dictionary<string, HeldVisibility>(StringComparer.Ordinal);
        foreach ((string id, bool visible) in targets)
        {
            if (visible)
            {
                lastSeen[id] = nowTicks;
                result[id] = new HeldVisibility(true, false, 0);
            }
            else if (lastSeen.TryGetValue(id, out long seen) && nowTicks - seen <= holdTicks)
                result[id] = new HeldVisibility(true, true, (nowTicks - seen) * 1000.0 / ticksPerSecond);
            else
                result[id] = new HeldVisibility(false, false, 0);
        }
        // Forget targets whose hold has run out, so the table does not grow with every enemy.
        foreach (string id in lastSeen.Where(entry => nowTicks - entry.Value > holdTicks)
                     .Select(entry => entry.Key).ToArray())
            lastSeen.Remove(id);
        return result;
    }

    public void Reset() => lastSeen.Clear();
}
