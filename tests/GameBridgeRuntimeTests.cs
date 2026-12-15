using System.Diagnostics;
using System.Drawing;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using EyeTrackerMouse;

internal static class GameBridgeRuntimeTests
{
    public static void Run()
    {
        using var controller = GameBridgeController.CreateWindows(() => new GameBridge(0));
        using var hotkeys = new GameSelectionHotkeyWindow(controller.Selection);
        using var runtime = new GameBridgeRuntime(controller, hotkeys);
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
        using (var view = new GameBridgeView(controller, runtime, hotkeys))
        {
            controller.Selection.ToggleSelection(IntPtr.Zero);
            controller.Selection.ToggleClicks(IntPtr.Zero);
        }
        Check(!controller.Selection.SelectionRequested && !controller.Selection.ClicksRequested,
            "Disposing the view did not stop selection");
        Send("third");
        Check(PumpUntil(() => runtime.Status?.State.Snapshot?.Screen == "third" &&
                              controller.DiagnosticsSnapshot?.Screen == "third"),
            "Runtime stopped updating after the view was disposed");
        controller.Selection.ToggleSelection(IntPtr.Zero);
        controller.Selection.ToggleClicks(IntPtr.Zero);
        runtime.Dispose();
        Check(!controller.Selection.SelectionRequested && !controller.Selection.ClicksRequested &&
              ReferenceEquals(controller.ActiveBridge, bridge),
            "Disposing the runtime did not stop selection while preserving the listener owner");
        Console.WriteLine("PASS: game runtime updates diagnostics without a view and stops selection on disposal");
        TestSelectionSafety();
    }

    private static void TestSelectionSafety()
    {
        var registered = new HashSet<int>();
        var mouseEvents = new List<(bool Right, bool Down)>();
        var shortcuts = new GameSelectionHotkeys(
            (_, id, _, _) => (registered.Add(id), 0),
            (_, id) => (registered.Remove(id), 0));
        long clockOffset = 0;
        using var controller = new GameBridgeController(() => new GameBridge(0), shortcuts,
            new FakeEnvironment(), () => Stopwatch.GetTimestamp() + clockOffset, Stopwatch.Frequency,
            (right, down) => { mouseEvents.Add((right, down)); return true; });
        using var hotkeys = new GameSelectionHotkeyWindow(controller.Selection);
        bool foreground = true;
        IntPtr gameWindow = new(2);
        using var runtime = new GameBridgeRuntime(controller, hotkeys, () => (foreground, gameWindow));
        using var sender = new UdpClient();
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }

        controller.Start();
        GameBridge bridge = controller.ActiveBridge ?? throw new Exception("Runtime listener did not start");
        byte[] data = Encoding.UTF8.GetBytes("""{"k":"ui","screen":"test","win":{"x":0,"y":0,"w":500,"h":500,"scale":1},"nodes":[]}""");
        sender.Send(data, data.Length, new IPEndPoint(IPAddress.Loopback, bridge.Port));
        long deadline = Environment.TickCount64 + 3000;
        while (bridge.State.Snapshot == null && Environment.TickCount64 < deadline)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
        Check(bridge.State.Snapshot != null, "Runtime safety test did not receive its snapshot");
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
        runtime.Refresh();
        SendMessage(hotkeys.Handle, WindowsInput.HotkeyMessage, (IntPtr)GameSelectionHotkeys.RightClick, IntPtr.Zero);
        Check(!runtime.SelectionReady && registered.Count == 0 && mouseEvents.Count == 0,
            "Runtime did not release hotkeys and block clicks after focus loss");
        foreground = true;
        clockOffset = Stopwatch.Frequency;
        runtime.Refresh();
        Check(!runtime.SelectionReady && registered.Count == 0,
            "Runtime registered hotkeys for a stale snapshot");
        Console.WriteLine("PASS: game runtime enforces focus, freshness and recording safeguards");
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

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
