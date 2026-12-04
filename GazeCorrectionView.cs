using System.ComponentModel;

namespace EyeTrackerMouse;

internal sealed class GazeCorrectionView : Control
{
    private bool draggingStart;
    private bool dragging;
    private int start;
    private int end = 100;
    private int expo;

    public event EventHandler? CurveChanged;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Manual { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Axis { get; set; } = "X";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public CalibrationModel? Calibration { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public AppSettings Settings { get; set; } = AppSettings.CreateDefault();
    public int Start => start;
    public int End => end;
    public int Expo => expo;

    public GazeCorrectionView()
    {
        DoubleBuffered = true;
        Size = new Size(430, 280);
        MinimumSize = new Size(200, 150);
        BackColor = Color.White;
        ForeColor = Color.Black;
    }

    public void SetCurve(int startValue, int endValue, int expoValue)
    {
        start = startValue;
        end = endValue;
        expo = expoValue;
        Invalidate();
    }

    public static double Map(double input, int start, int end, int expo)
    {
        double t = Math.Clamp(input, 0, 1);
        double distance = Math.Pow(Math.Abs(2 * t - 1), Math.Pow(4, -Math.Abs(expo) / 100.0));
        return t < 0.5
            ? (50 - (50 - start) * distance) / 100.0
            : (50 + (end - 50) * distance) / 100.0;
    }

    public static PointF CorrectManual(PointF point, Rectangle screen, AppSettings settings)
    {
        if (!screen.Contains(Point.Round(point))) return point;
        if (screen.Width < 2 || screen.Height < 2) throw new InvalidDataException("Screen is too small for manual correction.");
        double x = (point.X - screen.Left) / (screen.Width - 1.0);
        double y = (point.Y - screen.Top) / (screen.Height - 1.0);
        return new PointF((float)(screen.Left + Map(x, settings.ManualXStart, settings.ManualXEnd, settings.ManualXExpo) * (screen.Width - 1)),
            (float)(screen.Top + Map(y, settings.ManualYStart, settings.ManualYEnd, settings.ManualYExpo) * (screen.Height - 1)));
    }

    private Rectangle Plot => Manual
        ? new Rectangle(48, 30, Math.Max(1, ClientSize.Width - 68), Math.Max(1, ClientSize.Height - 85))
        : new Rectangle(45, 28, Math.Max(1, ClientSize.Width - 65), Math.Max(1, ClientSize.Height - 55));
    private PointF PlotPoint(double x, double y) => new(Plot.Left + (float)x * Plot.Width, Plot.Bottom - (float)y * Plot.Height);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var g = e.Graphics;
        using var frame = new Pen(ForeColor);
        using var neutral = new Pen(Color.Gray);
        using var curve = new Pen(Color.DodgerBlue, 2);
        using var text = new SolidBrush(ForeColor);
        g.DrawRectangle(frame, Plot);
        if (Manual)
        {
            g.DrawString($"{Axis}: cursor position (%)", Font, text, 4, 4);
            using var guide = new Pen(Color.Gray) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot };
            foreach (double value in new[] { 0.0, 0.5, 1.0 })
            {
                PointF horizontal = PlotPoint(0, value);
                PointF vertical = PlotPoint(value, 0);
                g.DrawLine(guide, PlotPoint(0, value), PlotPoint(1, value));
                g.DrawLine(guide, PlotPoint(value, 0), PlotPoint(value, 1));
                TextRenderer.DrawText(g, $"{value * 100:0}", Font,
                    new Rectangle(0, (int)horizontal.Y - Font.Height / 2, Plot.Left - 5, Font.Height),
                    ForeColor, TextFormatFlags.Right);
                TextRenderer.DrawText(g, $"{value * 100:0}", Font,
                    new Rectangle((int)vertical.X - 20, Plot.Bottom + 3, 40, Font.Height),
                    ForeColor, TextFormatFlags.HorizontalCenter);
            }
            neutral.DashStyle = System.Drawing.Drawing2D.DashStyle.Dash;
            g.DrawLine(neutral, PlotPoint(0, 0), PlotPoint(1, 1));
            var points = Enumerable.Range(0, 101).Select(i => PlotPoint(i / 100.0, Map(i / 100.0, start, end, expo))).ToArray();
            g.DrawLines(curve, points);
            foreach (PointF p in new[] { points[0], points[^1] })
                g.FillEllipse(Brushes.OrangeRed, p.X - 6, p.Y - 6, 12, 12);
            g.DrawString("SDK gaze position (%) →", Font, text, Plot.Left, Plot.Bottom + Font.Height + 4);
        }
        else
        {
            g.DrawString("Calibrated correction: screen grid → corrected position", Font, text, 4, 4);
            if (Calibration == null)
            {
                g.DrawString("No calibration available.", Font, text, Plot.Left + 8, Plot.Top + 8);
                return;
            }
            Rectangle bounds = Calibration.ScreenBounds;
            using var arrow = new System.Drawing.Drawing2D.AdjustableArrowCap(3, 4);
            using var grid = new Pen(Color.DodgerBlue);
            curve.CustomEndCap = arrow;
            var correctedPoints = new PointF[9, 9];
            for (int row = 0; row <= 8; row++)
            for (int column = 0; column <= 8; column++)
            {
                double u = column / 8.0, v = row / 8.0;
                var gaze = new PointF((float)(bounds.Left + u * (bounds.Width - 1)), (float)(bounds.Top + v * (bounds.Height - 1)));
                PointF corrected = Calibration.Correct(gaze, Settings.GazeOffsetStrengthX, Settings.GazeOffsetStrengthY);
                PointF from = PlotPoint(u, 1 - v);
                PointF to = PlotPoint((corrected.X - bounds.Left) / (bounds.Width - 1.0),
                    1 - (corrected.Y - bounds.Top) / (bounds.Height - 1.0));
                correctedPoints[row, column] = to;
                if (column > 0) g.DrawLine(grid, correctedPoints[row, column - 1], to);
                if (row > 0) g.DrawLine(grid, correctedPoints[row - 1, column], to);
                g.DrawLine(curve, from, to);
                g.FillEllipse(Brushes.OrangeRed, to.X - 2, to.Y - 2, 4, 4);
                g.FillEllipse(Brushes.Gray, from.X - 1, from.Y - 1, 2, 2);
            }
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Manual || e.Button != MouseButtons.Left) return;
        PointF p0 = PlotPoint(0, start / 100.0);
        PointF p1 = PlotPoint(1, end / 100.0);
        if (Math.Abs(e.X - p0.X) <= 12 && Math.Abs(e.Y - p0.Y) <= 12) { dragging = true; draggingStart = true; }
        else if (Math.Abs(e.X - p1.X) <= 12 && Math.Abs(e.Y - p1.Y) <= 12) { dragging = true; draggingStart = false; }
        if (dragging) Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!dragging || !Capture) return;
        int value = Math.Clamp((int)Math.Round((Plot.Bottom - e.Y) * 100.0 / Plot.Height), 0, 100);
        if (draggingStart) start = Math.Min(value, Math.Min(50, end - 1));
        else end = Math.Max(value, Math.Max(50, start + 1));
        Invalidate();
        CurveChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        dragging = false;
        Capture = false;
    }
}
