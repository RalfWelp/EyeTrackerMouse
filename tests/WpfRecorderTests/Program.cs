using System.Reflection;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using EyeTrackerMouse;
using Wpf = System.Windows.Controls;
using DrawingPoint = System.Drawing.Point;
using DrawingRectangle = System.Drawing.Rectangle;
using DrawingSize = System.Drawing.Size;
using Point = System.Windows.Point;
using PointF = System.Drawing.PointF;
using Screen = System.Windows.Forms.Screen;
using Size = System.Windows.Size;

internal static class Program
{
    private const BindingFlags InstanceFlags = BindingFlags.Instance | BindingFlags.NonPublic;

    [STAThread]
    private static void Main()
    {
        var window = new MainWindow();
        object services = GetField(window, "services");
        SetField(window, "backendReady", true);
        try
        {
            TestStandaloneComposition(window);
            TestRecorderBinding(window, services);
            TestNavigationAndStatus(window, services);
            TestCorrectionDraft(window, services);
            TestSettingsDraft(window, services);
            TestCalibrationWindows(window);
            TestTrackingTimer(window);
            Console.WriteLine("PASS: standalone WPF integration");
        }
        finally
        {
            ((IDisposable)services).Dispose();
            ((IDisposable)GetField(window, "timer")).Dispose();
        }
    }

    private static void TestStandaloneComposition(MainWindow window)
    {
        string[] legacyUiTypes =
        [
            "EyeTrackerMouse.MainForm",
            "EyeTrackerMouse.SettingsForm",
            "EyeTrackerMouse.GameBridgeView",
            "EyeTrackerMouse.CalibrationForm",
            "EyeTrackerMouse.GazeCalibrationOverlayForm",
            "EyeTrackerMouse.GazeCorrectionView"
        ];
        Check(legacyUiTypes.All(typeName => typeof(MainWindow).Assembly.GetType(typeName) == null),
            "Legacy WinForms UI types must not be included in the application");
        Check(window.FindName("LegacyHost") == null,
            "The WPF window must not contain a WindowsFormsHost");
        Check(GetField(window, "trackingSession") != null &&
              ReferenceEquals(GetField(window, "trackingSession"), GetProperty(GetField(window, "services"), "TrackingSession")),
            "The WPF window did not bind to its owned tracking session");
        Check(window.FindName("SettingsPage") is SettingsPanel &&
              window.FindName("VisualPage") is VisualSettingsPanel,
            "WPF settings pages did not initialize");
    }

    private static void TestRecorderBinding(MainWindow window, object services)
    {
        Wpf.TextBox folder = Control<Wpf.TextBox>(window, "RecordingFolder");
        Wpf.CheckBox includeGame = Control<Wpf.CheckBox>(window, "IncludeGame");
        Wpf.ComboBox variant = Control<Wpf.ComboBox>(window, "DriftVariant");
        Wpf.Button start = Control<Wpf.Button>(window, "StartRecordingButton");
        Wpf.Button stop = Control<Wpf.Button>(window, "StopRecordingButton");
        object state = GetProperty(services, "RecorderState");

        folder.Text = "wpf-recordings";
        Check((string)GetProperty(services, "RecordingDirectory") == "wpf-recordings",
            "Recording folder edits did not reach the shared service");
        SetProperty(services, "RecordingDirectory", "service-recordings");
        Check(folder.Text == "service-recordings", "Recorder service updates did not reach WPF");

        includeGame.IsChecked = false;
        Check(!(bool)GetProperty(services, "IncludeGame"), "Game recording option did not reach the service");
        SetProperty(services, "IncludeGame", true);
        Check(includeGame.IsChecked == true, "Recorder service option did not reach WPF");
        variant.SelectedIndex = 2;
        Check(GetProperty(services, "RecorderVariant").ToString() == "DriftPilot",
            "Drift comparison selection did not reach the service");

        SetProperty(state, "Status", "Recording error");
        Check(Control<Wpf.TextBlock>(window, "RecordingText").Text == "Recording error",
            "Recorder status changes did not reach WPF");
        SetProperty(state, "StartEnabled", true);
        SetProperty(state, "StopEnabled", true);
        Invoke(window, "UpdateRecorder");
        Check(start.IsEnabled && stop.IsEnabled, "Recorder action state did not reach WPF");
        SetProperty(state, "OptionsEnabled", false);
        Invoke(window, "UpdateRecorder");
        Check(!includeGame.IsEnabled && !variant.IsEnabled,
            "Recorder option lock was not reflected in WPF");
        SetProperty(state, "OptionsEnabled", true);
        SetProperty(state, "Interactive", false);
        Invoke(window, "UpdateRecorder");
        Check(!includeGame.IsEnabled && !variant.IsEnabled && !start.IsEnabled && !stop.IsEnabled,
            "Recorder controls remained enabled during shutdown");
        SetProperty(state, "Interactive", true);
    }

