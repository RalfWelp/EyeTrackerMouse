using System.Diagnostics;
using System.Net.Sockets;

namespace EyeTrackerMouse;

internal sealed class GameBridgeView : UserControl
{
    private readonly Button toggle = new() { Text = "Start listening", AutoSize = true };
    private readonly Label status = new() { AutoSize = true };
    private readonly Label snapshotInfo = new() { AutoSize = true };
    private readonly Label clickInfo = new() { AutoSize = true };
    private readonly Label errorInfo = new() { AutoSize = true, MaximumSize = new Size(1000, 0) };
    private readonly ListView nodes = new()
    {
        Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true,
        GridLines = true, HideSelection = false
    };
    private readonly System.Windows.Forms.Timer refreshTimer = new() { Interval = 250 };
    private GameBridge? bridge;
    private GameSnapshot? displayedSnapshot;

    public GameBridgeView()
    {
        Dock = DockStyle.Fill;
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new Padding(16)
        };
        for (int i = 0; i < 6; i++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(new Label
        {
            Text = "Game bridge (passive): receive UI snapshots and manual clicks over localhost.",
            AutoSize = true
        });
        layout.Controls.Add(toggle);
        layout.Controls.Add(status);
        layout.Controls.Add(snapshotInfo);
        layout.Controls.Add(clickInfo);
        layout.Controls.Add(errorInfo);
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
        refreshTimer.Tick += (_, _) => RefreshState();
        RefreshState();
    }

    private void ToggleListener()
    {
        if (bridge != null)
        {
            refreshTimer.Stop();
            bridge.Dispose();
            bridge = null;
            displayedSnapshot = null;
            nodes.Items.Clear();
            toggle.Text = "Start listening";
            RefreshState();
            return;
        }

        try
        {
            bridge = new GameBridge();
            toggle.Text = "Stop listening";
            refreshTimer.Start();
            RefreshState();
        }
        catch (SocketException ex)
        {
            MessageBox.Show(this, $"Could not listen on localhost:{GameBridge.DefaultPort}: {ex.Message}",
                "Game bridge", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void RefreshState()
    {
        if (bridge == null)
        {
            status.Text = $"Not listening. Start the receiver on 127.0.0.1:{GameBridge.DefaultPort}.";
            snapshotInfo.Text = "No game snapshot.";
            clickInfo.Text = "No click received.";
            errorInfo.Text = "";
            return;
        }

        GameBridgeState current = bridge.State;
        double age = current.LastSnapshotTicks == 0 ? double.PositiveInfinity :
            (Stopwatch.GetTimestamp() - current.LastSnapshotTicks) / (double)Stopwatch.Frequency;
        string connection = current.LastSnapshotTicks == 0 ? "Waiting for a game snapshot" :
            age <= 2 ? "Receiving snapshots" : $"Snapshot stale ({age:F1} s old)";
        status.Text = $"{connection} | localhost:{bridge.Port} | Snapshots: {current.Snapshots} | " +
            $"Clicks: {current.Clicks} | Invalid: {current.InvalidMessages}";
        errorInfo.Text = current.Error == null ? "" : $"Receiver / message error: {current.Error}";
        if (current.Snapshot is GameSnapshot snapshot)
        {
            GameWindow window = snapshot.Window;
            snapshotInfo.Text = $"Screen: {snapshot.Screen} | Window: {window.X}, {window.Y}, " +
                $"{window.Width} × {window.Height} | Scale: {window.Scale:F2} | Elements: {snapshot.Nodes.Length}";
            if (!ReferenceEquals(snapshot, displayedSnapshot))
            {
                nodes.BeginUpdate();
                try
                {
                    nodes.Items.Clear();
                    foreach (GameNode node in snapshot.Nodes)
                    {
                        var item = new ListViewItem(node.Id);
                        item.SubItems.Add(node.Class);
                        item.SubItems.Add(string.Join(", ", node.Rect.Select(value => value.ToString("0.##"))));
                        item.SubItems.Add(node.Z.ToString());
                        item.SubItems.Add(node.Enabled ? "Yes" : "No");
                        item.SubItems.Add(node.Hovered ? "Yes" : "No");
                        item.SubItems.Add(node.Flags?.GetRawText() ?? "");
                        nodes.Items.Add(item);
                    }
                    displayedSnapshot = snapshot;
                }
                finally { nodes.EndUpdate(); }
            }
        }
        if (current.LastClick is GameClick click)
            clickInfo.Text = $"Last click: {click.Button} at {click.Cursor[0]:0.##}, {click.Cursor[1]:0.##} | " +
                $"Element: {click.NodeId ?? "(none)"} | Screen: {click.Screen}";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            refreshTimer.Stop();
            refreshTimer.Dispose();
            bridge?.Dispose();
            bridge = null;
        }
        base.Dispose(disposing);
    }
}
