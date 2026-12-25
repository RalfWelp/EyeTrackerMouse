using System.Diagnostics;
using System.Drawing;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using EyeTrackerMouse;
using EyeTrackerMouse.Targeting;

internal static class GameBridgeRuntimeTests
{
    public static void Run()
    {
        using var controller = GameBridgeController.CreateWindows(_ => new GameBridge(0));
        using var hotkeys = new GameSelectionHotkeyWindow(controller.Selection);
        using var runtime = new GameBridgeRuntime(controller, hotkeys, new WindowsGameBridgeOverlayFactory());
        using var sender = new UdpClient();
        controller.Start();
        controller.SetDiagnosticsVisible(true);
        GameBridge bridge = controller.ActiveBridge ?? throw new Exception("Runtime listener did not start");
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        void Send(string screen)
        {
            byte[] data = Encoding.UTF8.GetBytes($$"""{"k":"ui","screen":"{{screen}}","win":{"x":0,"y":0,"w":500,"h":500,"scale":1},"nodes":[]}""");
            sender.Send(data, data.Length, new IPEndPoint(IPAddress.Loopback, bridge.Port));
        }
        bool PumpUntil(Func<bool> condition)
        {
            long deadline = Environment.TickCount64 + 3000;
            while (Environment.TickCount64 < deadline)
            {
                Application.DoEvents();
                if (condition()) return true;
                Thread.Sleep(10);
            }
            return false;
        }

        Send("first");
        Check(PumpUntil(() => runtime.Status?.State.Snapshot?.Screen == "first" &&
                              controller.DiagnosticsSnapshot?.Screen == "first"),
            "Runtime did not update status and diagnostics without a view");
        Send("second");
        Check(PumpUntil(() => runtime.Status?.State.Snapshot?.Screen == "second" &&
                              controller.DiagnosticsSnapshot?.Screen == "second"),
            "Runtime timer did not publish the later diagnostics snapshot without a view");
        Send("third");
        Check(PumpUntil(() => runtime.Status?.State.Snapshot?.Screen == "third" &&
                              controller.DiagnosticsSnapshot?.Screen == "third"),
            "Runtime stopped updating after the view was disposed");
        int updates = 0;
        runtime.Updated += (_, _) => updates++;
        controller.Stop();
        int stoppedUpdates = updates;
        long quietUntil = Environment.TickCount64 + 150;
        while (Environment.TickCount64 < quietUntil)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
        Check(updates == stoppedUpdates, "Runtime timer continued after the listener stopped");
        controller.Start();
        bridge = controller.ActiveBridge ?? throw new Exception("Runtime listener did not restart");
        Send("restarted");
        Check(PumpUntil(() => runtime.Status?.State.Snapshot?.Screen == "restarted"),
            "Runtime timer did not resume after the listener restarted");
        controller.Selection.ToggleSelection(IntPtr.Zero);
        controller.Selection.ToggleClicks(IntPtr.Zero);
        runtime.Dispose();
        Check(!controller.Selection.SelectionRequested && !controller.Selection.ClicksRequested &&
              ReferenceEquals(controller.ActiveBridge, bridge),
            "Disposing the runtime did not stop selection while preserving the listener owner");
        Console.WriteLine("PASS: game runtime updates diagnostics and stops selection on disposal");
        TestSelectionSafety();
        TestAimModeKey();
    }