    private static void TestNavigationAndStatus(MainWindow window, object services)
    {
        Wpf.RadioButton settingsNav = Control<Wpf.RadioButton>(window, "SettingsNav");
        Wpf.RadioButton directNav = Control<Wpf.RadioButton>(window, "DirectCursorNav");
        settingsNav.IsChecked = true;
        object navigation = GetProperty(services, "Navigation");
        object gate = GetProperty(services, "CursorInputGate");
        Check((int)GetProperty(navigation, "Index") == 4 &&
              (bool)GetProperty(gate, "IsBlocked") &&
              Control<Wpf.UserControl>(window, "SettingsPage").Visibility == Visibility.Visible,
            "Configuration navigation did not block cursor input");
        Control<Wpf.RadioButton>(window, "AboutNav").IsChecked = true;
        Check((int)GetProperty(navigation, "Index") == 5 &&
              (bool)GetProperty(gate, "IsBlocked") &&
              Control<Wpf.ScrollViewer>(window, "AboutPage").Visibility == Visibility.Visible &&
              Control<Wpf.TextBlock>(window, "AboutVersion").Text.StartsWith("Version "),
            "About navigation did not open the project information page");
        directNav.IsChecked = true;
        Check((int)GetProperty(navigation, "Index") == 0 &&
              !(bool)GetProperty(gate, "IsBlocked") &&
              Control<Wpf.ScrollViewer>(window, "DirectPage").Visibility == Visibility.Visible,
            "Direct cursor navigation did not restore the input gate");

        object display = GetProperty(GetProperty(services, "TrackingSession"), "Display");
        SetProperty(display, "TrackingStatus", "Status from shared services");
        Invoke(window, "UpdateStatus");
        Check(Control<Wpf.TextBlock>(window, "TrackingText").Text == "Status from shared services" &&
              Control<Wpf.TextBlock>(window, "DirectTrackingText").Text == "Status from shared services",
            "WPF status pages did not read shared tracking state");
        Check(window.FindName("LegacyHost") == null,
            "Status navigation unexpectedly relies on a legacy host");
    }

