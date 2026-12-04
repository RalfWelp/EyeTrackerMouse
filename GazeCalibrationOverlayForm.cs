namespace EyeTrackerMouse;

internal sealed class GazeCalibrationOverlayForm : Form
{
    private PointF? rawGaze;
    private PointF? correctedGaze;
    private int selectedPoint = -1;
    private string trackingMessage = "Waiting for fresh gaze data.";
    private bool aborting;

    public GazeCalibrationOverlayForm(Screen screen)
    {
        Text = "Gaze calibration overlay test";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = screen.Bounds;
        ShowInTaskbar = false;
        KeyPreview = true;
        BackColor = Color.White;
        DoubleBuffered = true;
        Cursor = Cursors.Cross;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                DialogResult = DialogResult.Cancel;
            }
        };
        MouseClick += OnPointClick;
    }

    public void UpdateGaze(PointF raw, PointF corrected)
    {
        rawGaze = raw;
        correctedGaze = corrected;
        string outsideScreen = Bounds.Contains(Point.Round(raw)) ? "" : "    Outside calibrated screen: no correction";
        trackingMessage = $"Raw: {raw.X:F0}, {raw.Y:F0}    Corrected: {corrected.X:F0}, {corrected.Y:F0}{outsideScreen}";
        Invalidate();
    }

    public void ClearGaze(string message)
    {
        if (rawGaze == null && correctedGaze == null && trackingMessage == message) return;
        rawGaze = null;
        correctedGaze = null;
        trackingMessage = message;
        Invalidate();
    }

    public void Abort(string reason)
    {
        if (aborting) return;
        aborting = true;
        MessageBox.Show(this, reason, "Gaze calibration overlay test", MessageBoxButtons.OK, MessageBoxIcon.Error);
        DialogResult = DialogResult.Cancel;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var font = new Font(Font.FontFamily, 11, FontStyle.Bold);
        e.Graphics.DrawString("Gaze calibration overlay test  |  Orange cross: raw  |  Green ring: corrected  |  Click point to highlight  |  Esc: close",
            font, Brushes.Black, new PointF(10, 10));
        e.Graphics.DrawString(trackingMessage, Font, Brushes.Black, new PointF(10, 32));
        for (int i = 0; i < CalibrationGrid.PointCount; i++)
            CalibrationGrid.DrawPoint(e.Graphics, CalibrationGrid.PointPosition(ClientSize, i),
                i == selectedPoint ? Color.MediumPurple : Color.RoyalBlue);

        if (correctedGaze is PointF corrected)
        {
            Point position = PointToClient(Point.Round(corrected));
            using var pen = new Pen(Color.ForestGreen, 4);
            e.Graphics.DrawEllipse(pen, position.X - 20, position.Y - 20, 40, 40);
        }
        if (rawGaze is PointF raw)
        {
            Point position = PointToClient(Point.Round(raw));
            using var pen = new Pen(Color.OrangeRed, 4);
            e.Graphics.DrawLine(pen, position.X - 10, position.Y, position.X + 10, position.Y);
            e.Graphics.DrawLine(pen, position.X, position.Y - 10, position.X, position.Y + 10);
        }
    }

    private void OnPointClick(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        for (int i = 0; i < CalibrationGrid.PointCount; i++)
        {
            Point point = CalibrationGrid.PointPosition(ClientSize, i);
            long dx = e.X - point.X;
            long dy = e.Y - point.Y;
            if (dx * dx + dy * dy <= CalibrationGrid.PointRadius * CalibrationGrid.PointRadius)
            {
                selectedPoint = i;
                Invalidate();
                break;
            }
        }
    }
}
