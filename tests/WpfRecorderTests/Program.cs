using System.Reflection;
using System.ComponentModel;
using Expression = System.Linq.Expressions.Expression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Beam = Eyeware.BeamEyeTracker;
using WpfPrimitives = System.Windows.Controls.Primitives;
using Wpf = System.Windows.Controls;
using Forms = System.Windows.Forms;
using EyeTrackerMouse;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        string[] sections = ["Branding", "Recorder", "Layout", "Status", "DirectCursor", "Correction", "Game", "Settings", "Visual"];
        var selectedSections = new HashSet<string>(args, StringComparer.OrdinalIgnoreCase);
        foreach (string section in selectedSections)
            if (!sections.Contains(section, StringComparer.OrdinalIgnoreCase))
                throw new ArgumentException($"Unknown test section '{section}'. Choose: {string.Join(", ", sections)}.");
        bool Run(string section) => selectedSections.Count == 0 || selectedSections.Contains(section);

        var window = new MainWindow();
        new WindowInteropHelper(window).EnsureHandle();
        var initialization = new DispatcherFrame();
        window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => initialization.Continue = false));
        Dispatcher.PushFrame(initialization);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var legacy = (Forms.Form)typeof(MainWindow).GetField("legacyForm", flags)!.GetValue(window)!;
        typeof(MainWindow).GetField("backendReady", flags)!.SetValue(window, true);
        typeof(MainWindow).GetMethod("UpdateRecorder", flags)!.Invoke(window, null);
        T Field<T>(string name) where T : class => (T)legacy.GetType().GetField(name, flags)!.GetValue(legacy)!;
        T Control<T>(string name) where T : class => (T)window.FindName(name);
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }

        if (Run("Branding"))
        {
            Check(Control<Wpf.Image>("BrandLogo").Source is BitmapSource logo && logo.PixelWidth >= 256,
                "Navigation logo did not load");
            Check(window.Icon is BitmapSource, "WPF window icon did not load");
            using (var stream = typeof(MainWindow).Assembly.GetManifestResourceStream("EyeTrackerMouse.Heimdall.ico")
                ?? throw new Exception("Application icon resource is missing"))
            {
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                int[] sizes = decoder.Frames.Select(frame => frame.PixelWidth).ToArray();
                Check(new[] { 16, 20, 24, 32, 40, 48, 64, 128, 256 }.All(sizes.Contains),
                    "Application icon is missing DPI sizes");
                stream.Position = 0;
                var actual = legacy.Icon ?? throw new Exception("WinForms window icon is missing");
                using var expected = new System.Drawing.Icon(stream, actual.Size);
                using var expectedNative = System.Drawing.Icon.FromHandle(expected.Handle);
                using var actualNative = System.Drawing.Icon.FromHandle(actual.Handle);
                using var expectedBitmap = expectedNative.ToBitmap();
                using var actualBitmap = actualNative.ToBitmap();
                for (int y = 0; y < actualBitmap.Height; y++)
                    for (int x = 0; x < actualBitmap.Width; x++)
                        Check(actualBitmap.GetPixel(x, y).ToArgb() == expectedBitmap.GetPixel(x, y).ToArgb(),
                            "WinForms window icon differs from the application icon");
            }
        }

        if (Run("Recorder"))
        {
            var folder = Control<Wpf.TextBox>("RecordingFolder");
            var legacyFolder = Field<Forms.TextBox>("recordingDirectory");
            folder.Text = "test-folder";
            Check(legacyFolder.Text == "test-folder", "WPF folder did not reach recorder");
            legacyFolder.Text = "other-folder";
            Check(folder.Text == "other-folder", "Recorder folder did not update WPF");

            var checkbox = Control<Wpf.CheckBox>("IncludeGame");
            var legacyCheckbox = Field<Forms.CheckBox>("recordGame");
            object recorderState = legacy.GetType().GetField("recorderState", flags)!.GetValue(legacy)!;
            var optionsEnabled = recorderState.GetType().GetProperty("OptionsEnabled")!;
            recorderState.GetType().GetProperty("Directory")!.SetValue(recorderState, "model-folder");
            Check(folder.Text == "model-folder" && legacyFolder.Text == "model-folder",
                "Recorder model did not update both interfaces");
            checkbox.IsChecked = false;
            Check(!legacyCheckbox.Checked, "WPF checkbox did not reach recorder");
            legacyCheckbox.Checked = true;
            Check(checkbox.IsChecked == true, "Recorder checkbox did not update WPF");
            optionsEnabled.SetValue(recorderState, false);
            Check(!checkbox.IsEnabled, "Recorder checkbox disabled state was lost");
            optionsEnabled.SetValue(recorderState, true);
            legacy.Enabled = false;
            Check(!checkbox.IsEnabled, "Recorder must be disabled while the backend is closing");
            legacy.Enabled = true;
            Check(checkbox.IsEnabled, "Recorder did not re-enable with the backend");
            checkbox.ApplyTemplate();
            var checkboxPeer = new CheckBoxAutomationPeer(checkbox);
            var checkboxToggle = (IToggleProvider)checkboxPeer.GetPattern(PatternInterface.Toggle);
            checkboxToggle.Toggle();
            Check(!legacyCheckbox.Checked &&
                  ((System.Windows.Shapes.Path)checkbox.Template.FindName("Check", checkbox)).Visibility == Visibility.Collapsed,
                "Themed checkbox did not toggle off");
            checkboxToggle.Toggle();
            Check(legacyCheckbox.Checked &&
                  ((System.Windows.Shapes.Path)checkbox.Template.FindName("Check", checkbox)).Visibility == Visibility.Visible,
                "Themed checkbox did not toggle on");

            var combo = Control<Wpf.ComboBox>("DriftVariant");
            var options = Field<Forms.FlowLayoutPanel>("driftOptions");
            for (int i = 0; i < options.Controls.Count; i++)
            {
                combo.SelectedIndex = i;
                var selected = (Forms.RadioButton)options.Controls[i];
                Check(selected.Checked, $"Drift variant {i} did not reach recorder");
            }
            ((Forms.RadioButton)options.Controls[0]).Checked = true;
            Check(combo.SelectedIndex == 0, "Recorder variant did not update WPF");
            optionsEnabled.SetValue(recorderState, false);
            Check(!combo.IsEnabled, "Recorder variant disabled state was lost");
            optionsEnabled.SetValue(recorderState, true);
            TestComboTemplate(window);

            var message = Field<Forms.Label>("recordingStatus");
            recorderState.GetType().GetProperty("Status")!.SetValue(recorderState, "Recording error");
            Check(message.Text == "Recording error" && Control<Wpf.TextBlock>("RecordingText").Text == "Recording error",
                "Recorder error did not reach both interfaces");
            Check(!Control<Wpf.Button>("StopRecordingButton").IsEnabled, "Stop enabled without recording");
        }
        if (Run("DirectCursor"))
        {
            CursorMovementTests.Run();
            var hold = Control<Wpf.RadioButton>("HoldMode");
            hold.ApplyTemplate();
            var holdPeer = new RadioButtonAutomationPeer(hold);
            ((ISelectionItemProvider)holdPeer.GetPattern(PatternInterface.SelectionItem)).Select();
            Check(Field<Forms.RadioButton>("hold").Checked &&
                  ((System.Windows.Shapes.Ellipse)hold.Template.FindName("Dot", hold)).Visibility == Visibility.Visible,
                "Themed movement mode did not select hold mode");
            Control<Wpf.RadioButton>("ContinuousMode").IsChecked = true;
            TestDirectCursorPage(window, legacy);
        }
        if (Run("Layout")) TestFocusOutlines(window);
        if (Run("Status"))
        {
            TestStatus();
            TestBeamSampleMapping();
        }
        if (Run("Correction"))
        {
            TestCorrection(window, legacy);
            TestCorrectionPreviewLayout(window);
        }
        if (Run("Game")) TestBridge(window, legacy);
        if (Run("Settings")) TestSettings(window, legacy);
        if (Run("Visual"))
        {
            TestOverlayProfiles(window, legacy);
            TestColourPicker(window);
        }
        legacy.Dispose();
        if (Run("Recorder")) TestClosingWaitsForRecording();
        Console.WriteLine($"PASS: isolated WPF tests ({(selectedSections.Count == 0 ? "all" : string.Join(", ", args))})");
    }

    private static void TestClosingWaitsForRecording()
    {
        var previousContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        try
        {
            foreach (bool starting in new[] { true, false })
            {
                var window = new MainWindow();
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var legacy = (Forms.Form)typeof(MainWindow).GetField("legacyForm", flags)!.GetValue(window)!;
                object controller = legacy.GetType().GetField("recordingController", flags)!.GetValue(legacy)!;
                var flag = controller.GetType().GetField(starting ? "starting" : "stopping", flags)!;
                var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                flag.SetValue(controller, true);
                legacy.GetType().GetField(starting ? "activeStartTask" : "activeStopTask", flags)!
                    .SetValue(legacy, pending.Task);
                var close = new Forms.FormClosingEventArgs(Forms.CloseReason.UserClosing, false);
                legacy.GetType().GetMethod("MainFormClosing", flags)!.Invoke(legacy, [null, close]);
                if (!close.Cancel || legacy.Enabled || legacy.IsDisposed)
                    throw new Exception("Closing did not wait for the pending recording operation");

                flag.SetValue(controller, false);
                pending.SetResult(true);
                var frame = new DispatcherFrame();
                DateTime deadline = DateTime.UtcNow.AddSeconds(5);
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
                timer.Tick += (_, _) =>
                {
                    if (legacy.IsDisposed || DateTime.UtcNow >= deadline)
                    {
                        timer.Stop();
                        frame.Continue = false;
                    }
                };
                timer.Start();
                Dispatcher.PushFrame(frame);
                if (!legacy.IsDisposed) throw new Exception("Closing did not finish after recording completed");
            }
        }
        finally { SynchronizationContext.SetSynchronizationContext(previousContext); }
    }

    private static void TestDirectCursorPage(MainWindow window, Forms.Form legacy)
    {
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var direct = (Wpf.RadioButton)window.FindName("DirectCursorNav");
        direct.IsChecked = true;
        var tabs = (Forms.TabControl)legacy.GetType().GetField("tabs", flags)!.GetValue(legacy)!;
        if (tabs.SelectedIndex != 0) throw new Exception("Direct Cursor Control did not select the status tab");
        ((Wpf.RadioButton)window.FindName("RecorderNav")).IsChecked = true;
        if (tabs.SelectedIndex != 2 || !(bool)legacy.GetType().GetField("settingsOpen", flags)!.GetValue(legacy)!)
            throw new Exception("Navigation did not synchronize the legacy tab and its configuration safety state");
        direct.IsChecked = true;
        if (((Wpf.ScrollViewer)window.FindName("DirectPage")).Visibility != Visibility.Visible ||
            ((Forms.Integration.WindowsFormsHost)window.FindName("LegacyHost")).Visibility != Visibility.Hidden ||
            (bool)legacy.GetType().GetField("settingsOpen", flags)!.GetValue(legacy)!)
            throw new Exception("Direct Cursor Control did not show its page or enable direct cursor mode");
        ((Wpf.RadioButton)window.FindName("StatusNav")).IsChecked = true;
        if (((Wpf.ScrollViewer)window.FindName("StatusPage")).Visibility != Visibility.Visible)
            throw new Exception("Status page did not return after Direct Cursor Control");
    }

    private static void TestColourPicker(MainWindow owner)
    {
        var type = typeof(MainWindow).Assembly.GetType("EyeTrackerMouse.ColourPickerWindow")!;
        var picker = (Window)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic,
            null, [owner, 0x965BFF], null)!;
        T Control<T>(string name) where T : class => (T)picker.FindName(name);
        int Selected() => (int)type.GetProperty("SelectedRgb", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(picker)!;
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        var hex = Control<Wpf.TextBox>("ColourHex");
        var red = Control<Wpf.Slider>("RedSlider");
        var green = Control<Wpf.Slider>("GreenSlider");
        var blue = Control<Wpf.Slider>("BlueSlider");
        var confirm = Control<Wpf.Button>("ConfirmColour");
        var error = Control<Wpf.TextBlock>("ColourError");
        Check(hex.Text == "#965BFF" && red.Value == 150 && green.Value == 91 && blue.Value == 255,
            "Colour picker did not initialize from the existing colour");

        hex.Text = "#12ab34";
        Check(Selected() == 0x12AB34 && red.Value == 18 && green.Value == 171 && blue.Value == 52 &&
              Control<Wpf.TextBlock>("PreviewHex").Text == "#12AB34" && confirm.IsEnabled,
            "Hex input did not update RGB sliders and preview");
        hex.Text = "#12ZZ34";
        Check(!confirm.IsEnabled && !string.IsNullOrEmpty(error.Text) && Selected() == 0x12AB34,
            "Invalid hex input was accepted or overwrote the last valid colour");
        red.Value = 255;
        Check(confirm.IsEnabled && hex.Text == "#FFAB34" && Selected() == 0xFFAB34,
            "RGB slider did not restore a valid colour after invalid input");

        var area = Control<Wpf.Grid>("SaturationValueArea");
        var band = Control<Wpf.Grid>("HueBand");
        area.Measure(new System.Windows.Size(300, 140));
        area.Arrange(new Rect(0, 0, 300, 140));
        band.Measure(new System.Windows.Size(300, 18));
        band.Arrange(new Rect(0, 0, 300, 18));
        var updatePalette = type.GetMethod("UpdatePalette", BindingFlags.Instance | BindingFlags.NonPublic)!;
        updatePalette.Invoke(picker, [band, new System.Windows.Point(100, 9)]);
        updatePalette.Invoke(picker, [area, new System.Windows.Point(300, 0)]);
        Check(Selected() == 0x00FF00 && hex.Text == "#00FF00", "Palette did not select green");
        var marker = Control<Wpf.Grid>("ColourMarker");
        Check(Wpf.Canvas.GetLeft(marker) == 286 && Wpf.Canvas.GetTop(marker) == 0,
            "Palette marker was clipped at the edge");
        updatePalette.Invoke(picker, [area, new System.Windows.Point(150, 70)]);
        Check(Selected() == 0x408040, "Palette saturation and brightness did not map correctly");
        hex.Text = "#000000";
        updatePalette.Invoke(picker, [band, new System.Windows.Point(200, 9)]);
        Check(Selected() == 0, "Changing hue unexpectedly changed black");
        updatePalette.Invoke(picker, [area, new System.Windows.Point(300, 0)]);
        Check(Selected() == 0x0000FF, "Hue selection was not retained while black");
    }

    private static void TestFocusOutlines(MainWindow window)
    {
        var panel = new Wpf.StackPanel { Orientation = Wpf.Orientation.Horizontal };
        var primary = new Wpf.Button { Style = (Style)window.FindResource("Action"), Content = "Apply" };
        var secondary = new Wpf.Button { Style = (Style)window.FindResource("SecondaryAction"), Content = "Save" };
        var navigation = new Wpf.RadioButton { Style = (Style)window.FindResource("NavButton"), Content = "Status" };
        panel.Children.Add(primary);
        panel.Children.Add(secondary);
        panel.Children.Add(navigation);
        panel.Measure(new System.Windows.Size(1000, 100));
        panel.Arrange(new Rect(0, 0, 1000, 100));
        panel.UpdateLayout();

        foreach (var control in new Wpf.Control[] { primary, secondary, navigation })
        {
            control.ApplyTemplate();
            var surface = (Wpf.Border)control.Template.FindName("Surface", control);
            var outline = (Wpf.Border)control.Template.FindName("FocusOutline", control);
            var trigger = control.Template.Triggers.OfType<Trigger>()
                .Single(t => t.Property == UIElement.IsKeyboardFocusedProperty && Equals(t.Value, true));
            if (outline.Opacity != 0 || outline.IsHitTestVisible ||
                !trigger.Setters.OfType<Setter>().Any(s => s.TargetName == "FocusOutline" &&
                    s.Property == UIElement.OpacityProperty && Equals(s.Value, 1d)))
                throw new Exception("Keyboard focus outline is missing or not connected to the focus state");

            var size = control.RenderSize;
            var contentPosition = surface.Child.TransformToAncestor(panel).Transform(new System.Windows.Point());
            var nextPosition = navigation.TransformToAncestor(panel).Transform(new System.Windows.Point());
            outline.Opacity = 1;
            panel.UpdateLayout();
            if (control.RenderSize != size ||
                surface.Child.TransformToAncestor(panel).Transform(new System.Windows.Point()) != contentPosition ||
                navigation.TransformToAncestor(panel).Transform(new System.Windows.Point()) != nextPosition)
                throw new Exception("Focus outline changed button or neighbouring content layout");
            outline.ClearValue(UIElement.OpacityProperty);
        }

        foreach (string key in new[] { "DarkRadio", "DarkCheckBox" })
        {
            var control = key == "DarkRadio" ? (Wpf.Control)new Wpf.RadioButton() : new Wpf.CheckBox();
            control.Style = (Style)window.FindResource(key);
            control.ApplyTemplate();
            var trigger = control.Template.Triggers.OfType<Trigger>()
                .Single(t => t.Property == UIElement.IsKeyboardFocusedProperty && Equals(t.Value, true));
            if (trigger.Setters.OfType<Setter>().Any(s => s.Property == Wpf.Border.BorderThicknessProperty))
                throw new Exception("Keyboard focus changes the checkbox or radio outline thickness");
        }
    }

    private static void TestBeamSampleMapping()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        Type type = typeof(MainWindow).Assembly.GetType("EyeTrackerMouse.BeamTrackingClient")!;
        object client = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
        type.GetField("stateGate", flags)!.SetValue(client, new object());
        var stateField = type.GetField("latestState", flags)!;
        var receptionField = type.GetField("receptionStatus", flags)!;
        var failureField = type.GetField("callbackFailure", flags)!;
        var read = type.GetMethod("ReadTrackingSample")!;
        Beam.UserState state = Beam.UserState.Create();
        stateField.SetValue(client, state);

        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        (bool Valid, bool Receiving) Read()
        {
            object observation = read.Invoke(client, null)!;
            Type resultType = observation.GetType();
            return ((bool)resultType.GetProperty("Valid")!.GetValue(observation)!,
                (bool)resultType.GetProperty("Receiving")!.GetValue(observation)!);
        }

        Check(Read() == (false, false), "Empty Beam data should report no tracking stream");
        receptionField.SetValue(client, (int)Beam.TrackingDataReceptionStatus.ReceivingTrackingData);
        Check(Read() == (false, true), "Receiving Beam data without valid gaze should report tracking loss");
        state.TimestampInSeconds = 42;
        state.UnifiedScreenGaze.Confidence = Beam.TrackingConfidence.High;
        stateField.SetValue(client, state);
        receptionField.SetValue(client, (int)Beam.TrackingDataReceptionStatus.NotReceivingTrackingData);
        Check(Read() == (true, true), "Valid Beam gaze should be accepted even before reception status updates");
        var failure = new InvalidOperationException("callback failure");
        failureField.SetValue(client, failure);
        try { read.Invoke(client, null); throw new Exception("Beam callback failure was ignored"); }
        catch (TargetInvocationException ex) when (ex.InnerException is InvalidOperationException error &&
                                                   ReferenceEquals(error.InnerException, failure)) { }
    }

    private static void TestStatus()
    {
        TrackingGazeDisplayStateTests.Run();
        var window = new MainWindow();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var form = (Forms.Form)typeof(MainWindow).GetField("legacyForm", flags)!.GetValue(window)!;
        var formType = form.GetType();
        TestTrackingTimerWithWpf(formType.GetField("timer", flags)!.GetValue(form)!);
        var assembly = formType.Assembly;
        object trackingConnection = formType.GetField("trackingConnection", flags)!.GetValue(form)!;
        var trackingProperty = trackingConnection.GetType().GetProperty("Current")!;
        object freshness = formType.GetField("freshness", flags)!.GetValue(form)!;
        var observe = freshness.GetType().GetMethod("Observe")!;
        object cursorControl = formType.GetField("cursorControl", flags)!.GetValue(form)!;
        object connectionDisplay = formType.GetProperty("ConnectionDisplay", flags)!.GetValue(form)!;
        var setConnectionFaulted = connectionDisplay.GetType().GetMethod("SetFaulted")!;
        var setConnectionDisconnected = connectionDisplay.GetType().GetMethod("SetDisconnected")!;
        var setConnectionConnected = connectionDisplay.GetType().GetMethod("SetConnected")!;
        void SetEnabled(bool value)
        {
            if (value) cursorControl.GetType().GetMethod("TryEnable")!.Invoke(cursorControl, [true, false, false, false, false, true]);
            else cursorControl.GetType().GetMethod("Pause")!.Invoke(cursorControl, null);
        }
        T Control<T>(string name) where T : class => (T)window.FindName(name);
        void Set(string name, object? value) => formType.GetField(name, flags)!.SetValue(form, value);
        void Update() => typeof(MainWindow).GetMethod("UpdateStatus", flags)!.Invoke(window, null);
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        string Text(string name) => Control<Wpf.TextBlock>(name).Text;
        var gazeLabel = (Forms.Label)formType.GetField("gazeStatus", flags)!.GetValue(form)!;
        var statusLabel = (Forms.Label)formType.GetField("status", flags)!.GetValue(form)!;
        var toggleButton = (Forms.Button)formType.GetField("toggle", flags)!.GetValue(form)!;
        object display = formType.GetProperty("TrackingDisplay", flags)!.GetValue(form)!;
        void SetDisplay(string name, string value) => display.GetType().GetProperty(name)!.SetValue(display, value);
        var canvas = Control<Wpf.Canvas>("GazeMap");
        var rawMarker = Control<System.Windows.Shapes.Ellipse>("RawMarker");
        var correctedMarker = Control<System.Windows.Shapes.Ellipse>("CorrectedMarker");
        var sampleType = assembly.GetType("EyeTrackerMouse.StatusGazeSample")!;
        object gazeDisplay = formType.GetProperty("GazeDisplay", flags)!.GetValue(form)!;
        var setGaze = gazeDisplay.GetType().GetMethod("Set")!;
        var confidenceType = assembly.GetType("Eyeware.BeamEyeTracker.TrackingConfidence")!;
        object Sample(System.Drawing.PointF raw, System.Drawing.PointF corrected) =>
            Activator.CreateInstance(sampleType, raw, corrected, Enum.Parse(confidenceType, "High"),
                new System.Drawing.Rectangle(-1920, -100, 3840, 1080))!;
        try
        {
            Update();
            Check(Text("SdkStateText") == "Disconnected" && Text("GazeStateText") == "No fresh gaze" &&
                  Text("CursorStateText") == "Paused" && Text("ConfidenceText").Contains("unavailable"),
                "Initial status should be disconnected, paused and without gaze");
            Check(Text("CorrectionStateText") == "Calibration unavailable" &&
                  Text("SettingsText").Contains("Adaptive measurement"),
                "Calibration availability or detailed settings were lost");

            trackingProperty.SetValue(trackingConnection, System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(trackingProperty.PropertyType));
            setConnectionConnected.Invoke(connectionDisplay, null);
            setGaze.Invoke(gazeDisplay, [Sample(new(-1920, -100), new(0, 440))]);
            observe.Invoke(freshness, [1d, Environment.TickCount64]);
            canvas.Measure(new System.Windows.Size(400, 200));
            canvas.Arrange(new Rect(0, 0, 400, 200));
            SetDisplay("GazeStatus", "SDK gaze test sample");
            Check(Text("SdkStateText") == "Connected" && Text("GazeStateText") == "Receiving" &&
                  Text("RawGazeText").Contains("-1920") && Text("CorrectedGazeText").Contains("440") &&
                  Text("ConfidenceText") == "SDK confidence: High" &&
                  Text("GazeText") == gazeLabel.Text && gazeLabel.Text == "SDK gaze test sample",
                "Fresh gaze data did not update the status dashboard");
            Check(rawMarker.Visibility == Visibility.Visible && correctedMarker.Visibility == Visibility.Visible &&
                  Math.Abs(Wpf.Canvas.GetLeft(rawMarker) + rawMarker.Width / 2 - 10) < 0.01 &&
                  Math.Abs(Wpf.Canvas.GetLeft(correctedMarker) + correctedMarker.Width / 2 - 200) < 0.01 &&
                  Math.Abs(Wpf.Canvas.GetTop(correctedMarker) + correctedMarker.Height / 2 - 100) < 0.01,
                "Gaze map did not preserve virtual desktop coordinates and aspect ratio");

            setGaze.Invoke(gazeDisplay, [Sample(new(1920, 0), new(0, 440))]);
            SetDisplay("GazeStatus", "SDK gaze outside test sample");
            Check(rawMarker.Visibility == Visibility.Collapsed && correctedMarker.Visibility == Visibility.Visible,
                "Out-of-bounds gaze must not be plotted at the screen edge");
            observe.Invoke(freshness, [2d, Environment.TickCount64 - 6000]);
            Update();
            Check(Text("GazeStateText") == "No fresh gaze" && Text("RawGazeText") == "—" &&
                  rawMarker.Visibility == Visibility.Collapsed && correctedMarker.Visibility == Visibility.Collapsed,
                "Stale gaze remained visible");

            SetEnabled(true);
            formType.GetMethod("LoseTracking", flags)!.Invoke(form, ["Tracking lost in test."]);
            Check(Text("CursorStateText") == "Waiting to resume" && Text("TrackingText").Contains("Tracking lost in test."),
                "Tracking loss or automatic recovery state was not displayed");
            formType.GetMethod("Pause", flags)!.Invoke(form, ["Paused in test."]);
            Check(Text("CursorStateText") == "Paused" && Text("TrackingText") == "Paused in test.",
                "Pausing did not cancel the displayed recovery state");
            SetEnabled(true);
            SetDisplay("TrackingStatus", "Tracking restored in test.");
            Check(Text("CursorStateText") == "Enabled", "Resumed cursor control was not displayed");

            setConnectionFaulted.Invoke(connectionDisplay, null);
            SetDisplay("TrackingStatus", "Beam error: diagnostic details.");
            Check(Text("SdkStateText") == "Error" && Text("TrackingText") == "Beam error: diagnostic details." &&
                  statusLabel.Text == Text("TrackingText"),
                "SDK error or full diagnostic message was lost");
            setConnectionDisconnected.Invoke(connectionDisplay, null);
            SetEnabled(false);
            var settings = formType.GetField("settings", flags)!.GetValue(form)!;
            var changed = settings.GetType().GetMethod("<Clone>$")!.Invoke(settings, null)!;
            changed.GetType().GetProperty("UseKalman")!.SetValue(changed, false);
            changed.GetType().GetProperty("AutoResume")!.SetValue(changed, false);
            changed.GetType().GetProperty("TrackingTimeoutMs")!.SetValue(changed, 800);
            var correction = changed.GetType().GetProperty("CorrectionMode")!;
            correction.SetValue(changed, Enum.Parse(correction.PropertyType, "Manual"));
            Set("settings", changed);
            formType.GetMethod("UpdateSettingsUi", flags)!.Invoke(form, null);
            Check(Text("CorrectionStateText") == "Manual curves" && Text("FilterStateText").StartsWith("Exponential") &&
                  Text("RecoveryStateText").Contains("off") && Text("RecoveryStateText").Contains("800") &&
                  Text("SettingsText").Contains("Adaptive measurement"),
                "Active settings summary or detailed parameters did not update");
            SetDisplay("ToggleText", "Test cursor action");
            Check(toggleButton.Text == "Test cursor action" &&
                  (string)Control<Wpf.Button>("ToggleButton").Content == "Test cursor action",
                "Cursor action did not update both interfaces");
            statusLabel.Dispose();
            gazeLabel.Dispose();
            toggleButton.Dispose();
            setConnectionConnected.Invoke(connectionDisplay, null);
            setGaze.Invoke(gazeDisplay, [Sample(new(0, 0), new(10, 10))]);
            observe.Invoke(freshness, [3d, Environment.TickCount64]);
            SetDisplay("TrackingStatus", "Tracking without WinForms controls");
            SetDisplay("GazeStatus", "Fresh gaze without WinForms controls");
            SetDisplay("ToggleText", "Action without WinForms controls");
            Check(Text("TrackingText") == "Tracking without WinForms controls" &&
                  Text("DirectTrackingText") == "Tracking without WinForms controls" &&
                  Text("GazeText") == "Fresh gaze without WinForms controls" &&
                  (string)Control<Wpf.Button>("ToggleButton").Content == "Action without WinForms controls",
                "WPF status depended on the disposed WinForms controls");
        }
        finally
        {
            trackingProperty.SetValue(trackingConnection, null);
            form.Dispose();
        }
    }

    private static void TestTrackingTimerWithWpf(object timer)
    {
        Type type = timer.GetType();
        var tick = type.GetEvent("Tick")!;
        var frame = new DispatcherFrame();
        int thread = Environment.CurrentManagedThreadId;
        bool observed = false;
        bool wrongThread = false;
        EventHandler handler = (_, _) =>
        {
            observed = true;
            wrongThread = Environment.CurrentManagedThreadId != thread;
            frame.Continue = false;
        };
        var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        timeout.Tick += (_, _) => frame.Continue = false;
        tick.AddEventHandler(timer, handler);
        try
        {
            type.GetMethod("Start")!.Invoke(timer, null);
            timeout.Start();
            Dispatcher.PushFrame(frame);
            if (!observed || wrongThread) throw new Exception("Tracking timer did not tick on the WPF UI thread");
        }
        finally
        {
            timeout.Stop();
            type.GetMethod("Stop")!.Invoke(timer, null);
            tick.RemoveEventHandler(timer, handler);
        }
    }

    private static void TestSettings(MainWindow window, Forms.Form legacy)
    {
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var panel = (SettingsPanel)window.FindName("SettingsPage");
        T Control<T>(string name) where T : class => (T)panel.FindName(name);
        object Values() => panel.GetType().GetMethod("GetValues", flags)!.Invoke(panel, null)!;
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        void Invalid(string expected)
        {
            try { Values(); throw new Exception("Invalid settings were accepted"); }
            catch (TargetInvocationException ex) when (ex.InnerException is System.IO.InvalidDataException error &&
                                                       error.Message.Contains(expected)) { }
        }
        var settingsField = legacy.GetType().GetField("settings", flags)!;
        var original = settingsField.GetValue(legacy)!;
        Check(Equals(original, Values()), "WPF settings did not round-trip the current values");
        ((Wpf.RadioButton)window.FindName("SettingsNav")).IsChecked = true;
        Check(panel.Visibility == Visibility.Visible &&
              ((System.Windows.Forms.Integration.WindowsFormsHost)window.FindName("LegacyHost")).Visibility == Visibility.Hidden &&
              (bool)legacy.GetType().GetField("settingsOpen", flags)!.GetValue(legacy)!,
            "Settings navigation did not keep cursor control paused");

        var kalman = Control<Wpf.CheckBox>("UseKalman");
        var adaptive = Control<Wpf.CheckBox>("UseAdaptive");
        var smoothing = Control<Wpf.TextBox>("Smoothing");
        var process = Control<Wpf.TextBox>("KalmanProcess");
        var adaptiveProcess = Control<Wpf.TextBox>("ProcessLow");
        kalman.IsChecked = false;
        Check(smoothing.IsEnabled && !adaptive.IsEnabled && !process.IsEnabled && !adaptiveProcess.IsEnabled,
            "Kalman-off input states are incorrect");
        kalman.IsChecked = true;
        adaptive.IsChecked = false;
        Check(!smoothing.IsEnabled && adaptive.IsEnabled && process.IsEnabled && !adaptiveProcess.IsEnabled,
            "Fixed-noise input states are incorrect");
        adaptive.IsChecked = true;
        Check(!process.IsEnabled && adaptiveProcess.IsEnabled, "Adaptive-noise input states are incorrect");
        Control<Wpf.CheckBox>("UseDeadZone").IsChecked = false;
        Check(!Control<Wpf.TextBox>("DeadZoneThreshold").IsEnabled, "Dead-zone input should be disabled");
        Control<Wpf.CheckBox>("UseDeadZone").IsChecked = true;

        var inputs = new Dictionary<string, (string Property, object Value)>
        {
            ["TrackingTimeout"] = ("TrackingTimeoutMs", 900), ["ResumeWindow"] = ("ResumeWindowMs", 7000),
            ["Smoothing"] = ("Smoothing", 0.42m), ["KalmanProcess"] = ("KalmanProcessNoise", 0.61m),
            ["KalmanMeasurement"] = ("KalmanMeasurementNoise", 2.71m),
            ["ProcessLow"] = ("AdaptiveProcessNoiseLow", 0.31m),
            ["ProcessMedium"] = ("AdaptiveProcessNoiseMedium", 0.21m),
            ["ProcessHigh"] = ("AdaptiveProcessNoiseHigh", 0.11m),
            ["MeasurementLow"] = ("AdaptiveMeasurementNoiseLow", 9.1m),
            ["MeasurementMedium"] = ("AdaptiveMeasurementNoiseMedium", 6.1m),
            ["MeasurementHigh"] = ("AdaptiveMeasurementNoiseHigh", 3.1m),
            ["DeadZoneThreshold"] = ("DeadZoneThreshold", 1.25m),
            ["DeadZoneFreeze"] = ("DeadZoneFreezeStrength", 0.4m)
        };
        foreach (var (name, field) in inputs)
            Control<Wpf.TextBox>(name).Text = Convert.ToString(field.Value, System.Globalization.CultureInfo.InvariantCulture)!;
        Check(Control<Wpf.TextBlock>("SettingsMessage").Text.Contains("not been applied"),
            "Editing settings did not mark the draft as unapplied");
        Control<Wpf.CheckBox>("ModifierControl").IsChecked = true;
        Control<Wpf.CheckBox>("AutoResume").IsChecked = false;
        Control<Wpf.ComboBox>("MoveKey").SelectedItem = Forms.Keys.F11;
        Control<Wpf.ComboBox>("GameRotateLeftKey").SelectedItem = Forms.Keys.F12;
        Control<Wpf.ComboBox>("GameRotateRightKey").SelectedItem = Forms.Keys.F13;
        Control<Wpf.ComboBox>("GameLeftClickKey").SelectedItem = Forms.Keys.F14;
        Control<Wpf.ComboBox>("GameRightClickKey").SelectedItem = Forms.Keys.F15;
        Control<Wpf.ComboBox>("DefaultMode").SelectedIndex = 1;
        Control<Wpf.ComboBox>("Theme").SelectedIndex = 1;
        var current = Values();
        foreach (var (_, field) in inputs)
            Check(Equals(current.GetType().GetProperty(field.Property)!.GetValue(current), field.Value),
                $"Setting {field.Property} did not reach the draft");
        Check((bool)current.GetType().GetProperty("Control")!.GetValue(current)! &&
              !(bool)current.GetType().GetProperty("AutoResume")!.GetValue(current)! &&
              current.GetType().GetProperty("DefaultMode")!.GetValue(current)!.ToString() == "HoldF9" &&
              (Forms.Keys)current.GetType().GetProperty("MoveKey")!.GetValue(current)! == Forms.Keys.F11 &&
              current.GetType().GetProperty("Theme")!.GetValue(current)!.ToString() == "Light",
            "Shortcut, recovery, mode or theme selection did not reach the draft");
        Check(ReferenceEquals(original, settingsField.GetValue(legacy)), "Editing settings applied them unexpectedly");
        ((Wpf.RadioButton)window.FindName("StatusNav")).IsChecked = true;
        ((Wpf.RadioButton)window.FindName("SettingsNav")).IsChecked = true;
        Check(Control<Wpf.TextBox>("TrackingTimeout").Text == "900", "Settings draft was lost during navigation");

        smoothing.Text = "not-a-number";
        Invalid("Smoothing");
        smoothing.Text = "1.5";
        Invalid("Smoothing");
        smoothing.Text = "0.42";
        var click = Control<Wpf.CheckBox>("KeyboardClick");
        var clickKey = Control<Wpf.ComboBox>("ClickKey");
        click.IsChecked = true;
        clickKey.SelectedItem = Control<Wpf.ComboBox>("PauseKey").SelectedItem;
        Invalid("must be different");
        clickKey.SelectedItem = Forms.Keys.F9;
        current = Values();
        Check((bool)current.GetType().GetProperty("KeyboardClickEnabled")!.GetValue(current)! &&
              (Forms.Keys)current.GetType().GetProperty("ClickKey")!.GetValue(current)! == Forms.Keys.F9,
            "Click settings did not reach the draft");
        Check((Forms.Keys)current.GetType().GetProperty("GameRotateLeftKey")!.GetValue(current)! == Forms.Keys.F12 &&
              (Forms.Keys)current.GetType().GetProperty("GameRotateRightKey")!.GetValue(current)! == Forms.Keys.F13 &&
              (Forms.Keys)current.GetType().GetProperty("GameLeftClickKey")!.GetValue(current)! == Forms.Keys.F14 &&
              (Forms.Keys)current.GetType().GetProperty("GameRightClickKey")!.GetValue(current)! == Forms.Keys.F15,
            "Game Bridge key bindings did not reach the settings draft");

        Control<Wpf.ComboBox>("GameRightClickKey").SelectedItem = Forms.Keys.F13;
        Invalid("F13' is assigned to both Rotate to next candidate and Right-click target");
        new WindowInteropHelper(window).EnsureHandle();
        bool errorDialogSeen = false;
        Exception? dialogFailure = null;
        var errorTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
        errorTimer.Tick += (_, _) =>
        {
            var dialog = PresentationSource.CurrentSources.Cast<PresentationSource>().OfType<HwndSource>()
                .Select(source => source.RootVisual).OfType<Window>()
                .FirstOrDefault(candidate => candidate is ErrorWindow);
            if (dialog == null) return;
            errorTimer.Stop();
            errorDialogSeen = true;
            try
            {
                string text = ((Wpf.TextBlock)dialog.FindName("ErrorMessage")).Text;
                Check(text.Contains("F13") && text.Contains("Rotate to next candidate") && text.Contains("Right-click target"),
                    "Configuration dialog did not identify both conflicting actions");
                Check(dialog.Owner == window && dialog.Title == "Configuration" &&
                      ((Wpf.TextBlock)dialog.FindName("ErrorHeading")).Text == "Configuration error" &&
                      System.Windows.Automation.AutomationProperties.GetName((Wpf.Button)dialog.FindName("CloseError")) ==
                          "Close configuration error" &&
                      dialog.Background is SolidColorBrush brush &&
                      brush.Color == (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#11141C"),
                    "Configuration dialog is not owned and styled like the main window");
                var button = (Wpf.Button)dialog.FindName("CloseError");
                ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)).Invoke();
            }
            catch (Exception ex) { dialogFailure = ex; dialog.Close(); }
        };
        errorTimer.Start();
        try { Control<Wpf.Button>("ApplyButton").RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent)); }
        finally { errorTimer.Stop(); }
        if (dialogFailure != null) throw dialogFailure;
        Check(errorDialogSeen && ReferenceEquals(original, settingsField.GetValue(legacy)),
            "Conflicting keys were applied or the WPF error dialog was not shown");
        Control<Wpf.ComboBox>("GameRightClickKey").SelectedItem = Forms.Keys.F11;
        Invalid("F11' is assigned to both Right-click target and Hold-to-move");
        Control<Wpf.ComboBox>("GameRightClickKey").SelectedItem = Forms.Keys.F15;

        object recordingController = legacy.GetType().GetField("recordingController", flags)!.GetValue(legacy)!;
        var recording = recordingController.GetType().GetField("starting", flags)!;
        recording.SetValue(recordingController, true);
        string? error = (string?)legacy.GetType().GetMethod("ApplySettingsFromUi", flags)!.Invoke(legacy, [current]);
        recording.SetValue(recordingController, false);
        Check(error != null && error.Contains("Stop the recording") && ReferenceEquals(original, settingsField.GetValue(legacy)),
            "Recording safety did not prevent applying settings");

        var clone = original.GetType().GetMethod("<Clone>$")!.Invoke(original, null)!;
        clone.GetType().GetProperty("ManualXExpo")!.SetValue(clone, 23);
        settingsField.SetValue(legacy, clone);
        current = Values();
        Check((int)current.GetType().GetProperty("ManualXExpo")!.GetValue(current)! == 23,
            "Applying settings would overwrite a newer correction");
        var assembly = typeof(MainWindow).Assembly;
        var form = assembly.GetType("EyeTrackerMouse.SettingsForm")!;
        var store = assembly.GetType("EyeTrackerMouse.SettingsStore")!;
        var save = form.GetMethod("SaveProfile", BindingFlags.Static | BindingFlags.NonPublic)!;
        string file = System.IO.Path.GetTempFileName();
        try
        {
            save.Invoke(null, [file, current]);
            var loaded = store.GetMethod("Load")!.Invoke(null, [file])!;
            Check(Equals(current, loaded), "WPF configuration profile did not round-trip");
            panel.GetType().GetMethod("SetValues", flags)!.Invoke(panel, [loaded, true]);
            Check(Equals(current, Values()), "Loading a profile did not restore the settings draft");
            string startup = (string)store.GetProperty("StartupPath")!.GetValue(null)!;
            try { save.Invoke(null, [startup, current]); throw new Exception("Profile export allowed overwriting startup settings"); }
            catch (TargetInvocationException ex) when (ex.InnerException is System.IO.InvalidDataException) { }
        }
        finally { System.IO.File.Delete(file); }
        settingsField.SetValue(legacy, original);
    }

    private static void TestOverlayProfiles(MainWindow window, Forms.Form legacy)
    {
        new WindowInteropHelper(window).EnsureHandle();
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var panel = (VisualSettingsPanel)window.FindName("VisualPage");
        var general = (SettingsPanel)window.FindName("SettingsPage");
        T Control<T>(string name) where T : class => (T)panel.FindName(name);
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        object Values() => general.GetType().GetMethod("GetValues", flags)!.Invoke(general, null)!;
        void Click(string name) => Control<Wpf.Button>(name).RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
        var editor = Control<Wpf.ComboBox>("OverlayEditorProfile");
        string? OptionName(object item) => (string?)item.GetType().GetProperty("Name")!.GetValue(item);
        void Select(string name) => editor.SelectedItem = editor.Items.Cast<object>().Single(item => OptionName(item) == name);
        void SaveWithDialog(Action<Window> action)
        {
            bool seen = false;
            Exception? failure = null;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
            timer.Tick += (_, _) =>
            {
                var dialog = PresentationSource.CurrentSources.Cast<PresentationSource>().OfType<HwndSource>()
                    .Select(source => source.RootVisual).OfType<Window>()
                    .FirstOrDefault(candidate => candidate.GetType().Name == "VisualProfileSaveWindow");
                if (dialog == null) return;
                timer.Stop();
                seen = true;
                try { action(dialog); }
                catch (Exception ex) { failure = ex; dialog.Close(); }
            };
            timer.Start();
            try { Click("SaveOverlayProfile"); }
            finally { timer.Stop(); }
            if (failure != null) throw failure;
            Check(seen, "Saving an existing changed profile did not ask for a decision");
        }
        var settings = legacy.GetType().GetField("settings", flags)!;
        var path = legacy.GetType().GetField("startupSettingsPath", flags)!;
        object original = settings.GetValue(legacy)!;
        object originalPath = path.GetValue(legacy)!;
        string directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"heimdall-overlay-{Guid.NewGuid():N}");
        System.IO.Directory.CreateDirectory(directory);
        string file = System.IO.Path.Combine(directory, "settings.json");
        try
        {
            path.SetValue(legacy, file);
            general.GetType().GetMethod("SetValues", flags)!.Invoke(general, [original, false]);
            ((Wpf.RadioButton)window.FindName("VisualNav")).IsChecked = true;
            Check(panel.Visibility == Visibility.Visible && general.Visibility == Visibility.Collapsed &&
                  (bool)legacy.GetType().GetField("settingsOpen", flags)!.GetValue(legacy)!,
                "Visual Settings navigation did not keep cursor control paused");
            ((Wpf.RadioButton)window.FindName("SettingsNav")).IsChecked = true;
            Check(panel.Visibility == Visibility.Collapsed && general.Visibility == Visibility.Visible,
                "General and Visual Settings are not separate pages");
            ((Wpf.TextBox)general.FindName("TrackingTimeout")).Text = "900";
            ((Wpf.RadioButton)window.FindName("VisualNav")).IsChecked = true;
            panel.GetType().GetMethod("RefreshProfiles", flags, null, Type.EmptyTypes, null)!.Invoke(panel, null);
            window.GetType().GetMethod("RefreshOverlayProfiles", flags)!.Invoke(window, null);
            Check(editor.Items.Cast<object>().Select(OptionName).SequenceEqual(new[] { "Current", "Gold", "Beam", "Teal" }),
                "Overlay presets or migrated current profile are missing");
            Click("NewOverlayProfile");
            Control<Wpf.TextBox>("OverlayProfileName").Text = "Gold";
            Click("SaveOverlayProfile");
            Check(Control<Wpf.TextBlock>("OverlayMessage").Text.Contains("already exists") && !System.IO.File.Exists(file),
                "Duplicate new profile was accepted");
            Control<Wpf.TextBox>("OverlayProfileName").Text = "Neon";
            Control<Wpf.Slider>("OverlayBorder").Value = 7;
            Control<Wpf.Slider>("OverlayOpacity").Value = 50;
            Control<Wpf.Slider>("OverlayRadius").Value = 20;
            var preview = Control<Wpf.Border>("OverlayPreview");
            var brush = (LinearGradientBrush)preview.BorderBrush;
            Check(preview.BorderThickness.Left == 7 && preview.CornerRadius.TopLeft == 20 &&
                  brush.GradientStops[0].Color.A == 128 && Control<Wpf.TextBlock>("OverlayOpacityLabel").Text.Contains("50%"),
                "Overlay preview did not reflect the slider values");
            Click("SaveOverlayProfile");
            Check(System.IO.File.Exists(file) && editor.Items.Cast<object>().Any(item => OptionName(item) == "Neon") &&
                  (int)settings.GetValue(legacy)!.GetType().GetProperty("TrackingTimeoutMs")!.GetValue(settings.GetValue(legacy))! != 900 &&
                  (int)Values().GetType().GetProperty("TrackingTimeoutMs")!.GetValue(Values())! == 900,
                "First save failed or applied the unrelated General Settings draft");
            var active = (Wpf.ComboBox)window.FindName("ActiveOverlayProfile");
            active.SelectedItem = "Neon";
            Check((string)active.SelectedItem == "Neon",
                "Game Bridge profile selection was not saved");
            var store = typeof(MainWindow).Assembly.GetType("EyeTrackerMouse.SettingsStore")!;
            var persisted = store.GetMethod("Load")!.Invoke(null, [file])!;
            Check(Equals(persisted, settings.GetValue(legacy)), "Selected profile did not persist the active settings");
            Control<Wpf.Slider>("OverlayBorder").Value = 8;
            Select("Gold");
            Select("Neon");
            Check(Control<Wpf.Slider>("OverlayBorder").Value == 8,
                "Switching visual profiles lost an unsaved draft");
            SaveWithDialog(dialog => dialog.Close());
            Check(Equals(persisted, settings.GetValue(legacy)) && Control<Wpf.Slider>("OverlayBorder").Value == 8,
                "Cancelling changed the saved profile or lost the draft");
            SaveWithDialog(dialog =>
            {
                var name = (Wpf.TextBox)dialog.FindName("NewProfileName");
                var saveAs = (Wpf.Button)dialog.FindName("SaveAsNewProfile");
                saveAs.RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
                Check(!string.IsNullOrEmpty(((Wpf.TextBlock)dialog.FindName("NameError")).Text),
                    "Save as new accepted an empty name");
                name.Text = "neon";
                saveAs.RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
                Check(((Wpf.TextBlock)dialog.FindName("NameError")).Text.Contains("already exists"),
                    "Save as new accepted a duplicate name");
                name.Text = "Neon 2";
                saveAs.RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
            });
            Check(editor.Items.Cast<object>().Any(item => OptionName(item) == "Neon 2") &&
                  (string)active.SelectedItem == "Neon" &&
                  (int)settings.GetValue(legacy)!.GetType().GetProperty("SelectionBorderWidth")!.GetValue(settings.GetValue(legacy))! == 7,
                "Save as new overwrote or switched the active profile");
            Select("Neon");
            Control<Wpf.Slider>("OverlayBorder").Value = 9;
            SaveWithDialog(dialog => ((Wpf.Button)dialog.FindName("OverwriteProfile"))
                .RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent)));
            persisted = store.GetMethod("Load")!.Invoke(null, [file])!;
            Check((int)persisted.GetType().GetProperty("SelectionBorderWidth")!.GetValue(persisted)! == 9 &&
                  Equals(persisted, settings.GetValue(legacy)),
                "Overwriting the active profile did not immediately update and persist the overlay");
            object recordingController = legacy.GetType().GetField("recordingController", flags)!.GetValue(legacy)!;
            var recording = recordingController.GetType().GetField("starting", flags)!;
            recording.SetValue(recordingController, true);
            active.SelectedItem = "Beam";
            Check((string)active.SelectedItem == "Neon" &&
                  ((Wpf.TextBlock)window.FindName("ActiveOverlayMessage")).Text.Contains("Stop the recording") &&
                  Equals(persisted, settings.GetValue(legacy)),
                "Recording did not roll back profile selection with a visible error");
            Click("NewOverlayProfile");
            Control<Wpf.TextBox>("OverlayProfileName").Text = "Failed";
            Click("SaveOverlayProfile");
            Check(Control<Wpf.TextBlock>("OverlayMessage").Text.Contains("Stop the recording") &&
                  Equals(persisted, settings.GetValue(legacy)),
                "Recording did not block visual profile saving");
            recording.SetValue(recordingController, false);
            path.SetValue(legacy, System.IO.Path.Combine(file, "settings.json"));
            active.SelectedItem = "Teal";
            Check((string)active.SelectedItem == "Neon" &&
                  ((Wpf.TextBlock)window.FindName("ActiveOverlayMessage")).Text.Contains("Could not save settings") &&
                  Equals(persisted, settings.GetValue(legacy)),
                "Save failure did not roll back profile selection with a visible error");
            Click("SaveOverlayProfile");
            Check(Control<Wpf.TextBlock>("OverlayMessage").Text.Contains("Could not save settings") &&
                  Equals(persisted, settings.GetValue(legacy)), "Visual save failure lost the draft or changed settings");
            path.SetValue(legacy, file);
            Select("Neon");
            Click("DeleteOverlayProfile");
            Check(Control<Wpf.TextBlock>("OverlayMessage").Text.Contains("another active profile"),
                "The active profile could be deleted");
            Select("Neon 2");
            Click("DeleteOverlayProfile");
            Click("ConfirmDeleteOverlayProfile");
            Check(!editor.Items.Cast<object>().Any(item => OptionName(item) == "Neon 2"),
                "Confirmed deletion did not remove the saved profile");
            persisted = settings.GetValue(legacy)!;
            general.GetType().GetMethod("SetValues", flags)!.Invoke(general, [persisted, true]);
            active.SelectedItem = "Teal";
            try { Values(); throw new Exception("Stale imported visual profiles were accepted"); }
            catch (TargetInvocationException ex) when (ex.InnerException is System.IO.InvalidDataException error &&
                                                       error.Message.Contains("Visual profiles changed")) { }
        }
        finally
        {
            path.SetValue(legacy, originalPath);
            settings.SetValue(legacy, original);
            general.GetType().GetMethod("SetValues", flags)!.Invoke(general, [original, false]);
            panel.GetType().GetMethod("RefreshProfiles", flags, null, Type.EmptyTypes, null)!.Invoke(panel, null);
            window.GetType().GetMethod("RefreshOverlayProfiles", flags)!.Invoke(window, null);
            if (System.IO.File.Exists(file)) System.IO.File.Delete(file);
            System.IO.Directory.Delete(directory);
        }
    }

    private static void TestCorrectionPreviewLayout(MainWindow window)
    {
        using var source = new HwndSource(new HwndSourceParameters("Correction preview layout test")
        {
            Width = 1000,
            Height = 700,
            WindowStyle = unchecked((int)0x80000000)
        });
        var page = (Wpf.ScrollViewer)window.FindName("CorrectionPage");
        var parent = (Wpf.Grid)page.Parent;
        parent.Children.Remove(page);
        source.RootVisual = page;
        void Pump()
        {
            var frame = new DispatcherFrame();
            page.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
        }
        Pump();
        var calibrated = (WpfGazeCorrectionView)window.FindName("CalibratedPreviewHost");
        if (Math.Abs(calibrated.ActualWidth - 640) > 1 || Math.Abs(calibrated.ActualHeight - 380) > 1 ||
            Ancestor<Wpf.ScrollContentPresenter>(calibrated) == null)
            throw new Exception("WPF calibration preview has an incorrect size or scroll parent");
        page.ScrollToEnd();
        Pump();
        page.LayoutTransform = new ScaleTransform(1.25, 1.25);
        page.ScrollToTop();
        Pump();
        page.LayoutTransform = Transform.Identity;
        page.Width = 550;
        Pump();
        if (calibrated.ActualWidth >= 640 || calibrated.ActualWidth < 300)
            throw new Exception("Calibration preview did not resize with the page");
        page.Width = double.NaN;
        ((Wpf.RadioButton)window.FindName("ManualCorrection")).IsChecked = true;
        page.ScrollToTop();
        Pump();
        foreach (string name in new[] { "ManualXPreviewHost", "ManualYPreviewHost" })
        {
            var preview = (WpfGazeCorrectionView)window.FindName(name);
            if (Math.Abs(preview.ActualWidth - 420) > 1 || Math.Abs(preview.ActualHeight - 280) > 1)
                throw new Exception($"WPF manual preview {name} has an incorrect size");
            var bitmap = new RenderTargetBitmap(420, 280, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(preview);
            byte[] pixels = new byte[420 * 280 * 4];
            bitmap.CopyPixels(pixels, 420 * 4, 0);
            int coloured = 0;
            for (int i = 0; i < pixels.Length; i += 4)
                if (pixels[i + 2] > 170 && pixels[i + 1] > 100 && pixels[i] < 130) coloured++;
            if (coloured < 30) throw new Exception($"WPF manual preview {name} did not render its curve");
        }
        source.RootVisual = null;
        parent.Children.Add(page);
    }

    private static void TestCorrection(MainWindow window, Forms.Form legacy)
    {
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        T Field<T>(string name) where T : class => (T)legacy.GetType().GetField(name, flags)!.GetValue(legacy)!;
        T Control<T>(string name) where T : class => (T)window.FindName(name);
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        object appliedSettings = legacy.GetType().GetField("settings", flags)!.GetValue(legacy)!;

        Control<Wpf.RadioButton>("CorrectionNav").IsChecked = true;
        Check(Control<Wpf.ScrollViewer>("CorrectionPage").Visibility == Visibility.Visible &&
              Control<System.Windows.Forms.Integration.WindowsFormsHost>("LegacyHost").Visibility == Visibility.Hidden &&
              (bool)legacy.GetType().GetField("settingsOpen", flags)!.GetValue(legacy)!,
            "Correction navigation did not keep configuration safety active");
        Check(Control<WpfGazeCorrectionView>("CalibratedPreviewHost") != null &&
              Control<WpfGazeCorrectionView>("ManualXPreviewHost") != null &&
              Control<WpfGazeCorrectionView>("ManualYPreviewHost") != null,
            "Correction previews are not native WPF controls");

        var strengthX = Control<Wpf.Slider>("StrengthXSlider");
        strengthX.ApplyTemplate();
        Check(strengthX.Template.FindName("PART_Track", strengthX) is WpfPrimitives.Track { Orientation: Wpf.Orientation.Horizontal },
            "Correction slider track is not horizontal");
        var sliderTrack = (WpfPrimitives.Track)strengthX.Template.FindName("PART_Track", strengthX);
        strengthX.Value = 0;
        strengthX.Measure(new System.Windows.Size(400, 24));
        strengthX.Arrange(new Rect(0, 0, 400, 24));
        strengthX.UpdateLayout();
        double start = sliderTrack.Thumb.TranslatePoint(new System.Windows.Point(), strengthX).X;
        strengthX.Value = 100;
        strengthX.UpdateLayout();
        Check(sliderTrack.Thumb.TranslatePoint(new System.Windows.Point(), strengthX).X > start,
            "Correction slider thumb did not move with its value");
        strengthX.Value = 42;
        Check(Field<Forms.TrackBar>("strengthX").Value == 42 &&
              Control<Wpf.TextBlock>("StrengthXLabel").Text.Contains("42%") &&
              sliderTrack.Value == 42,
            "WPF calibration strength did not update the correction draft");
        Field<Forms.TrackBar>("strengthY").Value = 73;
        Check(Control<Wpf.Slider>("StrengthYSlider").Value == 73,
            "Correction strength changes did not update WPF");
        var manual = Control<Wpf.RadioButton>("ManualCorrection");
        var correctionOff = Control<Wpf.RadioButton>("CorrectionOff");
        correctionOff.IsChecked = true;
        Check(Field<Forms.RadioButton>("offMode").Checked &&
              Control<Wpf.Border>("CalibratedCorrectionCard").Visibility == Visibility.Collapsed &&
              Control<Wpf.Border>("ManualCorrectionCard").Visibility == Visibility.Collapsed &&
              legacy.GetType().GetProperty("CorrectionMode", flags)!.GetValue(legacy)!.ToString() == "Off",
            "Turning gaze correction off did not update both interfaces or hide mode-specific controls");
        manual.IsChecked = true;
        Check(Field<Forms.RadioButton>("manualMode").Checked && manual.IsChecked == true &&
              Control<Wpf.Border>("ManualCorrectionCard").Visibility == Visibility.Visible &&
              Control<Wpf.Border>("CalibratedCorrectionCard").Visibility == Visibility.Collapsed,
            "Switching to manual curves did not update both interfaces");
        Control<Wpf.Slider>("ExpoXSlider").Value = 37;
        Field<Forms.TrackBar>("expoY").Value = 61;
        Check(Field<Forms.TrackBar>("expoX").Value == 37 && Control<Wpf.Slider>("ExpoYSlider").Value == 61,
            "Manual expo values did not synchronize");
        var curve = Field<Forms.Control>("manualXPreview");
        var wpfCurve = Control<WpfGazeCorrectionView>("ManualXPreviewHost");
        wpfCurve.Measure(new System.Windows.Size(420, 280));
        wpfCurve.Arrange(new Rect(0, 0, 420, 280));
        var beginDrag = wpfCurve.GetType().GetMethod("BeginDrag", flags)!;
        var dragTo = wpfCurve.GetType().GetMethod("DragTo", flags)!;
        int leftGain = (int)wpfCurve.GetType().GetProperty("LeftGainPercent", flags)!.GetValue(wpfCurve)!;
        int rightGain = (int)wpfCurve.GetType().GetProperty("RightGainPercent", flags)!.GetValue(wpfCurve)!;
        double leftHandleY = 225 - (leftGain - 100) * 1.95;
        double rightHandleY = 225 - (rightGain - 100) * 1.95;
        Check((bool)beginDrag.Invoke(wpfCurve, [new System.Windows.Point(48, leftHandleY)])!,
            $"WPF curve handle did not start dragging (Manual={wpfCurve.Manual}, size={wpfCurve.ActualWidth}x{wpfCurve.ActualHeight}, gain={leftGain}/{rightGain})");
        dragTo.Invoke(wpfCurve, [new System.Windows.Point(48, 127.5)]);
        Check((int)curve.GetType().GetProperty("LeftGainPercent")!.GetValue(curve)! == 150,
            "WPF curve dragging did not update the backend draft");
        Check((bool)beginDrag.Invoke(wpfCurve, [new System.Windows.Point(400, rightHandleY)])!,
            "WPF right curve handle did not start dragging");
        dragTo.Invoke(wpfCurve, [new System.Windows.Point(400, 0)]);
        Check((int)curve.GetType().GetProperty("RightGainPercent")!.GetValue(curve)! == 200,
            "WPF right curve handle did not clamp the backend draft");
        curve.GetType().GetMethod("SetCurve")!.Invoke(curve, [125, 140, 37]);
        legacy.GetType().GetMethod("RefreshCorrectionPreview", flags)!.Invoke(legacy, null);
        Check(Control<Wpf.TextBlock>("ExpoXLabel").Text.Contains(1.25.ToString("F2")) &&
              Control<Wpf.TextBlock>("ExpoXLabel").Text.Contains(1.40.ToString("F2")),
            "Manual curve changes did not update the WPF label");
        Control<Wpf.Button>("ClearCorrectionButton").RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
        Check(Field<Forms.TrackBar>("expoX").Value == 0 && Field<Forms.TrackBar>("expoY").Value == 0 &&
              (int)curve.GetType().GetProperty("LeftGainPercent")!.GetValue(curve)! == 100,
            "Clearing manual curves did not reset the draft");
        Check(ReferenceEquals(appliedSettings, legacy.GetType().GetField("settings", flags)!.GetValue(legacy)),
            "Editing a correction draft unexpectedly applied it");
        Field<Forms.RadioButton>("calibratedMode").Checked = true;
        Check(Control<Wpf.RadioButton>("CalibratedCorrection").IsChecked == true &&
              Control<Wpf.Border>("CalibratedCorrectionCard").Visibility == Visibility.Visible,
            "Backend mode changes did not update WPF");
        Control<Wpf.Button>("ClearCorrectionButton").RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
        Check((bool)legacy.GetType().GetField("calibrationDraftChanged", flags)!.GetValue(legacy)! &&
              ReferenceEquals(appliedSettings, legacy.GetType().GetField("settings", flags)!.GetValue(legacy)),
            "Clearing calibration must remain an unapplied draft");
    }

    private static void TestComboTemplate(MainWindow window)
    {
        using var source = new HwndSource(new HwndSourceParameters("Recorder control test")
        {
            Width = 320,
            Height = 200,
            WindowStyle = unchecked((int)0x80000000)
        });
        var combo = new Wpf.ComboBox
        {
            Style = (Style)window.FindResource("DarkCombo"),
            ItemContainerStyle = ((Wpf.ComboBox)window.FindName("DriftVariant")).ItemContainerStyle,
            ItemsSource = new[] { new ComboOption("First"), new ComboOption("Second") },
            DisplayMemberPath = "Label",
            SelectedIndex = 0,
            Width = 250
        };
        source.RootVisual = new Wpf.StackPanel { Children = { combo } };
        var frame = new DispatcherFrame();
        combo.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
        combo.ApplyTemplate();
        if (combo.Template.FindName("PART_Popup", combo) is not WpfPrimitives.Popup popup ||
            combo.Template.FindName("Toggle", combo) is not WpfPrimitives.ToggleButton toggle)
            throw new Exception("Recorder dropdown is missing its interactive template parts");
        toggle.IsChecked = true;
        if (!combo.IsDropDownOpen)
            throw new Exception("Recorder dropdown button did not open the list");
        toggle.IsChecked = false;
        var peer = new ComboBoxAutomationPeer(combo);
        var expand = (IExpandCollapseProvider)peer.GetPattern(PatternInterface.ExpandCollapse);
        expand.Expand();
        if (!combo.IsDropDownOpen)
            throw new Exception("Recorder dropdown did not open");
        var popupFrame = new DispatcherFrame();
        combo.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => popupFrame.Continue = false));
        Dispatcher.PushFrame(popupFrame);
        if (popup.Child is null || !Descendants(popup.Child).OfType<Wpf.TextBlock>().Any(text => text.Text == "Second"))
            throw new Exception("Recorder dropdown did not render option labels");
        var optionPeer = peer.GetChildren()?.FirstOrDefault(child => child.GetName() == "Second");
        if (optionPeer?.GetPattern(PatternInterface.SelectionItem) is not ISelectionItemProvider select)
            throw new Exception("Recorder dropdown option is not accessible");
        select.Select();
        combo.UpdateLayout();
        if (combo.SelectedItem is not ComboOption { Label: "Second" } ||
            !Descendants(combo).OfType<Wpf.TextBlock>().Any(text => text.Text == "Second"))
            throw new Exception("Recorder dropdown did not change selection");
        expand.Collapse();
        if (combo.IsDropDownOpen)
            throw new Exception("Recorder dropdown did not close");
        source.RootVisual = null;
    }

    private sealed record ComboOption(string Label);

    private static void TestBridge(MainWindow window, Forms.Form legacy)
    {
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var view = (Forms.Control)legacy.GetType().GetField("gameBridgeView", flags)!.GetValue(legacy)!;
        var type = view.GetType();
        var bridgeType = typeof(MainWindow).Assembly.GetType("EyeTrackerMouse.GameBridge")!;
        object controller = type.GetField("controller", flags)!.GetValue(view)!;
        CheckSharedController();
        var bridgeField = controller.GetType().GetField("bridge", flags)!;
        var factoryField = controller.GetType().GetField("createBridge", flags)!;
        var bridgeConstructor = bridgeType.GetConstructor([typeof(int)])!;
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        void CheckSharedController() =>
            Check(ReferenceEquals(controller, legacy.GetType().GetField("gameBridgeController", flags)!.GetValue(legacy)),
                "The host and Game Bridge view do not share the same controller");
        var nav = (Wpf.RadioButton)window.FindName("GameNav");
        nav.IsChecked = true;
        var listener = (Wpf.Button)window.FindName("BridgeListenerButton");
        factoryField.SetValue(controller, Expression.Lambda(factoryField.FieldType,
            Expression.Throw(Expression.New(typeof(SocketException).GetConstructor([typeof(int)])!,
                Expression.Constant(10048)), bridgeType)).Compile());
        bool bridgeErrorSeen = false;
        Exception? bridgeDialogFailure = null;
        var errorTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
        errorTimer.Tick += (_, _) =>
        {
            var dialog = PresentationSource.CurrentSources.Cast<PresentationSource>().OfType<HwndSource>()
                .Select(source => source.RootVisual).OfType<ErrorWindow>().FirstOrDefault();
            if (dialog == null) return;
            errorTimer.Stop();
            bridgeErrorSeen = true;
            try
            {
                Check(dialog.Owner == window && dialog.Title == "Game bridge" &&
                      ((Wpf.TextBlock)dialog.FindName("ErrorHeading")).Text == "Game bridge error" &&
                      System.Windows.Automation.AutomationProperties.GetName((Wpf.Button)dialog.FindName("CloseError")) ==
                          "Close game bridge error" &&
                      ((Wpf.TextBlock)dialog.FindName("ErrorMessage")).Text.Contains("localhost:47321") &&
                      dialog.Background is SolidColorBrush brush &&
                      brush.Color == (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#11141C"),
                    "Game Bridge listener error was not shown in the themed owned dialog");
                ((IInvokeProvider)new ButtonAutomationPeer((Wpf.Button)dialog.FindName("CloseError"))
                    .GetPattern(PatternInterface.Invoke)).Invoke();
            }
            catch (Exception ex) { bridgeDialogFailure = ex; dialog.Close(); }
        };
        errorTimer.Start();
        try { listener.RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent)); }
        finally { errorTimer.Stop(); }
        if (bridgeDialogFailure != null) throw bridgeDialogFailure;
        Check(bridgeErrorSeen && bridgeField.GetValue(controller) == null,
            "Listener failure was hidden or left a listener running");
        factoryField.SetValue(controller, Expression.Lambda(factoryField.FieldType,
            Expression.New(bridgeConstructor, Expression.Constant(0))).Compile());
        listener.RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
        object bridge = bridgeField.GetValue(controller) ?? throw new Exception("WPF did not start the listener");
        int port = (int)bridgeType.GetProperty("Port")!.GetValue(bridge)!;
        using var sender = new UdpClient();
        Check(((Wpf.TextBlock)window.FindName("BridgeListenerLabel")).Text == "Stop listening",
            "Listener startup did not update WPF");
        void Send(string json, long expected)
        {
            byte[] data = Encoding.UTF8.GetBytes(json);
            sender.Send(data, data.Length, new IPEndPoint(IPAddress.Loopback, port));
            Check(SpinWait.SpinUntil(() =>
            {
                var state = bridgeType.GetProperty("State")!.GetValue(bridge)!;
                return (long)state.GetType().GetProperty("Snapshots")!.GetValue(state)! == expected;
            }, 3000), "Game snapshot was not received");
        }
        void Refresh()
        {
            controller.GetType().GetField("nextDiagnosticsUpdate", flags)!.SetValue(controller, 0L);
            object runtime = legacy.GetType().GetField("gameBridgeRuntime", flags)!.GetValue(legacy)!;
            runtime.GetType().GetMethod("Refresh")!.Invoke(runtime, null);
        }

        Check(((Wpf.TextBlock)window.FindName("BridgeSelectionLabel")).Text == "Start Gaze Selection Overlay" &&
              ((Wpf.TextBlock)window.FindName("BridgeClickLabel")).Text == "Enable target clicks",
            "Game Bridge action labels still contain the selection-test or hotkey suffix");
        var profiles = (Wpf.ComboBox)window.FindName("GameProfile");
        var message = (Wpf.TextBlock)window.FindName("GameProfileMessage");
        Check(profiles.IsEnabled && profiles.Items.Count == 1 &&
              profiles.SelectedItem is Wpf.ComboBoxItem { Content: "Slay the Spire 2" } &&
              Equals(profiles.SelectionBoxItem, "Slay the Spire 2"),
            "The supported game is not selected in the profile dropdown");
        object selectedProfile = profiles.SelectedItem;
        foreach (var (name, action) in new[] { ("AddGameProfileButton", "Adding"), ("DeleteGameProfileButton", "Deleting") })
        {
            var button = (Wpf.Button)window.FindName(name);
            Check(button.IsEnabled, $"{action} profile preview is not clickable");
            button.RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
            Check(message.Text.Contains(action) && message.Text.Contains("not implemented") &&
                  profiles.Items.Count == 1 && ReferenceEquals(profiles.SelectedItem, selectedProfile) &&
                  ReferenceEquals(bridgeField.GetValue(controller), bridge),
                $"{action} profile preview changed the profile or game bridge");
        }

        var list = (Wpf.ListView)window.FindName("DiagnosticList");
        Check(list.Visibility == Visibility.Collapsed && list.Items.Count == 0, "Game list should start hidden");
        Send("""{"k":"ui","screen":"combat","win":{"x":0,"y":0,"w":1920,"h":1080,"scale":1},"nodes":[{"id":"card_3","cls":"Card","rect":[640,720,180,260],"z":12,"enabled":true,"hovered":false,"flags":{"playable":true}}]}""", 1);
        Refresh();
        Check(list.Items.Count == 0, "Hidden game list should not be populated");
        var toggle = (Wpf.Button)window.FindName("DiagnosticsButton");
        toggle.RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
        Check(list.Visibility == Visibility.Visible && list.Items.Count == 1, "Game list did not show latest snapshot");
        TestListLayout(list);
        object row = list.Items[0];
        list.SelectedItem = row;
        int changedProperties = 0;
        ((INotifyPropertyChanged)row).PropertyChanged += (_, _) => changedProperties++;
        var rect = TypeDescriptor.GetProperties(row)["Rectangle"]!;
        Check((string)rect.GetValue(row)! == "640, 720, 180, 260", "Initial game row is incorrect");
        Send("""{"k":"ui","screen":"combat","win":{"x":0,"y":0,"w":1920,"h":1080,"scale":1},"nodes":[{"id":"card_3","cls":"Card","rect":[650,720,180,260],"z":12,"enabled":true,"hovered":false,"flags":{"playable":false}}]}""", 2);
        Refresh();
        Check(ReferenceEquals(row, list.Items[0]) && ReferenceEquals(row, list.SelectedItem) &&
              (string)rect.GetValue(row)! == "650, 720, 180, 260" && changedProperties == 2,
            "Game row was replaced or not updated in place");
        Send("""{"k":"ui","screen":"combat","win":{"x":0,"y":0,"w":1920,"h":1080,"scale":1},"nodes":[{"id":"card_3","cls":"Card","rect":[650,720,180,260],"z":12,"enabled":true,"hovered":false,"flags":{"playable":false}},{"id":"end","cls":"Button","rect":[800,700,50,50],"z":13,"enabled":true,"hovered":false}]}""", 3);
        Refresh();
        Check(list.Items.Count == 2 && ReferenceEquals(row, list.Items[0]) && changedProperties == 2,
            "Adding a target reset an unchanged row");
        Send("""{"k":"ui","screen":"combat","win":{"x":0,"y":0,"w":1920,"h":1080,"scale":1},"nodes":[{"id":"card_3","cls":"Card","rect":[650,720,180,260],"z":12,"enabled":true,"hovered":false,"flags":{"playable":false}}]}""", 4);
        Refresh();
        Check(list.Items.Count == 1 && ReferenceEquals(row, list.Items[0]) && ReferenceEquals(row, list.SelectedItem),
            "Removing a target reset an unchanged row");
        object hotkeyWindow = legacy.GetType().GetField("gameBridgeHotkeyWindow", flags)!.GetValue(legacy)!;
        var hotkeyHandle = hotkeyWindow.GetType().GetProperty("Handle")!;
        IntPtr handle = (IntPtr)hotkeyHandle.GetValue(hotkeyWindow)!;
        ((Wpf.RadioButton)window.FindName("StatusNav")).IsChecked = true;
        nav.IsChecked = true;
        Check(handle != IntPtr.Zero && (IntPtr)hotkeyHandle.GetValue(hotkeyWindow)! == handle &&
              ReferenceEquals(row, list.SelectedItem) &&
              ReferenceEquals(profiles.SelectedItem, selectedProfile),
            "Navigation recreated the game hotkey window or lost list selection");
        var selectionButton = (Wpf.Button)window.FindName("BridgeSelectionButton");
        var clickButton = (Wpf.Button)window.FindName("BridgeClickButton");
        selectionButton.RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
        Check(((Wpf.TextBlock)window.FindName("BridgeSelectionLabel")).Text == "Stop Gaze Selection Overlay" &&
              clickButton.IsEnabled, "WPF selection action did not update the shared controller");
        clickButton.RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
        Check(((Wpf.TextBlock)window.FindName("BridgeClickLabel")).Text == "Disable target clicks",
            "WPF target click action did not update the shared controller");
        controller.GetType().GetMethod("SetRecording")!.Invoke(controller, [true]);
        Check(!((Wpf.Button)window.FindName("BridgeListenerButton")).IsEnabled &&
              !clickButton.IsEnabled &&
              ((Wpf.TextBlock)window.FindName("BridgeClickLabel")).Text == "Enable target clicks",
            "Passive recording did not disable bridge actions");
        clickButton.RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
        Check(((Wpf.TextBlock)window.FindName("BridgeClickLabel")).Text == "Enable target clicks",
            "WPF enabled target clicks during passive recording");
        selectionButton.RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
        selectionButton.RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
        Check(!clickButton.IsEnabled &&
              ((Wpf.TextBlock)window.FindName("BridgeClickLabel")).Text == "Enable target clicks",
            "Restarting selection during recording enabled target clicks");
        listener.RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
        Check(ReferenceEquals(bridgeField.GetValue(controller), bridge),
            "WPF stopped the listener while passive recording was active");
        controller.GetType().GetMethod("SetRecording")!.Invoke(controller, [false]);
        Check(((Wpf.Button)window.FindName("BridgeListenerButton")).IsEnabled &&
              clickButton.IsEnabled &&
              ((Wpf.TextBlock)window.FindName("BridgeClickLabel")).Text == "Enable target clicks",
            "Target clicks must remain opt-in after recording");
        selectionButton.RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
        Check(!clickButton.IsEnabled &&
              ((Wpf.TextBlock)window.FindName("BridgeSelectionLabel")).Text == "Start Gaze Selection Overlay",
            "Stopping WPF selection did not disable target clicks");
        Send("""{"k":"ui","screen":"combat","win":{"x":0,"y":0,"w":1920,"h":1080,"scale":1},"nodes":[{"id":"latest","cls":"Button","rect":[800,700,50,50],"z":13,"enabled":true,"hovered":false}]}""", 5);
        controller.GetType().GetMethod("SetDiagnosticsVisible")!.Invoke(controller, [false]);
        Check(list.Visibility == Visibility.Collapsed && list.Items.Count == 0,
            "WPF did not reflect diagnostics hidden directly on the controller");
        controller.GetType().GetMethod("SetDiagnosticsVisible")!.Invoke(controller, [true]);
        Check(list.Visibility == Visibility.Visible && list.Items.Count == 1 &&
              (string)TypeDescriptor.GetProperties(list.Items[0])["Id"]!.GetValue(list.Items[0])! == "latest",
            "WPF did not show the latest controller snapshot without a view refresh");
        ((Wpf.Button)window.FindName("BridgeOverlayButton")).RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
        Check(((Wpf.TextBlock)window.FindName("BridgeOverlayLabel")).Text == "Hide test overlay",
            "WPF did not reflect the controller's overlay change");
        legacy.Enabled = false;
        Check(!listener.IsEnabled && !selectionButton.IsEnabled,
            "WPF bridge actions stayed enabled while the backend was disabled");
        legacy.Enabled = true;
        Check(listener.IsEnabled && selectionButton.IsEnabled,
            "WPF bridge actions did not re-enable with the backend");
        view.Dispose();
        Send("""{"k":"ui","screen":"after-view","win":{"x":0,"y":0,"w":1920,"h":1080,"scale":1},"nodes":[]}""", 6);
        var refreshFrame = new DispatcherFrame();
        long refreshDeadline = Environment.TickCount64 + 3000;
        var refreshProbe = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(10) };
        refreshProbe.Tick += (_, _) =>
        {
            if (((Wpf.TextBlock)window.FindName("BridgeSnapshot")).Text.Contains("after-view") ||
                Environment.TickCount64 >= refreshDeadline)
                refreshFrame.Continue = false;
        };
        refreshProbe.Start();
        try { Dispatcher.PushFrame(refreshFrame); }
        finally { refreshProbe.Stop(); }
        Check(((Wpf.TextBlock)window.FindName("BridgeConnection")).Text.Contains("Receiving snapshots") &&
              ((Wpf.TextBlock)window.FindName("BridgeSnapshot")).Text.Contains("after-view"),
            "WPF bridge status stopped updating after the WinForms view was disposed");
        controller.GetType().GetMethod("SetRecording")!.Invoke(controller, [true]);
        Check(!listener.IsEnabled && !clickButton.IsEnabled,
            "WPF bridge actions did not reflect recording after the WinForms view was disposed");
        controller.GetType().GetMethod("SetRecording")!.Invoke(controller, [false]);
        listener.RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
        Check(list.Items.Count == 0 &&
              ((Wpf.TextBlock)window.FindName("BridgeListenerLabel")).Text == "Start listening" &&
              !((Wpf.Button)window.FindName("BridgeOverlayButton")).IsEnabled &&
              !((Wpf.Button)window.FindName("BridgeSelectionButton")).IsEnabled,
            "WPF did not clear bridge diagnostics and actions after external listener shutdown");
        using var rebound = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));
        toggle.RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
        Check(list.Visibility == Visibility.Collapsed, "Game list did not hide");
    }

    private static void TestListLayout(Wpf.ListView list)
    {
        list.Measure(new System.Windows.Size(400, 320));
        list.Arrange(new Rect(0, 0, 400, 320));
        list.UpdateLayout();
        var visuals = Descendants(list).ToArray();
        var header = visuals.OfType<Wpf.GridViewColumnHeader>().FirstOrDefault(h => Equals(h.Content, "ID"));
        if (header is null)
            throw new Exception("Styled game list did not render column headers");
        header.ApplyTemplate();
        if (header.Template.FindName("PART_HeaderGripper", header) is not WpfPrimitives.Thumb)
            throw new Exception("Styled game list header cannot be resized");
        if (!visuals.OfType<Wpf.GridViewRowPresenter>().Any())
            throw new Exception("Styled game list did not render its row");
        var item = visuals.OfType<Wpf.ListViewItem>().First();
        item.ApplyTemplate();
        var rowSurface = (Wpf.Border)item.Template.FindName("Row", item);
        var rowOutline = (Wpf.Border)item.Template.FindName("FocusOutline", item);
        var rowFocus = item.Template.Triggers.OfType<Trigger>()
            .Single(t => t.Property == UIElement.IsKeyboardFocusedProperty && Equals(t.Value, true));
        if (rowOutline.Opacity != 0 || rowOutline.IsHitTestVisible ||
            !rowFocus.Setters.OfType<Setter>().Any(s => s.TargetName == "FocusOutline" &&
                s.Property == UIElement.OpacityProperty && Equals(s.Value, 1d)))
            throw new Exception("List row focus outline is missing or not connected to the focus state");
        var rowSize = item.RenderSize;
        var rowContentPosition = rowSurface.Child.TransformToAncestor(item).Transform(new System.Windows.Point());
        rowOutline.Opacity = 1;
        list.UpdateLayout();
        if (item.RenderSize != rowSize ||
            rowSurface.Child.TransformToAncestor(item).Transform(new System.Windows.Point()) != rowContentPosition)
            throw new Exception("List row focus outline changed its layout");
        rowOutline.ClearValue(UIElement.OpacityProperty);
        var scroll = visuals.OfType<Wpf.ScrollViewer>().First();
        if (scroll.ScrollableWidth <= 0)
            throw new Exception("Styled game list did not expose horizontal scrolling");
        scroll.ScrollToHorizontalOffset(100);
        scroll.UpdateLayout();
        if (scroll.HorizontalOffset <= 0)
            throw new Exception("Styled game list did not scroll");
        var bar = visuals.OfType<WpfPrimitives.ScrollBar>()
            .First(s => s.Orientation == Wpf.Orientation.Horizontal);
        bar.ApplyTemplate();
        if (bar.Template.FindName("PART_Track", bar) is not WpfPrimitives.Track track ||
            track.Thumb is null ||
            track.IncreaseRepeatButton.Command != WpfPrimitives.ScrollBar.PageRightCommand)
            throw new Exception("Styled horizontal scrollbar is missing its track or commands");
        var rows = (System.Collections.IList)list.ItemsSource;
        int originalCount = rows.Count;
        for (int i = 0; i < 20; i++) rows.Add(rows[0]);
        list.Height = 150;
        list.Measure(new System.Windows.Size(400, 150));
        list.Arrange(new Rect(0, 0, 400, 150));
        list.UpdateLayout();
        if (scroll.ScrollableHeight <= 0)
            throw new Exception("Styled game list did not expose vertical scrolling");
        scroll.ScrollToVerticalOffset(1);
        scroll.UpdateLayout();
        if (scroll.VerticalOffset <= 0)
            throw new Exception("Styled game list did not scroll vertically");
        var verticalBar = Descendants(list).OfType<WpfPrimitives.ScrollBar>()
            .First(s => s.Orientation == Wpf.Orientation.Vertical);
        verticalBar.ApplyTemplate();
        if (verticalBar.Template.FindName("PART_Track", verticalBar) is not WpfPrimitives.Track verticalTrack ||
            verticalTrack.Thumb is null ||
            verticalTrack.IncreaseRepeatButton.Command != WpfPrimitives.ScrollBar.PageDownCommand)
            throw new Exception("Styled vertical scrollbar is missing its track or commands");
        while (rows.Count > originalCount) rows.RemoveAt(rows.Count - 1);
        list.Height = 320;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }

    private static T? Ancestor<T>(DependencyObject child) where T : DependencyObject
    {
        while ((child = VisualTreeHelper.GetParent(child)) != null)
            if (child is T result) return result;
        return null;
    }

}
