using EyeTrackerMouse;

internal static class TrackingSafetyTransitionTests
{
    public static void Run()
    {
        long now = 1000;
        int releases = 0;
        var releaseResults = new Queue<bool>();
        var cursor = new CursorControlState(() => { }, () =>
        {
            releases++;
            return releaseResults.Count == 0 || releaseResults.Dequeue();
        }, () => now);
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        void Enable() => Check(cursor.TryEnable(true, false, false, false, false, true) == CursorEnableResult.Enabled,
            "Could not enable cursor for tracking safety test");

        Check(cursor.OnTrackingLost(true, 500).Action == TrackingLossAction.AlreadyPaused &&
              cursor.OnFreshGaze(500).Action == TrackingResumeAction.NotWaiting && releases == 0,
            "Tracking changes altered an already paused cursor");
        Enable();
        Check(cursor.OnTrackingLost(false, 500) is { Action: TrackingLossAction.Paused, ReleaseSucceeded: true } &&
              !cursor.Enabled && !cursor.WaitingForResume && releases == 1,
            "Tracking loss without recovery did not pause and release the cursor");
        Enable();
        Check(cursor.OnTrackingLost(true, 500) is { Action: TrackingLossAction.Waiting, RecoveryStarted: true } &&
              !cursor.Enabled && cursor.WaitingForResume && releases == 2,
            "Tracking loss did not start recovery after releasing the click");
        now = 1500;
        Check(cursor.OnTrackingLost(true, 500) is { Action: TrackingLossAction.Waiting, RecoveryStarted: false } &&
              cursor.OnFreshGaze(500).Action == TrackingResumeAction.Resumed && cursor.Enabled,
            "Fresh gaze at the recovery boundary did not resume the cursor");

        cursor.OnTrackingLost(true, 500);
        now += 501;
        Check(cursor.OnTrackingLost(true, 500) is { Action: TrackingLossAction.Expired, ReleaseSucceeded: true } &&
              !cursor.Enabled && !cursor.WaitingForResume,
            "Expired recovery did not leave the cursor paused");
        Enable();
        cursor.OnTrackingLost(true, 500);
        now += 501;
        Check(cursor.OnFreshGaze(500) is { Action: TrackingResumeAction.Expired, ReleaseSucceeded: true } &&
              !cursor.Enabled && !cursor.WaitingForResume,
            "Late fresh gaze incorrectly resumed cursor control");

        Enable();
        int beforeFailure = releases;
        releaseResults.Enqueue(false);
        releaseResults.Enqueue(true);
        Check(cursor.OnTrackingLost(true, 500) is { Action: TrackingLossAction.ReleaseFailed, ReleaseSucceeded: true } &&
              releases == beforeFailure + 2 && !cursor.Enabled && !cursor.WaitingForResume,
            "A failed release did not retry while keeping recovery disabled");
        Enable();
        releaseResults.Enqueue(false);
        releaseResults.Enqueue(false);
        Check(cursor.OnTrackingLost(true, 500) is { Action: TrackingLossAction.ReleaseFailed, ReleaseSucceeded: false } &&
              !cursor.Enabled && !cursor.WaitingForResume,
            "Repeated release failure was not surfaced");
        Console.WriteLine("PASS: tracking loss and resume transitions preserve cursor safety");
    }
}
