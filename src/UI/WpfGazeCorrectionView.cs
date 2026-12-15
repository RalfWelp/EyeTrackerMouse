using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;

namespace EyeTrackerMouse;

public sealed class WpfGazeCorrectionView : FrameworkElement
{
    private static readonly Brush ForegroundBrush = new SolidColorBrush(Color.FromRgb(243, 244, 247));
    private static readonly Brush BackgroundBrush = new SolidColorBrush(Color.FromRgb(25, 30, 39));
    private static readonly Brush CurveBrush = new SolidColorBrush(Color.FromRgb(232, 185, 79));
    private bool dragging;
    private bool draggingLeft;
    private int leftGain = 100;
    private int rightGain = 100;
    private int expo;
    private CalibrationModel? calibration;
    private AppSettings settings = AppSettings.CreateDefault();

    public bool Manual { get; set; }
    public string Axis { get; set; } = "X";
    internal int LeftGainPercent => leftGain;
    internal int RightGainPercent => rightGain;
    internal event EventHandler? CurveChanged;

    internal void UpdateValues(AppSettings values, CalibrationModel? model)
    {
        settings = values;
        calibration = model;
        leftGain = Axis == "X" ? values.ManualXLeftGainPercent : values.ManualYLeftGainPercent;
        rightGain = Axis == "X" ? values.ManualXRightGainPercent : values.ManualYRightGainPercent;
        expo = Axis == "X" ? values.ManualXExpo : values.ManualYExpo;
        InvalidateVisual();
    }

    private Rect Plot => Manual
        ? new Rect(48, 30, Math.Max(1, ActualWidth - 68), Math.Max(1, ActualHeight - 85))
        : new Rect(45, 28, Math.Max(1, ActualWidth - 65), Math.Max(1, ActualHeight - 55));