    private static void TestCorrectionDraft(MainWindow window, object services)
    {
        object settings = GetProperty(services, "Settings");
        SetField(window, "correctionDraft", settings);
        Control<Wpf.RadioButton>(window, "CalibratedCorrection").IsChecked = true;
        Control<Wpf.Slider>(window, "StrengthXSlider").Value =
            (int)GetProperty(settings, "GazeOffsetStrengthX");
        Control<Wpf.Slider>(window, "StrengthYSlider").Value =
            (int)GetProperty(settings, "GazeOffsetStrengthY");
        Control<Wpf.Slider>(window, "ExpoXSlider").Value =
            (int)GetProperty(settings, "ManualXExpo");
        Control<Wpf.Slider>(window, "ExpoYSlider").Value =
            (int)GetProperty(settings, "ManualYExpo");
        Invoke(window, "UpdateCorrection");

        Control<Wpf.Slider>(window, "StrengthXSlider").Value = 42;
        object draft = GetField(window, "correctionDraft");
        Check((int)GetProperty(draft, "GazeOffsetStrengthX") == 42 &&
              Control<Wpf.TextBlock>(window, "StrengthXLabel").Text.Contains("42%"),
            "WPF correction changes did not update the local draft and label");
        Control<Wpf.RadioButton>(window, "ManualCorrection").IsChecked = true;
        Check(Control<Wpf.Border>(window, "ManualCorrectionCard").Visibility == Visibility.Visible &&
              Control<Wpf.Border>(window, "CalibratedCorrectionCard").Visibility == Visibility.Collapsed,
            "Manual correction selection did not show the corresponding WPF controls");

        Control<Wpf.Slider>(window, "ExpoXSlider").Value = 37;
        var curve = Control<WpfGazeCorrectionView>(window, "ManualXPreviewHost");
        curve.Measure(new System.Windows.Size(420, 280));
        curve.Arrange(new Rect(0, 0, 420, 280));
        var beginDrag = curve.GetType().GetMethod("BeginDrag", InstanceFlags)!;
        var dragTo = curve.GetType().GetMethod("DragTo", InstanceFlags)!;
        double leftY = 225 - ((int)GetProperty(curve, "LeftGainPercent") - 100) * 1.95;
        Check((bool)beginDrag.Invoke(curve, [new System.Windows.Point(48, leftY)])!,
            "WPF gain-curve handle could not be selected");
        dragTo.Invoke(curve, [new System.Windows.Point(48, 127.5)]);
        draft = GetField(window, "correctionDraft");
        Check((int)GetProperty(draft, "ManualXLeftGainPercent") == 150,
            "Dragging a WPF curve did not update the correction draft");
        Control<Wpf.Button>(window, "ClearCorrectionButton")
            .RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
        draft = GetField(window, "correctionDraft");
        Check((int)GetProperty(draft, "ManualXLeftGainPercent") == 100 &&
              (int)GetProperty(draft, "ManualXExpo") == 0,
            "Clearing manual correction did not reset the draft");
    }

    private static void TestSettingsDraft(MainWindow window, object services)
    {
        var panel = (SettingsPanel)window.FindName("SettingsPage");
        MethodInfo getValues = panel.GetType().GetMethod("GetValues", InstanceFlags)!;
        object original = GetProperty(services, "Settings");
        Check(Equals(original, getValues.Invoke(panel, null)),
            "WPF settings did not initialize from shared application services");
        var timeout = (Wpf.TextBox)panel.FindName("TrackingTimeout");
        timeout.Text = "900";
        object draft = getValues.Invoke(panel, null)!;
        Check((int)GetProperty(draft, "TrackingTimeoutMs") == 900 &&
              ReferenceEquals(original, GetProperty(services, "Settings")),
            "Settings editing unexpectedly bypassed the shared settings transaction");
    }

    private static void TestTrackingTimer(MainWindow window)
    {
        object timer = GetField(window, "timer");
        var tick = timer.GetType().GetEvent("Tick")!;
        var frame = new DispatcherFrame();
        bool observed = false;
        int thread = Environment.CurrentManagedThreadId;
        EventHandler handler = (_, _) =>
        {
            observed = Environment.CurrentManagedThreadId == thread;
            frame.Continue = false;
        };
        var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timeout.Tick += (_, _) => frame.Continue = false;
        tick.AddEventHandler(timer, handler);
        try
        {
            timer.GetType().GetMethod("Start")!.Invoke(timer, null);
            timeout.Start();
            Dispatcher.PushFrame(frame);
            Check(observed, "Tracking timer did not tick on the WPF dispatcher thread");
        }
        finally
        {
            timeout.Stop();
            timer.GetType().GetMethod("Stop")!.Invoke(timer, null);
            tick.RemoveEventHandler(timer, handler);
        }
    }

