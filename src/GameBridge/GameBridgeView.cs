using System.ComponentModel;
using System.Net.Sockets;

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
        else RenderState();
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

    private void RefreshState() => runtime.Refresh();

    private void RenderState()
    {
        GameBridgeDisplayState state = GameBridgeDisplayState.Create(controller, runtime, hotkeyWindow);
        toggle.Text = state.ListenerText;
        overlayToggle.Text = state.OverlayText;
        selectionToggle.Text = state.SelectionText;
        clickToggle.Text = state.ClickText;
        toggle.Enabled = state.ListenerAvailable;
        overlayToggle.Enabled = state.OverlayAvailable;
        selectionToggle.Enabled = state.SelectionAvailable;
        clickToggle.Enabled = state.ClickAvailable;
        status.Text = state.ConnectionStatus;
        snapshotInfo.Text = state.SnapshotStatus;
        clickInfo.Text = state.ClickStatus;
        errorInfo.Text = state.ErrorStatus;
        selectionInfo.Text = state.SelectionStatus;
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
