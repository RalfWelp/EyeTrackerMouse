using System.Drawing;
using EyeTrackerMouse;
using EyeTrackerMouse.Targeting;

internal static class GameTargetActionTests
{
    public static void Run()
    {
        var target = new GameNode("target", "Button", [90, 90, 20, 20], 0, true, false, null);
        var snapshot = new GameSnapshot("test", new GameWindow(0, 0, 500, 500, 1), [target]);
        var selected = new SelectedCandidate(target, 1, 1, false);
        var environment = new FakeEnvironment();
        GameBridgeState state = new(snapshot, null, 1000, 1000, 0, 1, 0, 0, null);
        long now = 1000, gaze = 1000;
        int clicks = 0;
        bool rightClick = false;
        var messages = new List<string>();
        var stopped = new List<string>();
        var actions = new GameTargetActions(environment, () => state, () => now, 1000,
            right => { clicks++; rightClick = right; return (true, ""); }, messages.Add, stopped.Add);
        IntPtr window = new(1);
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }

        Check(actions.TryClick(selected, snapshot, window, () => gaze, true) &&
              clicks == 1 && rightClick && environment.Position == new Point(100, 100),
            "Valid game target was not clicked");
        clicks = 0;
        state = state with { LastSnapshotTicks = 499 };
        Check(!actions.TryClick(selected, snapshot, window, () => gaze, false) && clicks == 0,
            "Stale game snapshot permitted a click");
        state = state with { LastSnapshotTicks = 1000 };
        gaze = 799;
        Check(!actions.TryClick(selected, snapshot, window, () => gaze, false) && clicks == 0,
            "Stale gaze permitted a click");
        gaze = 1000;
        environment.AfterMove = () => gaze = 0;
        Check(!actions.TryClick(selected, snapshot, window, () => gaze, false) && clicks == 0,
            "Gaze loss during cursor movement permitted a click");
        gaze = 1000;
        environment.AfterMove = () => state = state with { Snapshot = snapshot with { Nodes = [] } };
        Check(!actions.TryClick(selected, snapshot, window, () => gaze, false) && clicks == 0,
            "Changed game target permitted a click");
        state = state with { Snapshot = snapshot };
        environment.AfterMove = () => environment.Bounds = new GameWindowBounds(0, 0, 499, 500);
        Check(!actions.TryClick(selected, snapshot, window, () => gaze, false) && clicks == 0,
            "Changed game window permitted a click");
        environment.Bounds = new GameWindowBounds(0, 0, 500, 500);
        environment.AfterMove = () => environment.Foreground = IntPtr.Zero;
        Check(!actions.TryClick(selected, snapshot, window, () => gaze, false) && clicks == 0,
            "Lost focus permitted a click");
        environment.Foreground = window;
        environment.AfterMove = null;
        environment.WrongPosition = true;
        Check(!actions.TryClick(selected, snapshot, window, () => gaze, false) && clicks == 0 &&
              stopped.Any(message => message.Contains("different position")),
            "Unexpected cursor position did not stop clicks");
        environment.WrongPosition = false;
        environment.FailMove = true;
        Check(!actions.TryClick(selected, snapshot, window, () => gaze, false) && clicks == 0 &&
              stopped.Any(message => message.Contains("Windows error 42")),
            "Failed cursor movement did not stop clicks");
        Console.WriteLine("PASS: game target click revalidates gaze, snapshot, focus, window and cursor");
    }

    private sealed class FakeEnvironment : IGameTargetEnvironment
    {
        public IEnumerable<Rectangle> Screens => [new Rectangle(0, 0, 500, 500)];
        public IntPtr Foreground = new(1);
        public IntPtr ForegroundWindow => Foreground;
        public GameWindowBounds Bounds = new(0, 0, 500, 500);
        public Point Position;
        public bool WrongPosition;
        public bool FailMove;
        public Action? AfterMove;

        public bool TryGetWindowBounds(IntPtr window, out GameWindowBounds bounds, out int error)
        {
            bounds = Bounds;
            error = 0;
            return true;
        }

        public bool TrySetCursorPosition(Point point, out int error)
        {
            if (FailMove) { error = 42; return false; }
            Position = point;
            error = 0;
            AfterMove?.Invoke();
            return true;
        }

        public bool TryGetCursorPosition(out Point point, out int error)
        {
            point = WrongPosition ? new Point(1, 1) : Position;
            error = 0;
            return true;
        }
    }
}
