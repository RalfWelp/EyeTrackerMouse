using System.Diagnostics;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using EyeTrackerMouse.Targeting;

namespace EyeTrackerMouse;

internal sealed class GameBridgeView : UserControl
{
    private readonly Button toggle = new() { Text = "Start listening", AutoSize = true };
    private readonly Button overlayToggle = new() { Text = "Show test overlay", AutoSize = true, Enabled = false };
    private readonly Button selectionToggle = new() { Text = "Start Gaze Selection Overlay", AutoSize = true, Enabled = false };
    private readonly Button clickToggle = new() { Text = "Enable target clicks", AutoSize = true, Enabled = false };
    private readonly Button diagnosticsToggle = new() { Text = "Show element list", AutoSize = true };
    private readonly Label status = new() { AutoSize = true };
    private readonly Label snapshotInfo = new() { AutoSize = true };
    private readonly Label clickInfo = new() { AutoSize = true };
    private readonly Label errorInfo = new() { AutoSize = true, MaximumSize = new Size(1000, 0) };
    private readonly Label selectionInfo = new() { AutoSize = true, MaximumSize = new Size(1000, 0) };
    private readonly ListView nodes = new BufferedListView()
    {
        Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true,
        GridLines = true, HideSelection = false, Visible = false
    };
    private readonly System.Windows.Forms.Timer refreshTimer = new() { Interval = 25 };
    private readonly ConcurrentQueue<string> clickErrors = new();
    private readonly TimedMouseClick timedClick;
    private GameBridge? bridge;
    private GameSnapshot? displayedSnapshot;
    private GameSnapshot? selectionSnapshot;
    private GameBridgeOverlay? overlay;
    private SelectionOverlay? selectionOverlay;
    private AppSettings overlaySettings = AppSettings.CreateDefault();
    private long nextDiagnosticsUpdate;
    private long nextDebugOverlayUpdate;
    private bool overlayRequested;
    private bool recording;
    private bool diagnosticsVisible;
    private const int PreviousHotkey = 0x5401;
    private const int NextHotkey = 0x5402;
    private const int LeftClickHotkey = 0x5403;
    private const int RightClickHotkey = 0x5404;
    private bool previousRegistered;
    private bool nextRegistered;
    private bool leftClickRegistered;
    private bool rightClickRegistered;
    private bool clicksRequested;
    private string? selectionError;
    private readonly FixationDetector fixationDetector = new(Stopwatch.Frequency);
    private readonly CandidateSelection selection = new();
    private Fixation? lastFixation;
    private long lastGazeTicks;
    private string? selectionScreen;
    private string? selectionAimId;
    private readonly AimFollow aimFollow = new();
    private IntPtr selectionGameWindow;
    public GameBridge? ActiveBridge => bridge;
    public bool SelectionRequested { get; private set; }
    public event Action? SelectionStarted;
    internal event EventHandler? UiChanged;
    internal event EventHandler? DiagnosticsChanged;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal IWin32Window? DialogOwner { get; set; }
    internal string ListenerText => toggle.Text;
    internal string OverlayText => overlayToggle.Text;
    internal string SelectionText => selectionToggle.Text;
    internal string ClickText => clickToggle.Text;
    internal string ConnectionStatus => status.Text;
    internal string SnapshotStatus => snapshotInfo.Text;
    internal string ClickStatus => clickInfo.Text;
    internal string ErrorStatus => errorInfo.Text;
    internal string SelectionStatus => selectionInfo.Text;
    internal bool ListenerAvailable => toggle.Enabled;
    internal bool OverlayAvailable => overlayToggle.Enabled;
    internal bool SelectionAvailable => selectionToggle.Enabled;
    internal bool ClickAvailable => clickToggle.Enabled;
    internal bool DiagnosticsVisible => diagnosticsVisible;
    internal GameSnapshot? DiagnosticsSnapshot => displayedSnapshot;
    internal void EnsureMessageHandle() => _ = Handle;
    internal void ToggleListenerFromUi() { EnsureAvailable(toggle); ToggleListener(); }
    internal void ToggleOverlayFromUi() { EnsureAvailable(overlayToggle); ToggleOverlay(); }
    internal void ToggleSelectionFromUi() { EnsureAvailable(selectionToggle); ToggleSelection(); }
    internal void ToggleClicksFromUi() { EnsureAvailable(clickToggle); ToggleClicks(); }

