using System.Drawing;
using EyeTrackerMouse.Targeting;

namespace EyeTrackerMouse;

internal readonly record struct GameWindowBounds(int Left, int Top, int Right, int Bottom);

internal interface IGameTargetEnvironment
{
    IEnumerable<Rectangle> Screens { get; }
    IntPtr ForegroundWindow { get; }
    bool TryGetWindowBounds(IntPtr window, out GameWindowBounds bounds, out int error);
    bool TrySetCursorPosition(Point point, out int error);
    bool TryGetCursorPosition(out Point point, out int error);
    /// <summary>Whether a key is down right now, without registering it (aim lock key).</summary>
    bool IsKeyDown(Keys key) => false;
}

internal sealed class GameTargetActions(
    IGameTargetEnvironment environment,
    Func<GameBridgeState?> currentState,
    Func<long> timestamp,
    long frequency,
    Func<bool, (bool Success, string Error)> startClick,
    Action<string> report,
    Action<string> stopClicks)
{
    public bool TryClick(SelectedCandidate selected, GameSnapshot snapshot, IntPtr window, Func<long> lastGazeTimestamp, bool right)
    {
        if (!TryMove(selected, snapshot, window, out GameWindowBounds bounds, out Point point)) return false;
        long now = timestamp();
        long lastGazeTicks = lastGazeTimestamp();
        if (!IsCurrentTarget(snapshot, selected.Node, point, now) ||
            lastGazeTicks == 0 || (now - lastGazeTicks) / (double)frequency > 0.2)
        {
            report("Game or gaze data changed after moving the cursor; no click was sent.");
            return false;
        }
        if (!environment.TryGetWindowBounds(window, out GameWindowBounds currentBounds, out int error))
        {
            stopClicks($"Could not recheck the game window (Windows error {error}); no click was sent.");
            return false;
        }
        if (bounds != currentBounds || environment.ForegroundWindow != window)
        {
            report("Game window changed after moving the cursor; no click was sent.");
            return false;
        }
        var result = startClick(right);
        if (!result.Success)
        {
            stopClicks(result.Error);
            return false;
        }
        return true;
    }

    public bool TryMove(SelectedCandidate selected, GameSnapshot snapshot, IntPtr window,
        out GameWindowBounds bounds, out Point point)
    {
        bounds = default;
        if (!CandidateClick.TryGetPoint(selected.Node, snapshot, environment.Screens, out point))
        {
            report("No unambiguous visible point is available for the selected target; no action was sent.");
            return false;
        }
        if (!environment.TryGetWindowBounds(window, out bounds, out int error))
        {
            stopClicks($"Could not check the game window (Windows error {error}); no action was sent.");
            return false;
        }
        if (point.X < bounds.Left || point.X >= bounds.Right || point.Y < bounds.Top || point.Y >= bounds.Bottom)
        {
            report("Selected target is outside the current game window; no action was sent.");
            return false;
        }
        if (environment.ForegroundWindow != window || !IsCurrentTarget(snapshot, selected.Node, point, timestamp()))
        {
            report("Game focus or target changed; no action was sent.");
            return false;
        }
        if (!environment.TrySetCursorPosition(point, out error))
        {
            stopClicks($"Could not move the cursor to the selected target (Windows error {error}); no click was sent.");
            return false;
        }
        if (!environment.TryGetCursorPosition(out Point actual, out error))
        {
            stopClicks($"Could not verify the cursor position (Windows error {error}); no click was sent.");
            return false;
        }
        if (actual != point)
        {
            stopClicks("Windows moved the cursor to a different position; no click was sent.");
            return false;
        }
        if (environment.ForegroundWindow != window)
        {
            report("Game lost focus after moving the cursor; no click was sent.");
            return false;
        }
        return true;
    }

    private bool IsCurrentTarget(GameSnapshot snapshot, GameNode target, Point point, long now)
    {
        GameBridgeState? current = currentState();
        return current?.Snapshot is GameSnapshot latest && current.LastSnapshotTicks != 0 &&
            (now - current.LastSnapshotTicks) / (double)frequency <= 0.5 &&
            CandidateClick.MatchesCurrent(snapshot, target, point, latest, environment.Screens);
    }
}