    private static void TestCalibrationWindows(MainWindow owner)
    {
        var dialogOwner = new Window { Width = 1, Height = 1, Opacity = 0, ShowInTaskbar = false };
        dialogOwner.Resources["Action"] = owner.FindResource("Action");
        dialogOwner.Resources["SecondaryAction"] = owner.FindResource("SecondaryAction");
        dialogOwner.Show();
        try
        {
            var savedDialog = (Window)Activator.CreateInstance(
                typeof(MainWindow).Assembly.GetType("EyeTrackerMouse.CalibrationSavedWindow")!,
                InstanceFlags, null, [dialogOwner, 65.3d, true], null)!;
            Wpf.TextBlock fitRmsError = (Wpf.TextBlock)savedDialog.FindName("FitRmsError");
            Wpf.TextBlock manualCorrectionNotice = (Wpf.TextBlock)savedDialog.FindName("ManualCorrectionNotice");
            string expectedFitRmsError = $"{65.3d:F1} px";
            Check(savedDialog.Owner == dialogOwner && fitRmsError.Text == expectedFitRmsError &&
                  manualCorrectionNotice.Visibility == Visibility.Visible &&
                  savedDialog.Resources.Contains("Action") && savedDialog.Resources.Contains("SecondaryAction"),
                "Calibration result prompt uses the owner and themed WPF dialog styles");
        }
        finally
        {
            dialogOwner.Close();
        }

        Screen screen = Screen.PrimaryScreen ?? throw new Exception("No display available for calibration window tests.");
        DrawingRectangle virtualBounds = System.Windows.Forms.SystemInformation.VirtualScreen;
        var calibration = (Window)Activator.CreateInstance(
            typeof(MainWindow).Assembly.GetType("EyeTrackerMouse.CalibrationWindow")!,
            InstanceFlags, null, [owner, screen, virtualBounds], null)!;
        Wpf.Canvas calibrationCanvas = (Wpf.Canvas)calibration.FindName("TargetCanvas");
        var windowBackground = (SolidColorBrush)calibration.Background;
        var canvasBackground = (SolidColorBrush)calibrationCanvas.Background;
        Check(windowBackground.Color == System.Windows.Media.Color.FromRgb(27, 32, 40) &&
              canvasBackground.Color == windowBackground.Color,
            "Calibration canvas must use the low-glare dark background");
        LayoutCanvas(calibrationCanvas, 1000, 700);
        Type grid = typeof(MainWindow).Assembly.GetType("EyeTrackerMouse.CalibrationGrid")!;
        MethodInfo pointPosition = grid.GetMethod("PointPosition", BindingFlags.Static | BindingFlags.Public)!;
        DrawingPoint first = (DrawingPoint)pointPosition.Invoke(null, [new DrawingSize(1000, 700), 0])!;
        Invoke(calibration, "HandleCanvasClick", new Point(first.X, first.Y));
        Check(!((bool[])GetField(calibration, "completed"))[0] &&
              ((string)GetField(calibration, "message")).Contains("Fewer than 3"),
            "WPF calibration rejects clicks without enough fresh samples");

        PointF gaze = new(screen.Bounds.Left + first.X, screen.Bounds.Top + first.Y);
        long now = Environment.TickCount64;
        for (int i = 0; i < 3; i++)
            Invoke(calibration, "AddSample", now - 66 + i * 33, gaze);
        Invoke(calibration, "HandleCanvasClick", new Point(first.X, first.Y));
        Check(((bool[])GetField(calibration, "completed"))[0] &&
              ((string)GetField(calibration, "message")).StartsWith("Recorded."),
            "WPF calibration records a point from three 30 FPS gaze samples");
        Invoke(calibration, "HandleCanvasClick", new Point(first.X, first.Y));
        Check(((string)GetField(calibration, "message")).Contains("already recorded"),
            "WPF calibration prevents recording the same point twice");
        for (int index = 1; index < 25; index++)
        {
            DrawingPoint position = (DrawingPoint)pointPosition.Invoke(null,
                [new DrawingSize(1000, 700), index])!;
            PointF sample = new(screen.Bounds.Left + position.X, screen.Bounds.Top + position.Y);
            long sampleTime = Environment.TickCount64;
            for (int i = 0; i < 3; i++)
                Invoke(calibration, "AddSample", sampleTime - 66 + i * 33, sample);
            Invoke(calibration, "HandleCanvasClick", new Point(position.X, position.Y));
        }
        object fitted = GetProperty(calibration, "Result");
        Check((double)GetProperty(fitted, "RootMeanSquareError") < 0.001,
            "WPF calibration collects all 25 target clicks and fits the model");

        var overlay = (Window)Activator.CreateInstance(
            typeof(MainWindow).Assembly.GetType("EyeTrackerMouse.GazeCalibrationOverlayWindow")!,
            InstanceFlags, null, [owner, screen], null)!;
        Wpf.Canvas overlayCanvas = (Wpf.Canvas)overlay.FindName("TargetCanvas");
        LayoutCanvas(overlayCanvas, 1000, 700);
        PointF raw = new(screen.Bounds.Left + 200, screen.Bounds.Top + 220);
        PointF corrected = new(screen.Bounds.Left + 340, screen.Bounds.Top + 220);
        Invoke(overlay, "UpdateGaze", raw, corrected);
        Check(Equals(GetField(overlay, "rawGaze"), raw) &&
              Equals(GetField(overlay, "correctedGaze"), corrected),
            "WPF calibration overlay tracks raw and corrected screen coordinates");
        DrawingPoint selected = (DrawingPoint)pointPosition.Invoke(null, [new DrawingSize(1000, 700), 12])!;
        Invoke(overlay, "HandleCanvasClick", new Point(selected.X, selected.Y));
        Check((int)GetField(overlay, "selectedPoint") == 12,
            "WPF calibration overlay selects the clicked calibration marker");
        Invoke(overlay, "ClearGaze", "Gaze tracking lost.");
        Check(GetFieldOrNull(overlay, "rawGaze") == null && GetFieldOrNull(overlay, "correctedGaze") == null &&
              (string)GetField(overlay, "trackingMessage") == "Gaze tracking lost.",
            "WPF calibration overlay clears gaze markers when tracking is lost");

        var transform = new Matrix(1.5, 0, 0, 1.5, 0, 0);
        Type screenGeometry = typeof(MainWindow).Assembly.GetType("EyeTrackerMouse.WpfScreenWindow")!;
        DrawingPoint screenPoint = (DrawingPoint)screenGeometry.GetMethod("ToScreenPixels",
            BindingFlags.Static | BindingFlags.Public)!.Invoke(null,
            [new Point(20, 30), transform, new DrawingPoint(-1920, 0)])!;
        Size deviceSize = (Size)screenGeometry.GetMethod("ToDeviceSize",
            BindingFlags.Static | BindingFlags.Public)!.Invoke(null,
            [new Size(800, 600), transform])!;
        Point localPoint = (Point)screenGeometry.GetMethod("ToLocalDips",
            BindingFlags.Static | BindingFlags.Public)!.Invoke(null,
            [new Point(screenPoint.X, screenPoint.Y), new DrawingPoint(-1920, 0),
                new Matrix(2d / 3, 0, 0, 2d / 3, 0, 0)])!;
        Check(screenPoint == new DrawingPoint(-1890, 45) && deviceSize == new Size(1200, 900) &&
              localPoint == new Point(20, 30),
            "WPF calibration coordinate transforms preserve negative origins and per-monitor scaling");
    }