    private static void TestAimModeKey()
    {
        var registered = new HashSet<int>();
        var shortcuts = new GameSelectionHotkeys(
            (_, id, _, _) => (registered.Add(id), 0),
            (_, id) => (registered.Remove(id), 0));
        using var controller = new GameBridgeController(profile => new GameBridge(profile, 0), shortcuts,
            new FakeEnvironment(), Stopwatch.GetTimestamp, Stopwatch.Frequency, (_, _) => true);
        controller.SetSettings(AppSettings.CreateDefault() with { GameProfile = "drg" }, IntPtr.Zero);
        using var hotkeys = new GameSelectionHotkeyWindow(controller.Selection);
        bool foreground = true;
        var overlays = new FakeOverlayFactory();
        using var runtime = new GameBridgeRuntime(controller, hotkeys, overlays,
            () => (foreground, new IntPtr(2)));
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        bool PumpUntil(Func<bool> condition)
        {
            long deadline = Environment.TickCount64 + 3000;
            while (Environment.TickCount64 < deadline)
            {
                Application.DoEvents();
                if (condition()) return true;
                Thread.Sleep(10);
            }
            return false;
        }

        Check(!registered.Contains(GameSelectionHotkeys.ModeToggle), "Aim mode key was registered without a listener");
        controller.Start();
        Check(PumpUntil(() => registered.Contains(GameSelectionHotkeys.ModeToggle)),
            "Aim mode key was not registered for a focused aim-lock game");
        void PressMode() => SendMessage(hotkeys.Handle, WindowsInput.HotkeyMessage, (IntPtr)GameSelectionHotkeys.ModeToggle, IntPtr.Zero);
        PressMode();
        Check(controller.Selection.SelectionRequested && !controller.Selection.ClicksRequested &&
              controller.Selection.AimMode == AimLockMode.Hold,
            "Aim mode key did not start the selection preview in Hold mode");
        PressMode();
        Check(controller.Selection.AimMode == AimLockMode.Tap, "Aim mode key did not cycle to Tap");
        PressMode();
        Check(controller.Selection.AimMode == AimLockMode.Auto && controller.Selection.SelectionRequested,
            "Aim mode key did not cycle to Auto");
        PressMode();
        Check(!controller.Selection.SelectionRequested && controller.Selection.AimMode == AimLockMode.Off,
            "Aim mode key did not stop the selection preview after Auto");
        foreground = false;
        Check(PumpUntil(() => !registered.Contains(GameSelectionHotkeys.ModeToggle)),
            "Aim mode key stayed registered after focus loss");
        foreground = true;
        Check(PumpUntil(() => registered.Contains(GameSelectionHotkeys.ModeToggle)),
            "Aim mode key was not registered again after focus returned");
        using (var sender = new UdpClient())
        {
            byte[] frame = Encoding.UTF8.GetBytes("""{"k":"drg_frame","v":1,"seq":1,"win":{"x":0,"y":0,"w":1920,"h":1080,"scale":1.0},"cam":{"pos":[0,0,0],"rot":[0,0,0],"fov":90},"session":{"mode":"solo","in_mission":true},"enemies":[]}""");
            sender.Send(frame, frame.Length, new IPEndPoint(IPAddress.Loopback, controller.ActiveBridge!.Port));
            Check(PumpUntil(() => controller.ActiveBridge!.State.DrgFrame != null), "DRG frame did not arrive");
            controller.ToggleOverlay();
            Check(PumpUntil(() => overlays.Debug.LastStatus == "Gaze offset: learning (0 of 5 hits)\nAim mode: off (F18 cycles)"),
                "DRG overlay did not show the gaze offset state");
        }
        controller.Stop();
        Check(PumpUntil(() => !registered.Contains(GameSelectionHotkeys.ModeToggle)),
            "Aim mode key stayed registered after the listener stopped");
        Console.WriteLine("PASS: aim mode key cycles the DRG aim modes only while the game is focused");
    }

