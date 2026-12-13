namespace EyeTrackerMouse;

internal sealed class CalibrationForm : Form
{
    private readonly CalibrationSampleWindow sampleWindow = new();
    private readonly List<CalibrationSample> samples = new();
    private readonly bool[] completed = new bool[CalibrationGrid.PointCount];
    private readonly Screen screen;
    private readonly Rectangle virtualBounds;
    private bool aborting;
    private string message = "Look at each point and click it with the mouse. Esc cancels.";

    public CalibrationModel? Result { get; private set; }

    public CalibrationForm(Screen screen, Rectangle virtualBounds)
    {
        this.screen = screen;
        this.virtualBounds = virtualBounds;
        Text = "Gaze calibration";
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

    public void AddSample(long time, PointF point) => sampleWindow.Add(time, point);
    public void ClearSamples() => sampleWindow.Clear();
    public bool MatchesDisplay() => SystemInformation.VirtualScreen == virtualBounds &&
        Screen.AllScreens.Any(current => current.DeviceName == screen.DeviceName && current.Bounds == screen.Bounds);

    public void Abort(string reason)
    {
        if (aborting) return;
        aborting = true;
        MessageBox.Show(this, reason, "Calibration", MessageBoxButtons.OK, MessageBoxIcon.Error);
        DialogResult = DialogResult.Cancel;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var font = new Font(Font.FontFamily, 11, FontStyle.Bold);
        string title = $"Calibration: {samples.Count}/25    {message}";
        e.Graphics.DrawString(title, font, Brushes.Black, new PointF(10, 10));
        for (int i = 0; i < completed.Length; i++)
        {
            Point center = PointPosition(i);
            CalibrationGrid.DrawPoint(e.Graphics, center, completed[i] ? Color.ForestGreen : Color.RoyalBlue);
        }
    }

    private Point PointPosition(int index)
    {
        return CalibrationGrid.PointPosition(ClientSize, index);
    }

    private void OnPointClick(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        int index = -1;
        for (int i = 0; i < completed.Length; i++)
        {
            Point p = PointPosition(i);
            long dx = e.X - p.X;
            long dy = e.Y - p.Y;
            if (dx * dx + dy * dy <= CalibrationGrid.PointRadius * CalibrationGrid.PointRadius) { index = i; break; }
        }

        if (index < 0) return;
        if (completed[index])
        {
            message = "This point is already recorded. Choose a blue point.";
        }
        else if (!sampleWindow.TryAverage(Environment.TickCount64, out PointF gaze))
        {
            message = "Fewer than 5 fresh gaze samples in 100 ms. Look at the point and click again.";
        }
        else
        {
            Point click = PointToScreen(e.Location);
            samples.Add(new CalibrationSample(gaze, click));
            completed[index] = true;
            sampleWindow.Clear();
            message = "Recorded. Continue with another blue point.";
            if (samples.Count == completed.Length)
            {
                if (!MatchesDisplay())
                {
                    Abort("The display layout changed. Calibration was cancelled.");
                    return;
                }
                try
                {
                    Result = CalibrationModel.Fit(samples, screen.DeviceName, screen.Bounds, virtualBounds);
                    DialogResult = DialogResult.OK;
                    return;
                }
                catch (InvalidDataException ex)
                {
                    MessageBox.Show(this, ex.Message, "Calibration failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    DialogResult = DialogResult.Cancel;
                    return;
                }
            }
        }
        Invalidate();
    }
}

internal static class CalibrationGrid
{
    private const int GridSize = 5;
    public const int PointCount = GridSize * GridSize;
    public const int PointRadius = 16;

    public static Point PointPosition(Size clientSize, int index)
    {
        int marginX = Math.Max(PointRadius + 6, clientSize.Width / 20);
        int marginY = Math.Max(PointRadius + 59, clientSize.Height / 20);
        int x = marginX + (clientSize.Width - 2 * marginX) * (index % GridSize) / (GridSize - 1);
        int y = marginY + (clientSize.Height - 2 * marginY) * (index / GridSize) / (GridSize - 1);
        return new Point(x, y);
    }

    public static void DrawPoint(Graphics graphics, Point center, Color color)
    {
        using var brush = new SolidBrush(color);
        graphics.FillEllipse(brush, center.X - PointRadius, center.Y - PointRadius, PointRadius * 2, PointRadius * 2);
        graphics.DrawEllipse(Pens.White, center.X - PointRadius, center.Y - PointRadius, PointRadius * 2, PointRadius * 2);
    }
}
