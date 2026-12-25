using EyeTrackerMouse.Targeting;

namespace EyeTrackerMouse;

internal sealed class WindowsGameBridgeOverlayFactory : IGameBridgeOverlayFactory
{
    public IGameBridgeOverlay CreateDebugOverlay() => new GameBridgeOverlay();
    public ISelectionOverlay CreateSelectionOverlay() => new SelectionOverlay();
}

internal sealed class GameBridgeOverlay : Form, IGameBridgeOverlay
{
    private static readonly Color TransparentColor = Color.Magenta;
    private GameSnapshot? snapshot;
    private GameClick? click;
    private SelectedCandidate? selection;
    private IReadOnlyList<OverlayProbe> probes = [];
    private string? status;
    private long dataTicks;
    private readonly OverlayTiming timing = new(System.Diagnostics.Stopwatch.Frequency);
    private const float ProbeRadius = 4;

    public GameBridgeOverlay()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = TransparentColor;
        TransparencyKey = TransparentColor;
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            const int transparent = 0x20;
            const int toolWindow = 0x80;
            const int noActivate = 0x08000000;
            var parameters = base.CreateParams;
            parameters.ExStyle |= transparent | toolWindow | noActivate;
            return parameters;
        }
    }

    public void UpdateSnapshot(GameSnapshot next, GameClick? lastClick, SelectedCandidate? selected = null,
        IReadOnlyList<OverlayProbe>? nextProbes = null, long nextDataTicks = 0, string? nextStatus = null)
    {
        probes = nextProbes ?? [];
        status = nextStatus;
        dataTicks = nextDataTicks;
        Rectangle bounds = SystemInformation.VirtualScreen;
        if (Bounds != bounds) Bounds = bounds;
        snapshot = next;
        click = lastClick != null && lastClick.Screen == next.Screen ? lastClick : null;
        selection = selected;
        Invalidate();
    }

    internal static RectangleF ToOverlayRectangle(double[] screenRectangle, Point origin) =>
        new((float)(screenRectangle[0] - origin.X), (float)(screenRectangle[1] - origin.Y),
            (float)screenRectangle[2], (float)screenRectangle[3]);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (snapshot == null) return;
        long paintStart = System.Diagnostics.Stopwatch.GetTimestamp();

        using var enabledPen = new Pen(Color.Lime, 1);
        using var disabledPen = new Pen(Color.Gray, 1);
        using var hoveredPen = new Pen(Color.Yellow, 1);
        using var clickedPen = new Pen(Color.Cyan, 1);
        foreach (GameNode node in snapshot.Nodes.Concat(snapshot.Aim?.Targets ?? []))
        {
            RectangleF rectangle = ToOverlayRectangle(node.Rect, Bounds.Location);
            if (!float.IsFinite(rectangle.X) || !float.IsFinite(rectangle.Y) ||
                !float.IsFinite(rectangle.Width) || !float.IsFinite(rectangle.Height) ||
                !rectangle.IntersectsWith(ClientRectangle)) continue;
            bool clicked = click?.NodeId == node.Id;
            Pen pen = clicked ? clickedPen : node.Hovered ? hoveredPen : node.Enabled ? enabledPen : disabledPen;
            e.Graphics.DrawRectangle(pen, rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height);
            if (clicked || node.Hovered)
            {
                string text = $"{(clicked ? "Click" : "Hover")}: {node.Class} [{node.Id}]";
                var location = new Point(
                    (int)Math.Clamp(rectangle.Left, 0, Math.Max(0, ClientSize.Width - 1)),
                    (int)Math.Clamp(rectangle.Top, 0, Math.Max(0, ClientSize.Height - 1)));
                TextRenderer.DrawText(e.Graphics, text, Font, location, pen.Color, Color.Black,
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            }
        }
        if (probes.Count > 0) DrawProbes(e.Graphics);
        if (selection is SelectedCandidate selected)
        {
            RectangleF rectangle = ToOverlayRectangle(selected.Node.Rect, Bounds.Location);
            if (rectangle.IntersectsWith(ClientRectangle))
            {
                using var selectionPen = new Pen(Color.OrangeRed, 4);
                e.Graphics.DrawRectangle(selectionPen, rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height);
                var location = new Point(
                    (int)Math.Clamp(rectangle.Left, 0, Math.Max(0, ClientSize.Width - 1)),
                    (int)Math.Clamp(rectangle.Top + 16, 0, Math.Max(0, ClientSize.Height - 1)));
                TextRenderer.DrawText(e.Graphics, $"Selection: {selected.Node.Class} [{selected.Node.Id}]",
                    Font, location, Color.OrangeRed, Color.Black,
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            }
        }
        if (dataTicks > 0) DrawTiming(e.Graphics, paintStart);
    }

    // Timing line (top left): last second's paint rate, data age at paint and paint time,
    // then the profile's status (DRG: the gaze offset). The paint time covers everything drawn before this line.
    private void DrawTiming(Graphics graphics, long paintStart)
    {
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        timing.Add(now, dataTicks, now - paintStart);
        if (timing.Last is not OverlayTimingSummary summary) return;
        // Further status lines (DRG: aim mode and lock) go below the first.
        string[] lines = (status is null ? summary.Label() : $"{summary.Label()} | {status}").Split('\n');
        int y = 8;
        foreach (string line in lines)
        {
            TextRenderer.DrawText(graphics, line, Font, new Point(8, y), Color.White, Color.Black,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            y += Font.Height + 2;
        }
    }

    // Ray target points: filled green when free, red when blocked; label under the box.
    private void DrawProbes(Graphics graphics)
    {
        using var freeBrush = new SolidBrush(Color.Lime);
        using var blockedBrush = new SolidBrush(Color.Red);
        using var outline = new Pen(Color.Black, 1);
        foreach (OverlayProbe probe in probes)
        {
            foreach (OverlayProbePoint point in probe.Points)
            {
                float x = (float)(point.X - Bounds.X), y = (float)(point.Y - Bounds.Y);
                if (!float.IsFinite(x) || !float.IsFinite(y)) continue;
                var dot = new RectangleF(x - ProbeRadius, y - ProbeRadius, 2 * ProbeRadius, 2 * ProbeRadius);
                graphics.FillEllipse(point.Free ? freeBrush : blockedBrush, dot);
                graphics.DrawEllipse(outline, dot);
            }
            RectangleF box = ToOverlayRectangle(probe.Rect, Bounds.Location);
            if (!float.IsFinite(box.Left) || !float.IsFinite(box.Bottom)) continue;
            var location = new Point(
                (int)Math.Clamp(box.Left, 0, Math.Max(0, ClientSize.Width - 1)),
                (int)Math.Clamp(box.Bottom + 2, 0, Math.Max(0, ClientSize.Height - 16)));
            TextRenderer.DrawText(graphics, probe.Label, Font, location, Color.White, Color.Black,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }
    }
}