    private static void TestSelectionSafety()
    {
        var registered = new HashSet<int>();
        var mouseEvents = new List<(bool Right, bool Down)>();
        var shortcuts = new GameSelectionHotkeys(
            (_, id, _, _) => (registered.Add(id), 0),
            (_, id) => (registered.Remove(id), 0));
        long clockOffset = 0;
        using var controller = new GameBridgeController(_ => new GameBridge(0), shortcuts,
            new FakeEnvironment(), () => Stopwatch.GetTimestamp() + clockOffset, Stopwatch.Frequency,
            (right, down) => { mouseEvents.Add((right, down)); return true; });
        using var hotkeys = new GameSelectionHotkeyWindow(controller.Selection);
        bool foreground = true;
        IntPtr gameWindow = new(2);
        var overlays = new FakeOverlayFactory();
        using var runtime = new GameBridgeRuntime(controller, hotkeys, overlays,
            () => (foreground, gameWindow));
        using var sender = new UdpClient();
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        bool PumpUntil(Func<bool> condition)
        {
            long deadline = Environment.TickCount64 + 3000;
            while (Environment.TickCount64 < deadline)
            {
                Application.DoEvents();
                if (condition()) return true;
                Thread.Sleep(10);
            }
            return false;
        }

        controller.Start();
        GameBridge bridge = controller.ActiveBridge ?? throw new Exception("Runtime listener did not start");
        Check(!registered.Contains(GameSelectionHotkeys.ModeToggle), "Aim mode key was registered for a click profile");
        byte[] data = Encoding.UTF8.GetBytes("""{"k":"ui","screen":"test","win":{"x":0,"y":0,"w":500,"h":500,"scale":1},"nodes":[]}""");
        sender.Send(data, data.Length, new IPEndPoint(IPAddress.Loopback, bridge.Port));
        long deadline = Environment.TickCount64 + 3000;
        while (bridge.State.Snapshot == null && Environment.TickCount64 < deadline)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
        Check(bridge.State.Snapshot != null, "Runtime safety test did not receive its snapshot");
        controller.ToggleOverlay();
        Check(overlays.Debug.Visible && overlays.Debug.LastSnapshot?.Screen == "test" && overlays.Debug.LastStatus == null,
            "Runtime did not display the snapshot through the overlay interface");
        controller.ToggleSelection();
        controller.ToggleClicks();
        Check(runtime.SelectionReady && shortcuts.RotationRegistered && shortcuts.ClicksRegistered,
            "Runtime did not register selection and click hotkeys for a focused game");

        SendMessage(hotkeys.Handle, WindowsInput.HotkeyMessage, (IntPtr)GameSelectionHotkeys.LeftClick, IntPtr.Zero);
        Check(mouseEvents.Count == 0 && controller.Selection.Error != null,
            "Runtime allowed a target click without a visible selection");
        controller.SetRecording(true);
        Check(shortcuts.RotationRegistered && !shortcuts.AnyClickRegistered &&
              !controller.Selection.ClicksRequested,
            "Runtime did not release click hotkeys when recording started");
        controller.SetRecording(false);
        Check(!controller.Selection.ClicksRequested && !shortcuts.AnyClickRegistered,
            "Runtime re-enabled target clicks after recording");
        controller.ToggleClicks();
        foreground = false;
        Check(PumpUntil(() => !runtime.SelectionReady && registered.Count == 0),
            "Runtime timer did not react to focus loss");
        Check(!overlays.Debug.Visible, "Runtime did not hide the overlay after focus loss");
        SendMessage(hotkeys.Handle, WindowsInput.HotkeyMessage, (IntPtr)GameSelectionHotkeys.RightClick, IntPtr.Zero);
        Check(!runtime.SelectionReady && registered.Count == 0 && mouseEvents.Count == 0,
            "Runtime did not release hotkeys and block clicks after focus loss");
        foreground = true;
        clockOffset = Stopwatch.Frequency;
        int updates = 0;
        runtime.Updated += (_, _) => updates++;
        Check(PumpUntil(() => updates > 0), "Runtime timer did not refresh the stale snapshot");
        Check(!runtime.SelectionReady && registered.Count == 0,
            "Runtime registered hotkeys for a stale snapshot");
        controller.Stop();
        Check(overlays.Debug.Disposed, "Runtime did not dispose the overlay when the listener stopped");
        Console.WriteLine("PASS: game runtime enforces focus, freshness and recording safeguards");
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    private sealed class FakeOverlayFactory : IGameBridgeOverlayFactory
    {
        public FakeDebugOverlay Debug { get; } = new();
        public IGameBridgeOverlay CreateDebugOverlay() => Debug;
        public ISelectionOverlay CreateSelectionOverlay() => new FakeSelectionOverlay();
    }

    private sealed class FakeDebugOverlay : IGameBridgeOverlay
    {
        public bool Visible { get; private set; }
        public bool Disposed { get; private set; }
        public GameSnapshot? LastSnapshot { get; private set; }
        public void Show() => Visible = true;
        public void Hide() => Visible = false;
        public IReadOnlyList<OverlayProbe>? LastProbes { get; private set; }
        public int Updates { get; private set; }
        public string? LastStatus { get; private set; }
        public void UpdateSnapshot(GameSnapshot snapshot, GameClick? click, SelectedCandidate? selection = null,
            IReadOnlyList<OverlayProbe>? probes = null, long dataTicks = 0, string? status = null)
        {
            Updates++;
            LastStatus = status;
            LastSnapshot = snapshot;
            LastProbes = probes;
        }
        public void Dispose() => Disposed = true;
    }

    private sealed class FakeSelectionOverlay : ISelectionOverlay
    {
        public bool Visible { get; private set; }
        public void Hide() => Visible = false;
        public void UpdateSelection(SelectedCandidate selection, GameWindow window, AppSettings settings) => Visible = true;
        public void Dispose() => Visible = false;
    }

    private sealed class FakeEnvironment : IGameTargetEnvironment
    {
        public IEnumerable<Rectangle> Screens => [new Rectangle(0, 0, 500, 500)];
        public IntPtr ForegroundWindow => new(2);
        public bool TryGetWindowBounds(IntPtr window, out GameWindowBounds bounds, out int error)
        {
            bounds = default;
            error = 0;
            return true;
        }
        public bool TrySetCursorPosition(Point point, out int error) { error = 0; return true; }
        public bool TryGetCursorPosition(out Point point, out int error) { point = default; error = 0; return true; }
    }
}
