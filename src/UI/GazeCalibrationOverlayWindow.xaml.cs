using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Brushes = System.Windows.Media.Brushes;
using Key = System.Windows.Input.Key;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MessageBox = System.Windows.MessageBox;
using MessageBoxButton = System.Windows.MessageBoxButton;
using MessageBoxImage = System.Windows.MessageBoxImage;
using Point = System.Windows.Point;
using DrawingPoint = System.Drawing.Point;
using DrawingSize = System.Drawing.Size;
using PointF = System.Drawing.PointF;
using Screen = System.Windows.Forms.Screen;

namespace EyeTrackerMouse;

public partial class GazeCalibrationOverlayWindow : Window
{
    private readonly Ellipse[] points = new Ellipse[CalibrationGrid.PointCount];
    private readonly Screen screen;
    private readonly Line rawHorizontal = new() { Stroke = Brushes.OrangeRed, StrokeThickness = 4, IsHitTestVisible = false };
    private readonly Line rawVertical = new() { Stroke = Brushes.OrangeRed, StrokeThickness = 4, IsHitTestVisible = false };
    private readonly Ellipse correctedMarker = new()
    {
        Stroke = Brushes.ForestGreen, StrokeThickness = 4, Fill = Brushes.Transparent, IsHitTestVisible = false
    };
    private PointF? rawGaze;
    private PointF? correctedGaze;
    private int selectedPoint = -1;
    private string trackingMessage = "Waiting for fresh gaze data.";
    private bool aborting;