    private static void EnsureAvailable(Button button)
    {
        if (!button.Enabled) throw new InvalidOperationException($"{button.Text} is unavailable.");
    }

    internal void SetDiagnosticsVisible(bool visible)
    {
        if (diagnosticsVisible == visible) return;
        diagnosticsVisible = visible;
        diagnosticsToggle.Text = visible ? "Hide element list" : "Show element list";
        nodes.Visible = visible;
        displayedSnapshot = null;
        nextDiagnosticsUpdate = 0;
        if (!visible) nodes.Items.Clear();
        RefreshState();
        DiagnosticsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SetSettings(AppSettings settings)
    {
        bool hotkeysChanged = overlaySettings.GameRotateLeftKey != settings.GameRotateLeftKey ||
            overlaySettings.GameRotateRightKey != settings.GameRotateRightKey ||
            overlaySettings.GameLeftClickKey != settings.GameLeftClickKey ||
            overlaySettings.GameRightClickKey != settings.GameRightClickKey;
        if (hotkeysChanged) ReleaseSelectionHotkeys();
        overlaySettings = settings;
        if (hotkeysChanged && SelectionRequested) RefreshState();
    }

    public void AddGaze(PointF raw, FixationConfidence confidence)
    {
        if (!SelectionRequested || selectionGameWindow == IntPtr.Zero ||
            GetForegroundWindow() != selectionGameWindow) return;
        if (confidence is not (FixationConfidence.Medium or FixationConfidence.High) ||
            !float.IsFinite(raw.X) || !float.IsFinite(raw.Y))
        {
            ClearGaze();
            return;
        }
        long now = Stopwatch.GetTimestamp();
        lastGazeTicks = now;
        lastFixation = fixationDetector.Add(new FixationInput(now, raw.X, raw.Y, confidence)) ?? lastFixation;
    }

    public void ClearGaze()
    {
        fixationDetector.Complete();
        lastFixation = null;
        lastGazeTicks = 0;
        selectionSnapshot = null;
        aimFollow.Reset();
        selection.Reset();
    }

    private void ResetForAimChange(string? aimId)
    {
        selection.Reset();
        selectionSnapshot = null;
        aimFollow.Reset();
        selectionAimId = aimId;
    }

    public void SetRecording(bool active)
    {
        recording = active;
        toggle.Enabled = !active;
        if (active) DisableClicks();
        clickToggle.Enabled = SelectionRequested && !active;
        RefreshState();
    }

    public GameBridgeView()
    {
        timedClick = new TimedMouseClick(WindowsInput.SendMouseButton, message =>
        {
            Trace.TraceError(message);
            clickErrors.Enqueue(message);
        });
        Dock = DockStyle.Fill;
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 9, Padding = new Padding(16)
        };
        for (int i = 0; i < 8; i++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(new Label
        {
            Text = "Game bridge: receive UI snapshots and manual clicks over localhost; target clicks are opt-in.",
            AutoSize = true
        });
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        actions.Controls.AddRange([toggle, overlayToggle, selectionToggle, clickToggle]);
        layout.Controls.Add(actions);
        layout.Controls.Add(status);
        layout.Controls.Add(snapshotInfo);
        layout.Controls.Add(clickInfo);
        layout.Controls.Add(errorInfo);
        layout.Controls.Add(selectionInfo);
        layout.Controls.Add(diagnosticsToggle);
        nodes.Columns.Add("ID", 240);
        nodes.Columns.Add("Type", 180);
        nodes.Columns.Add("Screen rectangle (x, y, w, h)", 240);
        nodes.Columns.Add("Z", 50);
        nodes.Columns.Add("Enabled", 80);
        nodes.Columns.Add("Hovered", 80);
        nodes.Columns.Add("Flags", 220);
        layout.Controls.Add(nodes);
        Controls.Add(layout);

        toggle.Click += (_, _) => ToggleListener();
        overlayToggle.Click += (_, _) => ToggleOverlay();
        selectionToggle.Click += (_, _) => ToggleSelection();
        clickToggle.Click += (_, _) => ToggleClicks();
        diagnosticsToggle.Click += (_, _) => SetDiagnosticsVisible(!diagnosticsVisible);
        refreshTimer.Tick += (_, _) => RefreshState();
        RefreshState();
        foreach (Control control in new Control[] { toggle, overlayToggle, selectionToggle, clickToggle,
                     status, snapshotInfo, clickInfo, errorInfo, selectionInfo })
        {
            control.TextChanged += (_, _) => UiChanged?.Invoke(this, EventArgs.Empty);
            control.EnabledChanged += (_, _) => UiChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ToggleListener()
    {
        if (recording) return;
        if (bridge != null)
        {
            refreshTimer.Stop();
            SelectionRequested = false;
            DisableClicks();
            selectionGameWindow = IntPtr.Zero;
            ClearGaze();
            ReleaseSelectionHotkeys();
            bridge.Dispose();
            bridge = null;
            overlayRequested = false;
            overlay?.Dispose();
            overlay = null;
            selectionOverlay?.Dispose();
            selectionOverlay = null;
            overlayToggle.Text = "Show test overlay";
            overlayToggle.Enabled = false;
            selectionToggle.Enabled = false;
            clickToggle.Enabled = false;
            selectionToggle.Text = "Start Gaze Selection Overlay";
            displayedSnapshot = null;
            nodes.Items.Clear();
            DiagnosticsChanged?.Invoke(this, EventArgs.Empty);
            toggle.Text = "Start listening";
            RefreshState();
            return;
        }

        try
        {
            bridge = new GameBridge();
            toggle.Text = "Stop listening";
            overlayToggle.Enabled = true;
            selectionToggle.Enabled = true;
            refreshTimer.Start();
            RefreshState();
        }
        catch (SocketException ex)
        {
            MessageBox.Show(DialogOwner ?? this, $"Could not listen on localhost:{GameBridge.DefaultPort}: {ex.Message}",
                "Game bridge", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ToggleOverlay()
    {
        overlayRequested = !overlayRequested;
        overlayToggle.Text = overlayRequested ? "Hide test overlay" : "Show test overlay";
        if (!overlayRequested) overlay?.Hide();
        RefreshState();
    }

    private void ToggleSelection()
    {
        SelectionRequested = !SelectionRequested;
        selectionError = null;
        ClearGaze();
        selectionScreen = null;
        if (SelectionRequested) SelectionStarted?.Invoke();
        else
        {
            DisableClicks();
            selectionGameWindow = IntPtr.Zero;
            ReleaseSelectionHotkeys();
        }
        clickToggle.Enabled = SelectionRequested && !recording;
        selectionToggle.Text = SelectionRequested ? "Stop Gaze Selection Overlay" : "Start Gaze Selection Overlay";
        RefreshState();
    }

    private void ToggleClicks()
    {
        if (!SelectionRequested || recording) return;
        if (clicksRequested) DisableClicks();
        else
        {
            selectionError = null;
            clicksRequested = true;
            clickToggle.Text = "Disable target clicks";
        }
        RefreshState();
    }

    private void DisableClicks()
    {
        clicksRequested = false;
        aimFollow.Reset();
        clickToggle.Text = "Enable target clicks";
        ReleaseClickHotkeys();
    }

    private void ReleaseClickHotkeys()
    {
        if (!timedClick.Release(out string clickError)) ReportSelectionError(clickError);
        if (!IsHandleCreated) return;
        if (leftClickRegistered)
        {
            if (WindowsInput.UnregisterSelectionHotkey(Handle, LeftClickHotkey, out int error))
                leftClickRegistered = false;
            else ReportSelectionError($"Could not release {overlaySettings.GameLeftClickKey} (Windows error {error}). Restart the application.");
        }
        if (rightClickRegistered)
        {
            if (WindowsInput.UnregisterSelectionHotkey(Handle, RightClickHotkey, out int error))
                rightClickRegistered = false;
            else ReportSelectionError($"Could not release {overlaySettings.GameRightClickKey} (Windows error {error}). Restart the application.");
        }
    }

    private void ReleaseSelectionHotkeys()
    {
        if (!IsHandleCreated) return;
        ReleaseClickHotkeys();
        if (previousRegistered)
        {
            if (WindowsInput.UnregisterSelectionHotkey(Handle, PreviousHotkey, out int error))
                previousRegistered = false;
            else ReportSelectionError($"Could not release {overlaySettings.GameRotateLeftKey} (Windows error {error}). Restart the application.");
        }
        if (nextRegistered)
        {
            if (WindowsInput.UnregisterSelectionHotkey(Handle, NextHotkey, out int error))
                nextRegistered = false;
            else ReportSelectionError($"Could not release {overlaySettings.GameRotateRightKey} (Windows error {error}). Restart the application.");
        }
    }

    private void ReportSelectionError(string message)
    {
        selectionError = message;
        selectionInfo.Text = message;
        Trace.TraceError(message);
    }

    private void UpdateSelectionHotkeys(bool active)
    {
        if (!active)
        {
            ReleaseSelectionHotkeys();
            return;
        }
        if (!previousRegistered)
        {
            if (!WindowsInput.RegisterSelectionHotkey(Handle, PreviousHotkey, overlaySettings.GameRotateLeftKey, out int error))
            {
                StopSelectionForError($"Could not register {overlaySettings.GameRotateLeftKey} (Windows error {error}). Check for conflicting shortcuts.");
                return;
            }
            previousRegistered = true;
        }
        if (!nextRegistered)
        {
            if (!WindowsInput.RegisterSelectionHotkey(Handle, NextHotkey, overlaySettings.GameRotateRightKey, out int error))
            {
                StopSelectionForError($"Could not register {overlaySettings.GameRotateRightKey} (Windows error {error}). Check for conflicting shortcuts.");
                return;
            }
            nextRegistered = true;
        }
        if (!clicksRequested || recording)
        {
            ReleaseClickHotkeys();
            return;
        }
        if (!leftClickRegistered)
        {
            if (!WindowsInput.RegisterSelectionHotkey(Handle, LeftClickHotkey, overlaySettings.GameLeftClickKey, out int error, noRepeat: true))
            {
                StopClicksForError($"Could not register {overlaySettings.GameLeftClickKey} (Windows error {error}). Check for conflicting shortcuts.");
                return;
            }
            leftClickRegistered = true;
        }
        if (!rightClickRegistered)
        {
            if (!WindowsInput.RegisterSelectionHotkey(Handle, RightClickHotkey, overlaySettings.GameRightClickKey, out int error, noRepeat: true))
            {
                StopClicksForError($"Could not register {overlaySettings.GameRightClickKey} (Windows error {error}). Check for conflicting shortcuts.");
                return;
            }
            rightClickRegistered = true;
        }
    }

    private void StopClicksForError(string message)
    {
        DisableClicks();
        if (timedClick.IsPressed)
            message += " The mouse button could not be released; use a physical mouse to release it.";
        ReportSelectionError(leftClickRegistered || rightClickRegistered
            ? $"{message} A click shortcut could not be released; restart the application."
            : message);
    }

    private void StopSelectionForError(string message)
    {
        SelectionRequested = false;
        DisableClicks();
        clickToggle.Enabled = false;
        selectionGameWindow = IntPtr.Zero;
        ClearGaze();
        selectionToggle.Text = "Start Gaze Selection Overlay";
        ReportSelectionError(message);
        ReleaseSelectionHotkeys();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WindowsInput.HotkeyMessage &&
            (m.WParam.ToInt64() == LeftClickHotkey || m.WParam.ToInt64() == RightClickHotkey))
        {
            if (timedClick.IsPressed) return;
            string? shownId = selectionOverlay?.Visible == true ? selection.Current?.Node.Id : null;
            string? shownScreen = selectionScreen;
            RefreshState();
            if (shownId != null && clicksRequested && !recording && leftClickRegistered && rightClickRegistered &&
                selection.Current is SelectedCandidate selected && selected.Node.Id == shownId &&
                selectionScreen == shownScreen && TryGetGameForeground(out IntPtr foreground) &&
                foreground == selectionGameWindow && selectionSnapshot is GameSnapshot snapshot)
            {
                ClickCandidate(selected, snapshot, foreground, m.WParam.ToInt64() == RightClickHotkey);
            }
            else if (SelectionRequested && clicksRequested && !recording && IsGameForeground())
            {
                ReportSelectionError("Target changed or is not currently valid; no click was sent. Try again after it is highlighted.");
            }
            return;
        }
        if (m.Msg == WindowsInput.HotkeyMessage &&
            (m.WParam.ToInt64() == PreviousHotkey || m.WParam.ToInt64() == NextHotkey))
        {
            if (timedClick.IsPressed) return;
            RefreshState();
            if (SelectionRequested && previousRegistered && nextRegistered && IsGameForeground())
            {
                selection.Rotate(m.WParam.ToInt64() == PreviousHotkey ? -1 : 1);
                RefreshState();
            }
            return;
        }
        base.WndProc(ref m);
    }

    private void ClickCandidate(SelectedCandidate selected, GameSnapshot snapshot, IntPtr gameWindow, bool right)
    {
        if (!MoveToCandidate(selected, snapshot, gameWindow, out NativeRectangle bounds, out Point point)) return;
        long now = Stopwatch.GetTimestamp();
        if (!IsCurrentTarget(snapshot, selected.Node, point, now) ||
            lastGazeTicks == 0 || (now - lastGazeTicks) / (double)Stopwatch.Frequency > 0.2)
        {
            ReportSelectionError("Game or gaze data changed after moving the cursor; no click was sent.");
            return;
        }
        if (!GetWindowRect(gameWindow, out NativeRectangle currentBounds))
        {
            StopClicksForError($"Could not recheck the game window (Windows error {Marshal.GetLastWin32Error()}); no click was sent.");
            return;
        }
        if (bounds.Left != currentBounds.Left || bounds.Top != currentBounds.Top ||
            bounds.Right != currentBounds.Right || bounds.Bottom != currentBounds.Bottom ||
            GetForegroundWindow() != gameWindow)
        {
            ReportSelectionError("Game window changed after moving the cursor; no click was sent.");
            return;
        }
        if (!timedClick.TryStart(right, out string clickError))
        {
            StopClicksForError(clickError);
            return;
        }
        selectionError = null;
        selection.Reset();
        RefreshState();
    }

    private bool MoveToCandidate(SelectedCandidate selected, GameSnapshot snapshot, IntPtr gameWindow,
        out NativeRectangle bounds, out Point point)
    {
        bounds = default;
        if (!CandidateClick.TryGetPoint(selected.Node, snapshot, Screen.AllScreens.Select(screen => screen.Bounds), out point))
        {
            ReportSelectionError("No unambiguous visible point is available for the selected target; no action was sent.");
            return false;
        }
        if (!GetWindowRect(gameWindow, out bounds))
        {
            StopClicksForError($"Could not check the game window (Windows error {Marshal.GetLastWin32Error()}); no action was sent.");
            return false;
        }
        if (point.X < bounds.Left || point.X >= bounds.Right || point.Y < bounds.Top || point.Y >= bounds.Bottom)
        {
            ReportSelectionError("Selected target is outside the current game window; no action was sent.");
            return false;
        }
        if (GetForegroundWindow() != gameWindow ||
            !IsCurrentTarget(snapshot, selected.Node, point, Stopwatch.GetTimestamp()))
        {
            ReportSelectionError("Game focus or target changed; no action was sent.");
            return false;
        }
        if (!WindowsInput.SetCursorPosition(point.X, point.Y, out int error))
        {
            StopClicksForError($"Could not move the cursor to the selected target (Windows error {error}); no click was sent.");
            return false;
        }
        if (!WindowsInput.GetCursorPosition(out Point actual, out error))
        {
            StopClicksForError($"Could not verify the cursor position (Windows error {error}); no click was sent.");
            return false;
        }
        if (actual != point)
        {
            StopClicksForError("Windows moved the cursor to a different position; no click was sent.");
            return false;
        }
        if (GetForegroundWindow() != gameWindow)
        {
            ReportSelectionError("Game lost focus after moving the cursor; no click was sent.");
            return false;
        }
        return true;
    }

    private bool IsCurrentTarget(GameSnapshot snapshot, GameNode target, Point point, long now)
    {
        GameBridgeState? current = bridge?.State;
        return current?.Snapshot is GameSnapshot latest && current.LastSnapshotTicks != 0 &&
            (now - current.LastSnapshotTicks) / (double)Stopwatch.Frequency <= 0.5 &&
            CandidateClick.MatchesCurrent(snapshot, target, point, latest,
                Screen.AllScreens.Select(screen => screen.Bounds));
    }

    private void RefreshState()
    {
        if (clickErrors.TryDequeue(out string? clickError))
            StopClicksForError(clickError);
        if (bridge == null)
        {
            status.Text = $"Not listening. Start the receiver on 127.0.0.1:{GameBridge.DefaultPort}.";
            snapshotInfo.Text = "No game snapshot.";
            clickInfo.Text = "No click received.";
            errorInfo.Text = "";
            selectionInfo.Text = selectionError ?? "Gaze selection overlay off.";
            return;
        }

        GameBridgeState current = bridge.State;
        long now = Stopwatch.GetTimestamp();
        double age = current.LastSnapshotTicks == 0 ? double.PositiveInfinity :
            (now - current.LastSnapshotTicks) / (double)Stopwatch.Frequency;
        string connection = current.LastSnapshotTicks == 0 ? "Waiting for a game snapshot" :
            age <= 2 ? "Receiving snapshots" : $"Snapshot stale ({age:F1} s old)";
        bool foreground = TryGetGameForeground(out IntPtr gameWindow);
        bool selectionReady = SelectionRequested && foreground && current.Snapshot != null && age <= 0.5;
        UpdateSelectionHotkeys(selectionReady);
        selectionReady &= SelectionRequested && previousRegistered && nextRegistered;
        if (!selectionReady)
        {
            selectionGameWindow = IntPtr.Zero;
            selectionScreen = null;
            selectionAimId = null;
            ClearGaze();
        }
        else
        {
            selectionGameWindow = gameWindow;
            if (!string.Equals(selectionScreen, current.Snapshot!.Screen, StringComparison.Ordinal))
            {
                ClearGaze();
                selectionScreen = current.Snapshot.Screen;
                selectionAimId = current.Snapshot.Aim?.Id;
            }
            else if (!string.Equals(selectionAimId, current.Snapshot.Aim?.Id, StringComparison.Ordinal))
                ResetForAimChange(current.Snapshot.Aim?.Id);
            Fixation? gaze = fixationDetector.Current ?? lastFixation;
            if (lastGazeTicks == 0 || (now - lastGazeTicks) / (double)Stopwatch.Frequency > 0.2)
                ClearGaze();
            else if (gaze is not Fixation fix ||
                ((now - fix.EndTicks) / (double)Stopwatch.Frequency > 0.5 && selection.Current?.Manual != true))
                selection.Reset();
            else if (current.Snapshot.Aim is { IsSupported: false })
            {
                selection.Reset();
            }
            else
            {
                GameSnapshot rankedSnapshot = current.Snapshot.Aim is GameAim aim
                    ? current.Snapshot with { Nodes = aim.Targets }
                    : current.Snapshot;
                selection.Update(rankedSnapshot, gaze);
                selectionSnapshot = current.Snapshot;
            }
        }
        bool showOverlay = overlayRequested && current.Snapshot != null && age <= 2 && foreground;
        if (showOverlay)
        {
            overlay ??= new GameBridgeOverlay();
            GameClick? recentClick = current.LastClickTicks != 0 &&
                (now - current.LastClickTicks) / (double)Stopwatch.Frequency <= 5
                ? current.LastClick : null;
            if (now >= nextDebugOverlayUpdate || !overlay.Visible)
            {
                overlay.UpdateSnapshot(current.Snapshot!, recentClick);
                nextDebugOverlayUpdate = now + Stopwatch.Frequency / 10;
            }
            if (!overlay.Visible) overlay.Show();
        }
        else overlay?.Hide();
        if (selectionReady && current.Snapshot is GameSnapshot activeSnapshot &&
            selection.Current is SelectedCandidate activeSelection)
        {
            try
            {
                selectionOverlay ??= new SelectionOverlay();
                selectionOverlay.UpdateSelection(activeSelection, activeSnapshot.Window, overlaySettings);
            }
            catch (Exception ex) when (ex is Win32Exception or ExternalException or ArgumentException or InvalidOperationException)
            {
                selectionOverlay?.Hide();
                StopSelectionForError($"Could not display the selection overlay: {ex.Message}");
                selectionReady = false;
            }
        }
        else selectionOverlay?.Hide();
        if (current.Snapshot is GameSnapshot targetSnapshot)
        {
            bool followActive = selectionReady && clicksRequested && !recording && !timedClick.IsPressed && leftClickRegistered &&
                rightClickRegistered && ReferenceEquals(selectionSnapshot, targetSnapshot) && selectionOverlay?.Visible == true;
            SelectedCandidate? target = selection.Current;
            AimMoveDecision decision = aimFollow.Plan(targetSnapshot, target, followActive,
                Screen.AllScreens.Select(screen => screen.Bounds), out Point targetPoint);
            if (decision == AimMoveDecision.InvalidTarget)
                ReportSelectionError("Selected enemy is outside the visible game window or displays; the cursor was not moved.");
            else if (decision == AimMoveDecision.Move && target != null)
            {
                if (MoveToCandidate(target, targetSnapshot, gameWindow, out _, out _))
                {
                    aimFollow.Moved(target.Node.Id, targetPoint);
                    selectionError = null;
                }
            }
        }
        else aimFollow.Reset();
        string overlayStatus = !overlayRequested ? "" :
            showOverlay ? " | Overlay visible" : " | Overlay waiting for fresh data and focused game";
        status.Text = $"{connection} | localhost:{bridge.Port} | Snapshots: {current.Snapshots} | " +
            $"Clicks: {current.Clicks} | Invalid: {current.InvalidMessages}{overlayStatus}";
        errorInfo.Text = current.Error == null ? "" : $"Receiver / message error: {current.Error}";
        selectionInfo.Text = selectionError ?? (!SelectionRequested ? "Gaze selection overlay off." :
            !selectionReady ? "Gaze selection: waiting for focused game and fresh snapshot." :
            current.Snapshot?.Aim is GameAim { IsSupported: false } unsupported
                ? $"Card aiming for {unsupported.TargetType} is not supported; no target action will be sent." :
            current.Snapshot?.Aim is GameAim { Targets.Length: 0 }
                ? "No valid visible card target or play zone is available." :
            selection.Current is SelectedCandidate selected
                ? $"Gaze selection: {selected.Node.Id} ({overlaySettings.GameRotateLeftKey}/{overlaySettings.GameRotateRightKey}; " +
                    (clicksRequested ? $"{overlaySettings.GameLeftClickKey} left / {overlaySettings.GameRightClickKey} right)." : "target clicks disabled).")
                : "Gaze selection: waiting for a stable, valid gaze.");
        if (current.Snapshot is GameSnapshot snapshot)
        {
            GameWindow window = snapshot.Window;
            snapshotInfo.Text = $"Screen: {snapshot.Screen} | Window: {window.X}, {window.Y}, " +
                $"{window.Width} × {window.Height} | Scale: {window.Scale:F2} | Elements: {snapshot.Nodes.Length}";
            if (diagnosticsVisible && !ReferenceEquals(snapshot, displayedSnapshot) && now >= nextDiagnosticsUpdate)
            {
                nodes.BeginUpdate();
                try
                {
                    for (int i = 0; i < snapshot.Nodes.Length; i++)
                    {
                        GameNode node = snapshot.Nodes[i];
                        string[] values = [node.Id, node.Class,
                            string.Join(", ", node.Rect.Select(value => value.ToString("0.##"))),
                            node.Z.ToString(), node.Enabled ? "Yes" : "No",
                            node.Hovered ? "Yes" : "No", node.Flags?.GetRawText() ?? ""];
                        if (i >= nodes.Items.Count) nodes.Items.Add(new ListViewItem(values));
                        else
                        {
                            ListViewItem item = nodes.Items[i];
                            for (int column = 0; column < values.Length; column++)
                                if (item.SubItems[column].Text != values[column])
                                    item.SubItems[column].Text = values[column];
                        }
                    }
                    while (nodes.Items.Count > snapshot.Nodes.Length)
                        nodes.Items.RemoveAt(nodes.Items.Count - 1);
                    displayedSnapshot = snapshot;
                    nextDiagnosticsUpdate = now + Stopwatch.Frequency / 4;
                }
                finally { nodes.EndUpdate(); }
                DiagnosticsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        if (current.LastClick is GameClick click)
            clickInfo.Text = $"Last click: {click.Button} at {click.Cursor[0]:0.##}, {click.Cursor[1]:0.##} | " +
                $"Element: {click.NodeId ?? "(none)"} | Screen: {click.Screen} | " +
                $"Gesture: {(click.IsDrag == true ? "drag" : click.IsDrag == false ? "click" : "unknown")}";
    }

    private static bool IsGameForeground() => TryGetGameForeground(out _);

    private static bool TryGetGameForeground(out IntPtr window)
    {
        window = GetForegroundWindow();
        if (window == IntPtr.Zero || GetWindowThreadProcessId(window, out uint processId) == 0) return false;
        try
        {
            using Process process = Process.GetProcessById((int)processId);
            return string.Equals(process.ProcessName, "SlayTheSpire2", StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRectangle { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr window, out NativeRectangle rectangle);

    protected override void OnHandleDestroyed(EventArgs e)
    {
        ReleaseSelectionHotkeys();
        selectionGameWindow = IntPtr.Zero;
        ClearGaze();
        base.OnHandleDestroyed(e);
        previousRegistered = nextRegistered = leftClickRegistered = rightClickRegistered = false;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            refreshTimer.Stop();
            SelectionRequested = false;
            ReleaseSelectionHotkeys();
            timedClick.Dispose();
            ClearGaze();
            refreshTimer.Dispose();
            overlay?.Dispose();
            overlay = null;
            selectionOverlay?.Dispose();
            selectionOverlay = null;
            bridge?.Dispose();
            bridge = null;
        }
        base.Dispose(disposing);
    }

    private sealed class BufferedListView : ListView
    {
        public BufferedListView() => DoubleBuffered = true;
    }
}
