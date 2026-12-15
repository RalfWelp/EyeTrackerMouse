namespace EyeTrackerMouse;

internal enum CursorEnableResult { Enabled, Blocked, NoFreshGaze }

internal sealed class CursorControlState(Action resetFilter, Func<bool> releaseClick, Func<long> timestamp)
{
    private readonly TrackingRecovery recovery = new();

    public bool Enabled { get; private set; }
    public bool WaitingForResume => recovery.Waiting;

    public CursorEnableResult TryEnable(bool hotkeyRegistered, bool settingsOpen, bool recordingGame,
        bool recordingStarting, bool selectionRequested, bool freshGaze)
    {
        if (Enabled || recovery.Waiting || !hotkeyRegistered || settingsOpen || recordingGame || recordingStarting || selectionRequested)
            return CursorEnableResult.Blocked;
        if (!freshGaze) return CursorEnableResult.NoFreshGaze;
        Enable();
        return CursorEnableResult.Enabled;
    }

    private void Enable()
    {
        Enabled = true;
        resetFilter();
    }

    public bool Pause()
    {
        Enabled = false;
        recovery.Cancel();
        resetFilter();
        return releaseClick();
    }

    public bool StartRecovery()
    {
        Enabled = false;
        resetFilter();
        if (!releaseClick()) return false;
        recovery.Start(timestamp());
        return true;
    }

    public bool Resume(long now, int maximumMs)
    {
        bool resume = recovery.CanResume(now, maximumMs);
        recovery.Cancel();
        if (resume) Enable();
        return resume;
    }

    public bool RecoveryExpired(long now, int maximumMs) => recovery.Expired(now, maximumMs);
}
