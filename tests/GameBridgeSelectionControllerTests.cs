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

    /// <summary>The hit offset learns from DRG shots, damage and gaze even with the selection off.</summary>
    public static void RunHitOffset()
    {
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        var hotkeys = new GameSelectionHotkeys((_, _, _, _) => (true, 0), (_, _) => (true, 0));
        long now = 0;
        using var controller = new GameBridgeSelectionController(hotkeys, new FakeEnvironment(), () => null,
            () => now, 1000, (_, _) => true);
        var enemy = new DrgEnemy("e1", "ENE_Spider_Grunt_C", true, true, 800, [500, 400], [480, 380, 40, 40]);
        var frame = new DrgFrame(1, new GameWindow(0, 0, 1000, 800, 1), new DrgCamera([0, 0, 0], [0, 0, 0], 90),
            new DrgSession("solo", true), [enemy]);
        GameBridgeState state = new(null, null, 0, 0, 0, 0, 0, 0, null, DrgFrame: frame);
        long seq = 0;
        for (int hit = 0; hit < 5; hit++)
        {
            for (int sample = 0; sample < 5; sample++)
            {
                now += 10;
                controller.AddGaze(new PointF(560, 300), FixationConfidence.High);
            }
            controller.AddDrgEvent(new RecordedDrgEvent("drgEvent", now - 5,
                new DrgEvent(++seq, "shot", Weapon: "WPN_Pistol_A_C", AmmoUsed: 1)));
            controller.AddDrgEvent(new RecordedDrgEvent("drgEvent", now, new DrgEvent(++seq, "damage", "e1", 5, 10)));
            Check(controller.GazeOffset == null, "the hit offset waited for enough hits");
            controller.RefreshSelection(state, now, true, new IntPtr(2), new IntPtr(1));
        }
        Check(!controller.SelectionRequested && controller.GazeOffsetHits == 5 && controller.GazeOffset == (60, -100),
            "the hit offset learned gaze minus aim point from DRG hits while the selection was off");
        controller.AddDrgEvent(new RecordedDrgEvent("drgEvent", now + 500, new DrgEvent(++seq, "damage", "e1", 5, 5)));
        controller.RefreshSelection(state, now, true, new IntPtr(2), new IntPtr(1));
        Check(controller.GazeOffsetHits == 5, "damage without a recent own shot is not a hit");
        controller.ResetGazeOffset();
        Check(controller.GazeOffset == null && controller.GazeOffsetHits == 0, "a new listener starts without an offset");
        Console.WriteLine("PASS: game selection controller learns the gaze offset from DRG hits");
    }

    /// <summary>The aim lock follows the mode key and the lock key and sends lock and release messages.</summary>
    public static void RunAimLock()
    {
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        var hotkeys = new GameSelectionHotkeys((_, _, _, _) => (true, 0), (_, _) => (true, 0));
        var environment = new FakeEnvironment();
        long now = 1000;
        using var controller = new GameBridgeSelectionController(hotkeys, environment, () => null, () => now, 1000, (_, _) => true);
        var enemy = new DrgEnemy("e1", "ENE_Spider_Grunt_C", true, true, 800, [250, 250], [230, 230, 40, 40]);
        var frame = new DrgFrame(1, new GameWindow(0, 0, 500, 500, 1), new DrgCamera([0, 0, 0], [0, 0, 0], 90),
            new DrgSession("solo", true), [enemy]);
        IntPtr handle = new(1), gameWindow = new(2);
        var sent = new List<string>();
        GameBridgeState State() => new(DrgProtocol.ToDebugSnapshot(frame), null, now, now, 0, 1, 0, 0, null, DrgFrame: frame);
        void Run(int ms)
        {
            for (int t = 0; t < ms; t += 10)
            {
                now += 10;
                controller.AddGaze(new PointF(250, 250), FixationConfidence.High);
                GameBridgeState state = State();
                bool ready = controller.RefreshSelection(state, now, true, gameWindow, handle);
                controller.UpdateAimLock(state, now, ready, message => { sent.Add(message); return true; });
            }
        }

        controller.CycleAimMode(handle);
        Run(200);
        Check(controller.AimMode == AimLockMode.Hold && controller.Current is { Node.Id: "e1" } && sent.Count == 0,
            "the hold mode selects the gazed enemy but does not lock without the key");
        environment.LockKeyDown = true;
        Run(50);
        Check(sent.Count == 5 && sent.All(message => message.Contains("\"k\":\"lock\"") && message.Contains("\"target_id\":\"e1\"")) &&
              controller.AimLockTarget == "e1" && controller.AimLockLabel.StartsWith("Aim mode: Hold F17 (F18 cycles) | locked e1"),
            "holding the lock key sends the lock message on every refresh as heartbeat");
        environment.LockKeyDown = false;
        sent.Clear();
        Run(10);
        Check(sent.Count == 1 && sent[0].Contains("\"k\":\"release\"") && sent[0].Contains("key_up") && controller.AimLockTarget == null &&
              controller.AimLockLabel.EndsWith("released: key_up"),
            "releasing the lock key sends one release");
        controller.SetRecording(true, handle);
        environment.LockKeyDown = true;
        sent.Clear();
        Run(30);
        Check(sent.Count == 0 && controller.AimLockTarget == null, "a passive recording blocks the aim lock");
        controller.SetRecording(false, handle);
        controller.CycleAimMode(handle);
        controller.CycleAimMode(handle);
        controller.CycleAimMode(handle);
        Check(controller.AimMode == AimLockMode.Off && !controller.SelectionRequested && controller.AimLockLabel == "Aim mode: off (F18 cycles)",
            "the mode key cycles Hold, Tap, Auto and off");
        Console.WriteLine("PASS: game selection controller locks by mode and lock key and respects passive recordings");
    }

    private sealed class FakeEnvironment : IGameTargetEnvironment
    {
        public IEnumerable<Rectangle> Screens => [new Rectangle(0, 0, 500, 500)];
        public IntPtr Foreground = new(2);
        public IntPtr ForegroundWindow => Foreground;
        public bool LockKeyDown;
        public bool IsKeyDown(Keys key) => key == Keys.F17 && LockKeyDown;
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
