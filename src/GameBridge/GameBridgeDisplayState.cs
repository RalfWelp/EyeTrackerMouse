using EyeTrackerMouse.Targeting;

namespace EyeTrackerMouse;

internal sealed record GameBridgeDisplayState(
    string ListenerText, string OverlayText, string SelectionText, string ClickText,
    string ConnectionStatus, string SnapshotStatus, string ClickStatus, string ErrorStatus, string SelectionStatus,
    bool ListenerAvailable, bool OverlayAvailable, bool SelectionAvailable, bool ClickAvailable)
{
    public static GameBridgeDisplayState Create(GameBridgeController controller, GameBridgeRuntime runtime,
        GameSelectionHotkeyWindow hotkeyWindow)
    {
        GameBridgeSelectionController selection = controller.Selection;
        GameBridge? bridge = controller.ActiveBridge;
        bool listening = bridge != null;
        bool hotkeysAvailable = hotkeyWindow.Handle != IntPtr.Zero;
        string listenerText = listening ? "Stop listening" : "Start listening";
        string overlayText = controller.OverlayRequested ? "Hide test overlay" : "Show test overlay";
        string selectionText = selection.SelectionRequested ? "Stop Gaze Selection Overlay" : "Start Gaze Selection Overlay";
        string clickText = selection.ClicksRequested ? "Disable target clicks" : "Enable target clicks";
        IGameProfile profile = controller.CurrentProfile;
        string connection = profile.ListenerAvailable
            ? $"Not listening. Start the receiver on 127.0.0.1:{profile.Port}."
            : $"{profile.DisplayName}: the game listener for this profile is not available yet.";
        string snapshot = "No game snapshot.";
        string click = "No click received.";
        string error = "";
        string selectionStatus = selection.Error ?? "Gaze selection overlay off.";

        if (bridge != null)
        {
            GameBridgeStatus status = runtime.Status
                ?? throw new InvalidOperationException("The game listener has not been refreshed.");
            GameBridgeState current = status.State;
            bool aimLock = profile.Interaction == GameInteractionMode.AimLock;
            string unit = aimLock ? "frame" : "snapshot";
            string connectionState = current.LastSnapshotTicks == 0 ? $"Waiting for a game {unit}" :
                status.SnapshotAgeSeconds <= 2 ? $"Receiving {unit}s" : $"{(aimLock ? "Frame" : "Snapshot")} stale ({status.SnapshotAgeSeconds:F1} s old)";
            string counters = aimLock
                ? $"Frames: {current.Snapshots} | Events: {current.DrgEvents}"
                : $"Snapshots: {current.Snapshots} | Clicks: {current.Clicks}";
            string overlayStatus = !controller.OverlayRequested ? "" :
                status.ShowOverlay ? " | Overlay visible" : " | Overlay waiting for fresh data and focused game";
            connection = $"{connectionState} | localhost:{bridge.Port} | {counters} | " +
                $"Invalid: {current.InvalidMessages}{overlayStatus}";
            error = current.Error == null ? "" : $"Receiver / message error: {current.Error}";
            selectionStatus = selection.Error ?? (aimLock && !selection.SelectionRequested
                    ? $"{profile.DisplayName}: {controller.Settings.GameModeKey} cycles the aim modes Hold, Tap and Auto ({controller.Settings.GameLockKey} locks in Hold and Tap)." :
                !selection.SelectionRequested ? "Gaze selection overlay off." :
                !runtime.SelectionReady ? "Gaze selection: waiting for focused game and fresh snapshot." :
                current.Snapshot?.Aim is GameAim { IsSupported: false } unsupported
                    ? $"Card aiming for {unsupported.TargetType} is not supported; no target action will be sent." :
                current.Snapshot?.Aim is GameAim { Targets.Length: 0 }
                    ? "No valid visible card target or play zone is available." :
                selection.Current is SelectedCandidate selected
                    ? $"Gaze selection: {selected.Node.Id} ({controller.Settings.GameRotateLeftKey}/{controller.Settings.GameRotateRightKey}; " +
                        (aimLock ? $"no target clicks). {selection.AimLockLabel}." : selection.ClicksRequested ? $"{controller.Settings.GameLeftClickKey} left / {controller.Settings.GameRightClickKey} right)." : "target clicks disabled).")
                    : "Gaze selection: waiting for a stable, valid gaze.");
            if (current.DrgFrame is DrgFrame frame)
            {
                DrgSession session = frame.Session;
                int visible = frame.Enemies.Count(enemy => enemy.LineOfSight);
                snapshot = $"Map: {session.Map ?? "unknown"} | {session.Mode}{(session.Private == true ? " (private)" : "")} | " +
                    $"{(session.InMission ? "Mission" : "No mission")} | Window: {frame.Window.Width} × {frame.Window.Height} | " +
                    $"FOV: {frame.Camera.Fov:F0}° | Enemies on screen: {frame.Enemies.Length} ({visible} in line of sight) | " +
                    selection.GazeOffsetLabel;
            }
            else if (current.Snapshot is GameSnapshot gameSnapshot)
            {
                GameWindow window = gameSnapshot.Window;
                snapshot = $"Screen: {gameSnapshot.Screen} | Window: {window.X}, {window.Y}, " +
                    $"{window.Width} × {window.Height} | Scale: {window.Scale:F2} | Elements: {gameSnapshot.Nodes.Length}";
            }
            if (current.LastDrgEvent is DrgEvent drgEvent)
                click = $"Last event: {drgEvent.Type}" + (drgEvent.TargetId is string target ? $" | Target: {target}" : "") +
                    (drgEvent.Amount is double amount ? $" | Damage: {amount:0.#}" : "") +
                    (drgEvent.Health is double health ? $" | Health: {health:0.#}" : "") +
                    (drgEvent.Map is string map ? $" | Map: {map}" : "") +
                    (drgEvent.Weapon is string weapon ? $" | Weapon: {weapon} ({drgEvent.AmmoUsed} used, clip {drgEvent.Clip})" : "");
            else if (current.LastClick is GameClick lastClick)
                click = $"Last click: {lastClick.Button} at {lastClick.Cursor[0]:0.##}, {lastClick.Cursor[1]:0.##} | " +
                    $"Element: {lastClick.NodeId ?? "(none)"} | Screen: {lastClick.Screen} | " +
                    $"Gesture: {(lastClick.IsDrag == true ? "drag" : lastClick.IsDrag == false ? "click" : "unknown")}";
        }

        return new(listenerText, overlayText, selectionText, clickText, connection, snapshot, click, error, selectionStatus,
            !selection.Recording && (listening || profile.ListenerAvailable), listening,
            listening && hotkeysAvailable && controller.SupportsSelection,
            listening && hotkeysAvailable && controller.SupportsClicks && selection.SelectionRequested && !selection.Recording);
    }
}
