namespace EyeTrackerMouse;

internal enum TrackingSampleStatus { New, Unchanged, Stale, NotReceiving, Lost }
internal readonly record struct TrackingSampleResult(TrackingSampleStatus Status, bool WasFresh = false);

internal sealed class TrackingFreshness
{
    private readonly double emptyTimestamp;
    private double lastTimestamp;
    private bool hasSample;

    public TrackingFreshness(double emptyTimestamp)
    {
        this.emptyTimestamp = emptyTimestamp;
        lastTimestamp = emptyTimestamp;
    }

    public long LastSampleAt { get; private set; }

    public bool Observe(double timestamp, long now)
    {
        if (timestamp == lastTimestamp) return false;
        lastTimestamp = timestamp;
        LastSampleAt = now;
        hasSample = true;
        return true;
    }

    public bool IsFresh(long now, int timeoutMs) => hasSample && now - LastSampleAt <= timeoutMs;

    public TrackingSampleResult Inspect(double timestamp, bool valid, bool receiving, long now, int timeoutMs)
    {
        if (!valid)
        {
            Invalidate();
            return new(receiving ? TrackingSampleStatus.Lost : TrackingSampleStatus.NotReceiving);
        }

        bool wasFresh = IsFresh(now, timeoutMs);
        if (Observe(timestamp, now)) return new(TrackingSampleStatus.New, wasFresh);
        if (wasFresh) return new(TrackingSampleStatus.Unchanged);
        Invalidate();
        return new(TrackingSampleStatus.Stale);
    }

    public void Invalidate() => hasSample = false;

    public void Reset()
    {
        lastTimestamp = emptyTimestamp;
        Invalidate();
    }
}
