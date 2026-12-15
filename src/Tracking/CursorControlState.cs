namespace EyeTrackerMouse;

internal enum CursorEnableResult { Enabled, Blocked, NoFreshGaze }
internal enum TrackingLossAction { AlreadyPaused, Paused, Waiting, Expired, ReleaseFailed }
internal readonly record struct TrackingLossResult(
    TrackingLossAction Action, bool ReleaseSucceeded = true, bool RecoveryStarted = false);
internal enum TrackingResumeAction { NotWaiting, Resumed, Expired }
internal readonly record struct TrackingResumeResult(TrackingResumeAction Action, bool ReleaseSucceeded = true);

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

    public TrackingLossResult OnTrackingLost(bool autoResume, int maximumMs)
    {
        bool started = false;
        if (Enabled && autoResume)
        {
            if (!StartRecovery()) return new(TrackingLossAction.ReleaseFailed, Pause());
            started = true;
        }
        else if (Enabled)
        {
            return new(TrackingLossAction.Paused, Pause());
        }

        if (WaitingForResume && RecoveryExpired(timestamp(), maximumMs))
            return new(TrackingLossAction.Expired, Pause(), started);
        if (WaitingForResume)
            return new(TrackingLossAction.Waiting, RecoveryStarted: started);
        return new(TrackingLossAction.AlreadyPaused);
    }

    public TrackingResumeResult OnFreshGaze(int maximumMs)
    {
        if (!WaitingForResume) return new(TrackingResumeAction.NotWaiting);
        if (Resume(timestamp(), maximumMs)) return new(TrackingResumeAction.Resumed);
        return new(TrackingResumeAction.Expired, Pause());
    }
}
