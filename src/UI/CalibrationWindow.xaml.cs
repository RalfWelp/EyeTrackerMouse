using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Key = System.Windows.Input.Key;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MessageBox = System.Windows.MessageBox;
using MessageBoxButton = System.Windows.MessageBoxButton;
using MessageBoxImage = System.Windows.MessageBoxImage;
using Point = System.Windows.Point;
using Screen = System.Windows.Forms.Screen;
using DrawingPoint = System.Drawing.Point;
using DrawingRectangle = System.Drawing.Rectangle;
using DrawingSize = System.Drawing.Size;
using PointF = System.Drawing.PointF;

namespace EyeTrackerMouse;

public partial class CalibrationWindow : Window
{
    private static readonly Brush PendingPointBrush = new SolidColorBrush(Color.FromRgb(243, 203, 112));
    private static readonly Brush CompletedPointBrush = new SolidColorBrush(Color.FromRgb(97, 217, 140));
    private readonly CalibrationSampleWindow sampleWindow = new();
    private readonly List<CalibrationSample> samples = new();
    private readonly bool[] completed = new bool[CalibrationGrid.PointCount];
    private readonly Ellipse[] points = new Ellipse[CalibrationGrid.PointCount];
    private readonly Screen screen;
    private readonly DrawingRectangle virtualBounds;
    private string message = "Look at each point and click it. Esc cancels.";
    private bool aborting;

    internal CalibrationModel? Result { get; private set; }

    internal CalibrationWindow(Window owner, Screen screen, DrawingRectangle virtualBounds)
    {
        this.screen = screen;
        this.virtualBounds = virtualBounds;
        InitializeComponent();
        if (owner.IsVisible) Owner = owner;
        Icon = owner.Icon;
        WpfScreenWindow.AttachToScreen(this, screen.Bounds);
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = new Ellipse { IsHitTestVisible = false };
            TargetCanvas.Children.Add(points[i]);
        }
        Loaded += (_, _) => { TargetCanvas.Focus(); RenderGrid(); };
        TargetCanvas.SizeChanged += (_, _) => RenderGrid();
        KeyDown += OnKeyDown;
    }

    internal void AddSample(long time, PointF point) => sampleWindow.Add(time, point);
    internal void ClearSamples() => sampleWindow.Clear();
    internal bool MatchesDisplay() => System.Windows.Forms.SystemInformation.VirtualScreen == virtualBounds &&
        Screen.AllScreens.Any(current => current.DeviceName == screen.DeviceName && current.Bounds == screen.Bounds);

    internal void Abort(string reason)
    {
        if (aborting) return;
        aborting = true;
        MessageBox.Show(this, reason, "Calibration", MessageBoxButton.OK, MessageBoxImage.Error);
        DialogResult = false;
    }

    internal void HandleCanvasClick(Point position)
    {
        Matrix toDevice = WpfScreenWindow.TransformToDevice(TargetCanvas);
        DrawingSize pixelSize = GetPixelSize(toDevice);
        Point pixel = toDevice.Transform(position);
        int index = -1;
        for (int i = 0; i < completed.Length; i++)
        {
            DrawingPoint center = CalibrationGrid.PointPosition(pixelSize, i);
            double dx = pixel.X - center.X;
            double dy = pixel.Y - center.Y;
            if (dx * dx + dy * dy <= CalibrationGrid.PointRadius * CalibrationGrid.PointRadius)
            {
                index = i;
                break;
            }
        }

        if (index < 0) return;
        if (completed[index])
        {
            message = "This point is already recorded. Choose an unrecorded point.";
        }
        else if (!sampleWindow.TryAverage(Environment.TickCount64, out PointF gaze))
        {
            message = $"Fewer than {CalibrationSampleWindow.RequiredSamples} fresh gaze samples in " +
                      $"{CalibrationSampleWindow.RecentWindowMilliseconds} ms. Look at the point and click again.";
        }
        else
        {
            DrawingPoint click = WpfScreenWindow.ToScreenPixels(position, toDevice, screen.Bounds.Location);
            samples.Add(new CalibrationSample(gaze, new PointF(click.X, click.Y)));
            completed[index] = true;
            sampleWindow.Clear();
            message = "Recorded. Continue with another unrecorded point.";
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
                    if (IsVisible) DialogResult = true;
                    return;
                }
                catch (InvalidDataException ex)
                {
                    MessageBox.Show(this, ex.Message, "Calibration failed", MessageBoxButton.OK, MessageBoxImage.Error);
                    DialogResult = false;
                    return;
                }
            }
        }
        RenderGrid();
    }

    private DrawingSize GetPixelSize(Matrix toDevice)
    {
        System.Windows.Size size = WpfScreenWindow.ToDeviceSize(
            new System.Windows.Size(TargetCanvas.ActualWidth, TargetCanvas.ActualHeight), toDevice);
        return new DrawingSize((int)size.Width, (int)size.Height);
    }

    private void RenderGrid()
    {
        if (TargetCanvas.ActualWidth <= 0 || TargetCanvas.ActualHeight <= 0) return;
        Matrix fromDevice = WpfScreenWindow.TransformFromDevice(TargetCanvas);
        DrawingSize pixelSize = GetPixelSize(WpfScreenWindow.TransformToDevice(TargetCanvas));
        Vector markerSize = fromDevice.Transform(new Vector(CalibrationGrid.PointRadius * 2,
            CalibrationGrid.PointRadius * 2));
        double stroke = fromDevice.Transform(new Vector(1, 0)).X;
        for (int i = 0; i < points.Length; i++)
        {
            DrawingPoint center = CalibrationGrid.PointPosition(pixelSize, i);
            System.Windows.Point position = fromDevice.Transform(new Point(center.X, center.Y));
            Ellipse marker = points[i];
            marker.Width = markerSize.X;
            marker.Height = markerSize.Y;
            marker.Fill = completed[i] ? CompletedPointBrush : PendingPointBrush;
            marker.Stroke = Brushes.White;
            marker.StrokeThickness = stroke;
            Canvas.SetLeft(marker, position.X - markerSize.X / 2);
            Canvas.SetTop(marker, position.Y - markerSize.Y / 2);
        }
        Vector textOffset = fromDevice.Transform(new Vector(10, 10));
        Canvas.SetLeft(TitleText, textOffset.X);
        Canvas.SetTop(TitleText, textOffset.Y);
        TitleText.Text = $"Calibration: {samples.Count}/25    {message}";
    }

    private void CanvasMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        HandleCanvasClick(e.GetPosition(TargetCanvas));
        e.Handled = true;
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        DialogResult = false;
    }
}