    internal GazeCalibrationOverlayWindow(Window owner, Screen screen)
    {
        this.screen = screen;
        InitializeComponent();
        if (owner.IsVisible) Owner = owner;
        Icon = owner.Icon;
        WpfScreenWindow.AttachToScreen(this, screen.Bounds);
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = new Ellipse { IsHitTestVisible = false };
            TargetCanvas.Children.Add(points[i]);
        }
        TargetCanvas.Children.Add(correctedMarker);
        TargetCanvas.Children.Add(rawHorizontal);
        TargetCanvas.Children.Add(rawVertical);
        Loaded += (_, _) => { TargetCanvas.Focus(); Render(); };
        TargetCanvas.SizeChanged += (_, _) => Render();
        KeyDown += OnKeyDown;
    }

    internal void UpdateGaze(PointF raw, PointF corrected)
    {
        rawGaze = raw;
        correctedGaze = corrected;
        string outsideScreen = screen.Bounds.Contains(DrawingPoint.Round(raw))
            ? "" : "    Outside correction screen: no correction";
        trackingMessage = $"Raw: {raw.X:F0}, {raw.Y:F0}    Corrected: {corrected.X:F0}, {corrected.Y:F0}{outsideScreen}";
        Render();
    }

    internal void ClearGaze(string message)
    {
        if (rawGaze == null && correctedGaze == null && trackingMessage == message) return;
        rawGaze = null;
        correctedGaze = null;
        trackingMessage = message;
        Render();
    }

    internal void Abort(string reason)
    {
        if (aborting) return;
        aborting = true;
        MessageBox.Show(this, reason, "Gaze calibration overlay test", MessageBoxButton.OK, MessageBoxImage.Error);
        DialogResult = false;
    }

    internal void HandleCanvasClick(Point position)
    {
        Matrix toDevice = WpfScreenWindow.TransformToDevice(TargetCanvas);
        Point pixel = toDevice.Transform(position);
        DrawingSize pixelSize = GetPixelSize(toDevice);
        for (int i = 0; i < CalibrationGrid.PointCount; i++)
        {
            DrawingPoint point = CalibrationGrid.PointPosition(pixelSize, i);
            double dx = pixel.X - point.X;
            double dy = pixel.Y - point.Y;
            if (dx * dx + dy * dy > CalibrationGrid.PointRadius * CalibrationGrid.PointRadius) continue;
            selectedPoint = i;
            Render();
            break;
        }
    }

    private DrawingSize GetPixelSize(Matrix toDevice)
    {
        System.Windows.Size size = WpfScreenWindow.ToDeviceSize(
            new System.Windows.Size(TargetCanvas.ActualWidth, TargetCanvas.ActualHeight), toDevice);
        return new DrawingSize((int)size.Width, (int)size.Height);
    }

    private void Render()
    {
        if (TargetCanvas.ActualWidth <= 0 || TargetCanvas.ActualHeight <= 0) return;
        Matrix toDevice = WpfScreenWindow.TransformToDevice(TargetCanvas);
        Matrix fromDevice = WpfScreenWindow.TransformFromDevice(TargetCanvas);
        DrawingSize pixelSize = GetPixelSize(toDevice);
        Vector dotSize = fromDevice.Transform(new Vector(CalibrationGrid.PointRadius * 2,
            CalibrationGrid.PointRadius * 2));
        double outline = fromDevice.Transform(new Vector(1, 0)).X;
        for (int i = 0; i < points.Length; i++)
        {
            DrawingPoint center = CalibrationGrid.PointPosition(pixelSize, i);
            System.Windows.Point position = fromDevice.Transform(new Point(center.X, center.Y));
            Ellipse marker = points[i];
            marker.Width = dotSize.X;
            marker.Height = dotSize.Y;
            marker.Fill = i == selectedPoint ? Brushes.MediumPurple : Brushes.RoyalBlue;
            marker.Stroke = Brushes.White;
            marker.StrokeThickness = outline;
            Canvas.SetLeft(marker, position.X - dotSize.X / 2);
            Canvas.SetTop(marker, position.Y - dotSize.Y / 2);
        }

        Vector titleOffset = fromDevice.Transform(new Vector(10, 10));
        Vector statusOffset = fromDevice.Transform(new Vector(10, 32));
        Canvas.SetLeft(TitleText, titleOffset.X);
        Canvas.SetTop(TitleText, titleOffset.Y);
        Canvas.SetLeft(StatusText, statusOffset.X);
        Canvas.SetTop(StatusText, statusOffset.Y);
        TitleText.Text = "Gaze calibration overlay test  |  Orange cross: raw  |  Green ring: corrected  |  Click point to highlight  |  Esc: close";
        StatusText.Text = trackingMessage;

        if (correctedGaze is PointF corrected)
        {
            System.Windows.Point center = WpfScreenWindow.ToLocalDips(
                new Point(corrected.X, corrected.Y), screen.Bounds.Location, fromDevice);
            Vector size = fromDevice.Transform(new Vector(40, 40));
            correctedMarker.Width = size.X;
            correctedMarker.Height = size.Y;
            correctedMarker.StrokeThickness = fromDevice.Transform(new Vector(4, 0)).X;
            Canvas.SetLeft(correctedMarker, center.X - size.X / 2);
            Canvas.SetTop(correctedMarker, center.Y - size.Y / 2);
            correctedMarker.Visibility = Visibility.Visible;
        }
        else correctedMarker.Visibility = Visibility.Collapsed;

        if (rawGaze is PointF raw)
        {
            System.Windows.Point center = WpfScreenWindow.ToLocalDips(
                new Point(raw.X, raw.Y), screen.Bounds.Location, fromDevice);
            Vector length = fromDevice.Transform(new Vector(10, 10));
            rawHorizontal.X1 = center.X - length.X;
            rawHorizontal.X2 = center.X + length.X;
            rawHorizontal.Y1 = rawHorizontal.Y2 = center.Y;
            rawVertical.X1 = rawVertical.X2 = center.X;
            rawVertical.Y1 = center.Y - length.Y;
            rawVertical.Y2 = center.Y + length.Y;
            rawHorizontal.StrokeThickness = rawVertical.StrokeThickness = fromDevice.Transform(new Vector(4, 0)).X;
            rawHorizontal.Visibility = rawVertical.Visibility = Visibility.Visible;
        }
        else rawHorizontal.Visibility = rawVertical.Visibility = Visibility.Collapsed;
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