    private System.Windows.Point PlotPoint(double x, double y) =>
        new(Plot.Left + x * Plot.Width, Plot.Bottom - y * Plot.Height);

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRectangle(BackgroundBrush, null, new Rect(RenderSize));
        dc.DrawRectangle(null, new Pen(ForegroundBrush, 1), Plot);
        if (Manual) DrawManual(dc);
        else DrawCalibration(dc);
    }

    private void DrawText(DrawingContext dc, string text, double x, double y)
    {
        var formatted = new FormattedText(text, CultureInfo.CurrentCulture, System.Windows.FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), 12, ForegroundBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(formatted, new System.Windows.Point(x, y));
    }

    private void DrawManual(DrawingContext dc)
    {
        DrawText(dc, $"{Axis} gain curve", 4, 4);
        var guide = new Pen(Brushes.Gray, 1) { DashStyle = DashStyles.Dot };
        foreach (double x in new[] { 0.0, 0.5, 1.0 })
        {
            dc.DrawLine(guide, PlotPoint(x, 0), PlotPoint(x, 1));
            DrawText(dc, $"{x * 100:0}", PlotPoint(x, 0).X - 10, Plot.Bottom + 3);
        }
        foreach (double gain in new[] { 1.0, 1.5, 2.0 })
        {
            dc.DrawLine(guide, PlotPoint(0, gain - 1), PlotPoint(1, gain - 1));
            DrawText(dc, $"{gain:0.0}×", 3, Math.Clamp(PlotPoint(0, gain - 1).Y - 7, Plot.Top - 5, Plot.Bottom - 14));
        }
        var geometry = new StreamGeometry();
        using (StreamGeometryContext context = geometry.Open())
        {
            for (int i = 0; i <= 100; i++)
            {
                double x = i / 100.0;
                var point = PlotPoint(x, ManualGazeCorrection.Multiplier(x, leftGain, rightGain, expo) - 1);
                if (i == 0) context.BeginFigure(point, false, false);
                else context.LineTo(point, true, false);
            }
        }
        dc.DrawGeometry(null, new Pen(CurveBrush, 2), geometry);
        dc.DrawEllipse(Brushes.OrangeRed, null, PlotPoint(0, leftGain / 100.0 - 1), 6, 6);
        dc.DrawEllipse(Brushes.OrangeRed, null, PlotPoint(1, rightGain / 100.0 - 1), 6, 6);
        dc.DrawEllipse(Brushes.Goldenrod, null, PlotPoint(0.5, 0), 4, 4);
        DrawText(dc, "SDK gaze position (%) →", Plot.Left, Plot.Bottom + 19);
    }

    private void DrawCalibration(DrawingContext dc)
    {
        DrawText(dc, "Calibrated correction: screen grid → corrected position", 4, 4);
        if (calibration == null)
        {
            DrawText(dc, "No calibration available.", Plot.Left + 8, Plot.Top + 8);
            return;
        }
        var bounds = calibration.ScreenBounds;
        var corrected = new System.Windows.Point[9, 9];
        var gridPen = new Pen(CurveBrush, 1);
        var arrowPen = new Pen(CurveBrush, 2);
        for (int row = 0; row <= 8; row++)
        for (int column = 0; column <= 8; column++)
        {
            double u = column / 8.0, v = row / 8.0;
            var gaze = new System.Drawing.PointF((float)(bounds.Left + u * (bounds.Width - 1)),
                (float)(bounds.Top + v * (bounds.Height - 1)));
            System.Drawing.PointF target = calibration.Correct(gaze, settings.GazeOffsetStrengthX, settings.GazeOffsetStrengthY);
            var from = PlotPoint(u, 1 - v);
            var to = PlotPoint((target.X - bounds.Left) / (bounds.Width - 1.0),
                1 - (target.Y - bounds.Top) / (bounds.Height - 1.0));
            corrected[row, column] = to;
            if (column > 0) dc.DrawLine(gridPen, corrected[row, column - 1], to);
            if (row > 0) dc.DrawLine(gridPen, corrected[row - 1, column], to);
            dc.DrawLine(arrowPen, from, to);
            Vector direction = to - from;
            if (direction.Length > 3)
            {
                direction.Normalize();
                Vector side = new(-direction.Y, direction.X);
                dc.DrawLine(arrowPen, to, to - direction * 5 + side * 3);
                dc.DrawLine(arrowPen, to, to - direction * 5 - side * 3);
            }
            dc.DrawEllipse(Brushes.OrangeRed, null, to, 2, 2);
            dc.DrawEllipse(Brushes.Gray, null, from, 1, 1);
        }
    }

    private bool BeginDrag(System.Windows.Point point)
    {
        if (!Manual) return false;
        System.Windows.Point left = PlotPoint(0, leftGain / 100.0 - 1);
        System.Windows.Point right = PlotPoint(1, rightGain / 100.0 - 1);
        if (Math.Abs(point.X - left.X) <= 12 && Math.Abs(point.Y - left.Y) <= 12) draggingLeft = true;
        else if (Math.Abs(point.X - right.X) <= 12 && Math.Abs(point.Y - right.Y) <= 12) draggingLeft = false;
        else return false;
        dragging = true;
        return true;
    }

    private void DragTo(System.Windows.Point point)
    {
        if (!dragging) return;
        int value = Math.Clamp((int)Math.Round((1 + (Plot.Bottom - point.Y) / Plot.Height) * 100), 100, 200);
        if (draggingLeft) leftGain = value;
        else rightGain = value;
        InvalidateVisual();
        CurveChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (!BeginDrag(e.GetPosition(this))) return;
        if (!CaptureMouse()) { dragging = false; return; }
        e.Handled = true;
    }

    protected override void OnMouseMove(System.Windows.Input.MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragging && IsMouseCaptured) DragTo(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!dragging) return;
        dragging = false;
        ReleaseMouseCapture();
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(System.Windows.Input.MouseEventArgs e)
    {
        dragging = false;
        base.OnLostMouseCapture(e);
    }
}
