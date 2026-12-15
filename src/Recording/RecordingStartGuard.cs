namespace EyeTrackerMouse;

internal static class RecordingStartGuard
{
    public static string? Check(bool includeGame, bool gameConnected, bool calibrationAvailable,
        bool freshGaze, long lastSnapshotTicks, long nowTicks, long tickFrequency)
    {
        if (!includeGame) return null;
        if (!gameConnected) return "Start listening in the Game Bridge tab before recording game events.";
        if (!calibrationAvailable) return "Calibrate gaze before recording a run for the raw and calibrated comparison.";
        if (!freshGaze) return "Wait for fresh gaze data before starting a game recording.";
        if (lastSnapshotTicks == 0 || (nowTicks - lastSnapshotTicks) / (double)tickFrequency > 2)
            return "Wait for fresh game snapshots before starting the recording.";
        return null;
    }
}
