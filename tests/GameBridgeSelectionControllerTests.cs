using System.Drawing;
using System.Reflection;
using EyeTrackerMouse;
using EyeTrackerMouse.Targeting;

internal static class GameBridgeSelectionControllerTests
{
    public static void Run()
    {
        var target = new GameNode("target", "Button", [90, 90, 20, 20], 0, true, false, null);
        var snapshot = new GameSnapshot("test", new GameWindow(0, 0, 500, 500, 1), [target]);
        GameBridgeState bridge = new(snapshot, null, 1000, 1000, 0, 1, 0, 0, null);
        var registered = new HashSet<int>();
        var mouseEvents = new List<(bool Right, bool Down)>();
        int failRegistration = 0, started = 0;
        var releasedHandles = new List<IntPtr>();
        var hotkeys = new GameSelectionHotkeys(
            (_, id, _, _) =>
            {
                if (id == failRegistration) return (false, 123);
                if (!registered.Add(id)) throw new Exception("Hotkey registered twice");
                return (true, 0);
            },
            (handle, id) => { releasedHandles.Add(handle); return (registered.Remove(id), 456); });
        long now = 1000;
        var environment = new FakeEnvironment();
        using var controller = new GameBridgeSelectionController(hotkeys, environment, () => bridge,
            () => now, 1000, (right, down) => { lock (mouseEvents) mouseEvents.Add((right, down)); return true; });
        controller.SelectionStarted += () => started++;
        IntPtr handle = new(1), gameWindow = new(2);
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }

        controller.ToggleSelection(handle);
        Check(started == 1 && controller.SelectionRequested &&
              controller.RefreshSelection(bridge, now, true, gameWindow, handle) &&
              hotkeys.RotationRegistered && !hotkeys.ClicksRegistered,
            "Selection did not register rotation keys without enabling target clicks");
        foreach (long time in new long[] { 1100, 1150, 1200 })
        {
            now = time;
            controller.AddGaze(new PointF(100, 100), FixationConfidence.High);
        }
        bridge = bridge with { LastSnapshotTicks = now };
        Check(controller.RefreshSelection(bridge, now, true, gameWindow, handle) &&
              controller.Current is { Node.Id: "target" }, "Fresh fixation did not select the target");
        Check(!controller.TryClick("target", "test", true, gameWindow, false), "Target clicks were not opt-in");
        controller.ToggleClicks(handle);
        controller.RefreshSelection(bridge, now, true, gameWindow, handle);
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        object timedClick = typeof(GameBridgeSelectionController).GetField("timedClick", flags)!.GetValue(controller)!;
        var pressed = typeof(TimedMouseClick).GetField("pressed", flags)!;
        pressed.SetValue(timedClick, true);
        Check(!controller.TryRotate(true, 1) && !controller.TryClick("target", "test", true, gameWindow, false),
            "Another selection action was accepted while a target click was held");
        pressed.SetValue(timedClick, false);
        Check(hotkeys.ClicksRegistered && controller.TryClick("target", "test", true, gameWindow, false),
            "Enabled target click was not dispatched");
        controller.SetRecording(true);
        lock (mouseEvents)
            Check(mouseEvents.Contains((false, true)) && mouseEvents.Contains((false, false)),
                "Passive recording did not release the active target click");
        Check(!controller.ClicksRequested && !hotkeys.AnyClickRegistered &&
              releasedHandles.Count > 0 && releasedHandles.All(released => released == handle) &&
              !controller.TryClick("target", "test", true, gameWindow, false),
            "Passive recording did not disable target clicks and their hotkeys");
        controller.ToggleClicks(handle);
        Check(!controller.ClicksRequested, "Target clicks became enabled during passive recording");
        controller.SetRecording(false, handle);
        Check(!controller.ClicksRequested, "Target clicks automatically resumed after recording");

        controller.ToggleClicks(handle);
        controller.RefreshSelection(bridge, now, true, gameWindow, handle);
        Check(!controller.RefreshSelection(bridge, now, false, IntPtr.Zero, handle) &&
              controller.Current == null && registered.Count == 0,
            "Losing game focus did not clear selection and release hotkeys");
        environment.Foreground = IntPtr.Zero;
        Check(!controller.RefreshSelection(bridge, now, true, gameWindow, handle) && registered.Count == 0,
            "Changed foreground window enabled selection hotkeys");
        environment.Foreground = gameWindow;
        bridge = bridge with { LastSnapshotTicks = now - 501 };
        Check(!controller.RefreshSelection(bridge, now, true, gameWindow, handle) && registered.Count == 0,
            "Stale game snapshot enabled selection hotkeys");
        bridge = bridge with { LastSnapshotTicks = now - 500 };
        Check(controller.RefreshSelection(bridge, now, true, gameWindow, handle),
            "Snapshot at the exact 500 ms boundary was rejected");
        controller.RefreshSelection(bridge, now, false, IntPtr.Zero, handle);
        failRegistration = GameSelectionHotkeys.Next;
        Check(!controller.RefreshSelection(bridge, now, true, gameWindow, handle) &&
              !controller.SelectionRequested && registered.Count == 0 &&
              controller.Error != null && controller.Error.Contains("123"),
            "Failed rotation registration did not stop selection and report the error");
        failRegistration = 0;
        Check(!controller.RefreshSelection(bridge, now, true, gameWindow, handle) && registered.Count == 0,
            "Inactive selection registered hotkeys");
        Console.WriteLine("PASS: game selection controller focus, passive recording and hotkey safeguards");
    }

    private sealed class FakeEnvironment : IGameTargetEnvironment
    {
        public IEnumerable<Rectangle> Screens => [new Rectangle(0, 0, 500, 500)];
        public IntPtr Foreground = new(2);
        public IntPtr ForegroundWindow => Foreground;
        private Point position;
        public bool TryGetWindowBounds(IntPtr window, out GameWindowBounds bounds, out int error)
        {
            bounds = new GameWindowBounds(0, 0, 500, 500);
            error = 0;
            return true;
        }
        public bool TrySetCursorPosition(Point point, out int error)
        {
            position = point;
            error = 0;
            return true;
        }
        public bool TryGetCursorPosition(out Point point, out int error)
        {
            point = position;
            error = 0;
            return true;
        }
    }
}
