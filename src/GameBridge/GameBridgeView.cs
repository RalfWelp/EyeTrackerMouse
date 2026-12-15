using System.ComponentModel;
using System.Net.Sockets;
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
    private readonly GameBridgeController controller;
    private readonly GameBridgeRuntime runtime;
    private readonly GameBridgeSelectionController selection;
    private readonly GameSelectionHotkeyWindow hotkeyWindow;
    private bool SelectionRequested => selection.SelectionRequested;
    internal event EventHandler? UiChanged;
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
    public void SetSettings(AppSettings settings)
    {
        bool hotkeysChanged = controller.SetSettings(settings, hotkeyWindow.Handle);
        if (hotkeysChanged && SelectionRequested) RefreshState();
        else SyncSelectionControls();
    }

    internal GameBridgeView(GameBridgeController controller, GameBridgeRuntime runtime, GameSelectionHotkeyWindow hotkeyWindow)
    {
        this.controller = controller;
        this.runtime = runtime;
        selection = controller.Selection;
        this.hotkeyWindow = hotkeyWindow;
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
        diagnosticsToggle.Click += (_, _) => controller.SetDiagnosticsVisible(!controller.DiagnosticsVisible);
        SyncControllerState();
        SyncDiagnostics();
        controller.StateChanged += OnControllerStateChanged;
        controller.DiagnosticsChanged += OnDiagnosticsChanged;
        runtime.Updated += OnRuntimeUpdated;
        foreach (Control control in new Control[] { toggle, overlayToggle, selectionToggle, clickToggle,
                     status, snapshotInfo, clickInfo, errorInfo, selectionInfo })
        {
            control.TextChanged += (_, _) => UiChanged?.Invoke(this, EventArgs.Empty);
            control.EnabledChanged += (_, _) => UiChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnControllerStateChanged(object? sender, EventArgs e) => SyncControllerState();

    private void OnDiagnosticsChanged(object? sender, EventArgs e) => SyncDiagnostics();
    private void OnRuntimeUpdated(object? sender, EventArgs e) => RenderState();

    private void SyncDiagnostics()
    {
        diagnosticsToggle.Text = controller.DiagnosticsVisible ? "Hide element list" : "Show element list";
        nodes.Visible = controller.DiagnosticsVisible;
        GameNode[] currentNodes = controller.DiagnosticsSnapshot?.Nodes ?? [];
        nodes.BeginUpdate();
        try
        {
            for (int i = 0; i < currentNodes.Length; i++)
            {
                GameNode node = currentNodes[i];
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
            while (nodes.Items.Count > currentNodes.Length) nodes.Items.RemoveAt(nodes.Items.Count - 1);
        }
        finally { nodes.EndUpdate(); }
    }

    private void SyncControllerState()
    {
        bool listening = controller.ActiveBridge != null;
        toggle.Enabled = !selection.Recording;
        toggle.Text = listening ? "Stop listening" : "Start listening";
        overlayToggle.Enabled = listening;
        overlayToggle.Text = controller.OverlayRequested ? "Hide test overlay" : "Show test overlay";
        selectionToggle.Enabled = listening && hotkeyWindow.Handle != IntPtr.Zero;
        RenderState();
    }

    private void ToggleListener()
    {
        if (selection.Recording) return;
        if (controller.ActiveBridge != null)
        {
            controller.Stop();
            return;
        }

        try
        {
            controller.Start();
        }
        catch (SocketException ex) when (controller.ActiveBridge == null)
        {
            MessageBox.Show(DialogOwner ?? this, $"Could not listen on localhost:{GameBridge.DefaultPort}: {ex.Message}",
                "Game bridge", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ToggleOverlay()
    {
        controller.ToggleOverlay();
    }

    private void ToggleSelection()
    {
        controller.ToggleSelection();
    }

    private void ToggleClicks()
    {
        controller.ToggleClicks();
    }

    private void SyncSelectionControls()
    {
        bool hotkeysAvailable = hotkeyWindow.Handle != IntPtr.Zero;
        selectionToggle.Enabled = controller.ActiveBridge != null && hotkeysAvailable;
        clickToggle.Enabled = controller.ActiveBridge != null && hotkeysAvailable &&
            SelectionRequested && !selection.Recording;
        clickToggle.Text = selection.ClicksRequested ? "Disable target clicks" : "Enable target clicks";
        selectionToggle.Text = SelectionRequested ? "Stop Gaze Selection Overlay" : "Start Gaze Selection Overlay";
        if (selection.Error != null) selectionInfo.Text = selection.Error;
    }

    private void RefreshState() => runtime.Refresh();

    private void RenderState()
    {
        SyncSelectionControls();
        if (controller.ActiveBridge is not GameBridge bridge)
        {
            status.Text = $"Not listening. Start the receiver on 127.0.0.1:{GameBridge.DefaultPort}.";
            snapshotInfo.Text = "No game snapshot.";
            clickInfo.Text = "No click received.";
            errorInfo.Text = "";
            selectionInfo.Text = selection.Error ?? "Gaze selection overlay off.";
            return;
        }

        GameBridgeStatus bridgeStatus = runtime.Status
            ?? throw new InvalidOperationException("The game listener has not been refreshed.");
        GameBridgeState current = bridgeStatus.State;
        double age = bridgeStatus.SnapshotAgeSeconds;
        string connection = current.LastSnapshotTicks == 0 ? "Waiting for a game snapshot" :
            age <= 2 ? "Receiving snapshots" : $"Snapshot stale ({age:F1} s old)";
        bool selectionReady = runtime.SelectionReady;
        bool showOverlay = bridgeStatus.ShowOverlay;
        string overlayStatus = !controller.OverlayRequested ? "" :
            showOverlay ? " | Overlay visible" : " | Overlay waiting for fresh data and focused game";
        status.Text = $"{connection} | localhost:{bridge.Port} | Snapshots: {current.Snapshots} | " +
            $"Clicks: {current.Clicks} | Invalid: {current.InvalidMessages}{overlayStatus}";
        errorInfo.Text = current.Error == null ? "" : $"Receiver / message error: {current.Error}";
        selectionInfo.Text = selection.Error ?? (!SelectionRequested ? "Gaze selection overlay off." :
            !selectionReady ? "Gaze selection: waiting for focused game and fresh snapshot." :
            current.Snapshot?.Aim is GameAim { IsSupported: false } unsupported
                ? $"Card aiming for {unsupported.TargetType} is not supported; no target action will be sent." :
            current.Snapshot?.Aim is GameAim { Targets.Length: 0 }
                ? "No valid visible card target or play zone is available." :
            selection.Current is SelectedCandidate selected
                ? $"Gaze selection: {selected.Node.Id} ({controller.Settings.GameRotateLeftKey}/{controller.Settings.GameRotateRightKey}; " +
                    (selection.ClicksRequested ? $"{controller.Settings.GameLeftClickKey} left / {controller.Settings.GameRightClickKey} right)." : "target clicks disabled).")
                : "Gaze selection: waiting for a stable, valid gaze.");
        if (current.Snapshot is GameSnapshot snapshot)
        {
            GameWindow window = snapshot.Window;
            snapshotInfo.Text = $"Screen: {snapshot.Screen} | Window: {window.X}, {window.Y}, " +
                $"{window.Width} × {window.Height} | Scale: {window.Scale:F2} | Elements: {snapshot.Nodes.Length}";
        }
        if (current.LastClick is GameClick click)
            clickInfo.Text = $"Last click: {click.Button} at {click.Cursor[0]:0.##}, {click.Cursor[1]:0.##} | " +
                $"Element: {click.NodeId ?? "(none)"} | Screen: {click.Screen} | " +
                $"Gesture: {(click.IsDrag == true ? "drag" : click.IsDrag == false ? "click" : "unknown")}";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            controller.StateChanged -= OnControllerStateChanged;
            controller.DiagnosticsChanged -= OnDiagnosticsChanged;
            runtime.Updated -= OnRuntimeUpdated;
            selection.StopSelection(hotkeyWindow.Handle);
            runtime.Refresh();
        }
        base.Dispose(disposing);
    }

    private sealed class BufferedListView : ListView
    {
        public BufferedListView() => DoubleBuffered = true;
    }
}