    private static void LayoutCanvas(Wpf.Canvas canvas, double width, double height)
    {
        canvas.Width = width;
        canvas.Height = height;
        canvas.Measure(new Size(width, height));
        canvas.Arrange(new Rect(0, 0, width, height));
    }

    private static T Control<T>(MainWindow window, string name) where T : class =>
        (T)(window.FindName(name) ?? throw new Exception($"WPF control {name} was not found"));

    private static object GetField(object instance, string name) =>
        instance.GetType().GetField(name, InstanceFlags)?.GetValue(instance)
        ?? throw new Exception($"Field {name} was not found or was null");

    private static object? GetFieldOrNull(object instance, string name) =>
        (instance.GetType().GetField(name, InstanceFlags)
         ?? throw new Exception($"Field {name} was not found")).GetValue(instance);

    private static void SetField(object instance, string name, object value) =>
        (instance.GetType().GetField(name, InstanceFlags)
         ?? throw new Exception($"Field {name} was not found")).SetValue(instance, value);

    private static object GetProperty(object instance, string name) =>
        instance.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(instance)
        ?? throw new Exception($"Property {name} was not found or was null");

    private static void SetProperty(object instance, string name, object? value) =>
        (instance.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
         ?? throw new Exception($"Property {name} was not found")).SetValue(instance, value);

    private static void Invoke(object instance, string method, params object?[] arguments) =>
        (instance.GetType().GetMethod(method, InstanceFlags)
         ?? throw new Exception($"Method {method} was not found")).Invoke(instance, arguments);

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
