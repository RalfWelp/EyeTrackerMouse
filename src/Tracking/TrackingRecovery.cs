namespace EyeTrackerMouse;

internal sealed class TrackingRecovery
{
    private long? lostAt;
    public bool Waiting => lostAt.HasValue;

    public void Start(long now) => lostAt ??= now;
    public bool CanResume(long now, int maximumMs) => lostAt.HasValue && now - lostAt.Value <= maximumMs;
    public bool Expired(long now, int maximumMs) => lostAt.HasValue && now - lostAt.Value > maximumMs;
    public void Cancel() => lostAt = null;
}
