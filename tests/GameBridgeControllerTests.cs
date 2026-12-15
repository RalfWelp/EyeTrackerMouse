using System.Diagnostics;
using System.Drawing;
using System.Net;
using System.Net.Sockets;
using System.Text;
using EyeTrackerMouse;

internal static class GameBridgeControllerTests
{
    public static void Run()
    {
        bool failStart = true;
        long now = 0;
        var releasedHandles = new List<IntPtr>();
        var hotkeys = new GameSelectionHotkeys((_, _, _, _) => (true, 0),
            (handle, _) => { releasedHandles.Add(handle); return (true, 0); });
        using var controller = new GameBridgeController(
            () => failStart ? throw new SocketException(10048) : new GameBridge(0),
            hotkeys, new FakeEnvironment(), () => now, Stopwatch.Frequency, (_, _) => true);
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        var states = new List<(bool Listening, bool Overlay, bool Recording, bool Selection, bool Clicks)>();
        controller.StateChanged += (_, _) => states.Add(
            (controller.ActiveBridge != null, controller.OverlayRequested, controller.Selection.Recording,
                controller.Selection.SelectionRequested, controller.Selection.ClicksRequested));
        void Reject(Action action, string message)
        {
            try { action(); }
            catch (InvalidOperationException ex) when (ex.Message.Contains(message)) { return; }
            throw new Exception($"Expected action to be rejected: {message}");
        }
        Reject(controller.ToggleSelection, "Start the game listener");
        Reject(controller.ToggleClicks, "Start the game listener");
        try
        {
            controller.Start();
            throw new Exception("Listener startup error was hidden");
        }
        catch (SocketException) { }
        Check(controller.ActiveBridge == null && states.Count == 0, "Failed listener startup changed or published state");
        failStart = false;
        controller.Start();
        Reject(controller.ToggleClicks, "Start gaze selection");
        GameBridge bridge = controller.ActiveBridge ?? throw new Exception("Listener did not start");
        using var sender = new UdpClient();
        byte[] packet = Encoding.UTF8.GetBytes("""{"k":"ui","screen":"combat","win":{"x":0,"y":0,"w":500,"h":500,"scale":1},"nodes":[{"id":"target","cls":"Button","rect":[90,90,20,20],"z":0,"enabled":true,"hovered":false}]}""");
        sender.Send(packet, packet.Length, new IPEndPoint(IPAddress.Loopback, bridge.Port));
        Check(SpinWait.SpinUntil(() => bridge.State.Snapshots == 1, 3000), "Controller listener did not receive a snapshot");
        long tick = bridge.State.LastSnapshotTicks;
        long frequency = Stopwatch.Frequency;
        now = tick;
        var firstSnapshot = bridge.State.Snapshot ?? throw new Exception("Snapshot was not retained");
        var nextSnapshot = firstSnapshot with { Screen = "next" };
        int diagnosticChanges = 0;
        controller.DiagnosticsChanged += (_, _) => diagnosticChanges++;
        controller.UpdateDiagnostics(nextSnapshot, now);
        Check(controller.DiagnosticsSnapshot == null && diagnosticChanges == 0,
            "Hidden diagnostics published a snapshot");
        controller.SetDiagnosticsVisible(true);
        Check(ReferenceEquals(controller.DiagnosticsSnapshot, firstSnapshot) && diagnosticChanges == 1,
            "Showing diagnostics did not immediately publish the current snapshot");
        controller.UpdateDiagnostics(nextSnapshot, now + frequency / 4 - 1);
        Check(ReferenceEquals(controller.DiagnosticsSnapshot, firstSnapshot) && diagnosticChanges == 1,
            "Diagnostics updated before the 250 ms boundary");
        controller.UpdateDiagnostics(nextSnapshot, now + frequency / 4);
        Check(ReferenceEquals(controller.DiagnosticsSnapshot, nextSnapshot) && diagnosticChanges == 2,
            "Diagnostics did not update at the 250 ms boundary");
        controller.SetDiagnosticsVisible(false);
        controller.UpdateDiagnostics(nextSnapshot, now + frequency);
        Check(controller.DiagnosticsSnapshot == null && diagnosticChanges == 3,
            "Hiding diagnostics did not clear the snapshot or suppress updates");
        controller.SetDiagnosticsVisible(true);
        Check(ReferenceEquals(controller.DiagnosticsSnapshot, firstSnapshot) && diagnosticChanges == 4,
            "Reopening diagnostics did not show the latest listener snapshot");
        int selectionStarted = 0;
        controller.Selection.SelectionStarted += () => selectionStarted++;
        controller.ToggleSelection();
        Check(selectionStarted == 1, "Starting selection did not notify the host");
        controller.ToggleClicks();
        controller.ToggleOverlay();
        now = tick + frequency / 2;
        Check(controller.GetStatus(true) is { SelectionReady: true, ShowOverlay: true },
            "Fresh snapshot did not enable selection and overlay at the 500 ms boundary");
        now = tick + frequency / 2 + 1;
        Check(controller.GetStatus(true) is { SelectionReady: false, ShowOverlay: true },
            "Stale snapshots did not disable selection");
        now = tick + frequency * 2 + 1;
        Check(controller.GetStatus(true) is { ShowOverlay: false } &&
              controller.GetStatus(false) is { SelectionReady: false, ShowOverlay: false },
            "Stale snapshots or lost focus did not disable selection and overlay");
        byte[] click = Encoding.UTF8.GetBytes("""{"k":"click","screen":"combat","btn":"left","cursor":[100,100],"node_id":"target"}""");
        sender.Send(click, click.Length, new IPEndPoint(IPAddress.Loopback, bridge.Port));
        Check(SpinWait.SpinUntil(() => bridge.State.Clicks == 1, 3000), "Controller listener did not receive a click");
        now = bridge.State.LastClickTicks + frequency * 5;
        Check(controller.GetStatus(true)?.RecentClick != null, "Recent click expired at the five-second boundary");
        now++;
        Check(controller.GetStatus(true)?.RecentClick == null, "Expired click remained visible");

        controller.SetRecording(true);
        Check(!controller.Selection.ClicksRequested, "Recording did not disable clicks");
        Reject(controller.ToggleClicks, "unavailable during passive recording");
        try
        {
            controller.Stop();
            throw new Exception("Listener stopped during passive recording");
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("Stop the recording")) { }
        Check(ReferenceEquals(controller.ActiveBridge, bridge), "Recording lock did not retain the listener");
        controller.SetRecording(false);
        IntPtr handle = new(7), gameWindow = new(2);
        now = tick;
        controller.Selection.RefreshSelection(bridge.State, now, true, gameWindow, handle);
        controller.ToggleClicks();
        Check(controller.Selection.RefreshSelection(bridge.State, now, true, gameWindow, handle) &&
              hotkeys.RotationRegistered && hotkeys.ClicksRegistered,
            "Selection hotkeys did not register before listener shutdown");
        int port = bridge.Port;
        EventHandler failingObserver = (_, _) => throw new InvalidOperationException("Diagnostic observer failed");
        controller.DiagnosticsChanged += failingObserver;
        Reject(controller.Stop, "Diagnostic observer failed");
        controller.DiagnosticsChanged -= failingObserver;
        Check(controller.ActiveBridge == null && !controller.Selection.SelectionRequested && !controller.OverlayRequested,
            "Stopping the listener did not reset its dependent state");
        Check(controller.DiagnosticsVisible && controller.DiagnosticsSnapshot == null && diagnosticChanges == 5,
            "Stopping the listener did not clear visible diagnostics");
        Check(releasedHandles.Count == 4 && releasedHandles.All(released => released == handle),
            "Listener shutdown did not release all hotkeys with their registered handle");
        Check(states.SequenceEqual([(true, false, false, false, false), (true, false, false, true, false),
                  (true, false, false, true, true), (true, true, false, true, true),
                  (true, true, true, true, false), (true, true, false, true, false),
                  (true, true, false, true, true), (false, false, false, false, false)]),
            "Controller changes were not published with the updated state");
        using var rebound = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));
        Check(controller.GetStatus(true) == null, "Stopped listener retained its status");
        Console.WriteLine("PASS: game listener lifecycle, freshness and recording lock");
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
