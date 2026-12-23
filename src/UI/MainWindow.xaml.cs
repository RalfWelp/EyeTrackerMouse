using System.ComponentModel;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Forms;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Eyeware.BeamEyeTracker;
using EyeTrackerMouse.Targeting;
using Brushes = System.Windows.Media.Brushes;
using BeamPoint = Eyeware.BeamEyeTracker.Point;
using PointF = System.Drawing.PointF;

namespace EyeTrackerMouse;

public partial class MainWindow : Window
{
    private readonly ApplicationServices services;
    private readonly NavigationState navigation;
    private readonly CursorInputGate cursorInputGate;
    private readonly PauseHotkeyHost pauseHotkeyHost;
    private readonly TrackingSession trackingSession;
    private readonly TrackingUpdateTimer timer = new();
    private readonly DisplayLayoutMonitor displayMonitor =
        new(() => Environment.TickCount64, () => SystemInformation.VirtualScreen);
    private HwndSource? windowSource;
    private bool backendReady;
    private bool updatingStatus;
    private bool updatingRecorder;
    private bool updatingCorrection;
    private bool updatingOverlayProfiles;
    private bool updatingGameProfiles;
    private bool updatingNavigation;
    private bool visualSelected;
    private bool directSelected;
    private readonly ObservableCollection<DiagnosticRow> diagnosticRows = new();
    private CalibrationWindow? calibrationWindow;
    private GazeCalibrationOverlayWindow? calibrationOverlayWindow;
    private CalibrationModel? calibrationDraft;
    private bool calibrationDraftChanged;
    private AppSettings correctionDraft = AppSettings.CreateDefault();
    private bool closingAfterShutdown;
    private bool shutdownInProgress;
    private bool hotkeyRegistered;
    private Screen CorrectionScreen => windowSource == null
        ? Screen.PrimaryScreen ?? throw new InvalidOperationException("No display is available.")
        : Screen.FromHandle(windowSource.Handle);
    private System.Drawing.Rectangle CorrectionBounds => CorrectionScreen.Bounds;

    public MainWindow()
    {
        InitializeComponent();
        System.Version? version = typeof(MainWindow).Assembly.GetName().Version;
        AboutVersion.Text = version is null ? "Version unavailable" : $"Version {version.ToString(3)}";
        services = new ApplicationServices();
        navigation = services.Navigation;
        cursorInputGate = services.CursorInputGate;
        pauseHotkeyHost = services.PauseHotkeyHost;
        trackingSession = services.TrackingSession;
        SettingsPage.Initialize(services);
        VisualPage.Initialize(services);
        GazeMap.SizeChanged += (_, _) => UpdateGazeMap();
        trackingSession.StateChanged += (_, _) => UpdateStatus();
        services.RecorderChanged += (_, _) => UpdateRecorder();
        services.SettingsChanged += OnSettingsChanged;
        services.GameBridgeRuntime.Updated += (_, _) => UpdateBridge();
        services.GameBridgeController.DiagnosticsChanged += (_, _) => UpdateDiagnostics();
        services.GameBridgeController.StateChanged += (_, _) => UpdateBridge();
        trackingSession.ToggleCursorControlRequested += ToggleControl;
        trackingSession.ReconnectRequested += Connect;
        trackingSession.MovementModeRequested += SetMovementMode;
        trackingSession.InputError += OnKeyboardClickError;
        timer.Tick += async (_, _) => { await Poll(); services.UpdateRecorderStatus(); };
        navigation.Changed += (_, _) =>
        {
            cursorInputGate.SetConfigurationPageActive(navigation.Index != 0);
            if (navigation.Index != 0) Pause("Cursor control paused while configuring.");
            UpdateNavigation();
        };
        DiagnosticList.ItemsSource = diagnosticRows;
        DriftVariant.ItemsSource = services.RecorderVariants;
        ManualXPreviewHost.CurveChanged += (_, _) => UpdateManualCurve(true);
        ManualYPreviewHost.CurveChanged += (_, _) => UpdateManualCurve(false);
        services.UserMessage += OnApplicationUserMessage;
        Closed += (_, _) =>
        {
            if (windowSource != null) windowSource.RemoveHook(PauseHotkeyWndProc);
            services.UserMessage -= OnApplicationUserMessage;
            services.SettingsChanged -= OnSettingsChanged;
            trackingSession.ToggleCursorControlRequested -= ToggleControl;
            trackingSession.ReconnectRequested -= Connect;
            trackingSession.MovementModeRequested -= SetMovementMode;
            trackingSession.InputError -= OnKeyboardClickError;
            timer.Dispose();
            services.Dispose();
        };
        UpdateNavigation();
        Loaded += (_, _) => InitializeApplication();
        SourceInitialized += (_, _) => AttachPauseHotkeyWindow();
        Closing += OnClosing;
    }

    private void InitializeApplication()
    {
        services.Initialize();
        AppSettings settings = services.Settings;
        correctionDraft = settings;
        calibrationDraft = services.Calibration;
        CalibratedCorrection.IsChecked = settings.CorrectionMode == GazeCorrectionMode.Calibrated;
        ManualCorrection.IsChecked = settings.CorrectionMode == GazeCorrectionMode.Manual;
        CorrectionOff.IsChecked = settings.CorrectionMode == GazeCorrectionMode.Off;
        StrengthXSlider.Value = settings.GazeOffsetStrengthX;
        StrengthYSlider.Value = settings.GazeOffsetStrengthY;
        ExpoXSlider.Value = settings.ManualXExpo;
        ExpoYSlider.Value = settings.ManualYExpo;
        ManualXPreviewHost.UpdateValues(settings, null);
        ManualYPreviewHost.UpdateValues(settings, null);
        correctionDraft = settings;
        UpdateCorrection();
        NavigationPanel.IsEnabled = true;
        backendReady = true;
        cursorInputGate.SetConfigurationPageActive(navigation.Index != 0);
        hotkeyRegistered = services.HotkeyRegistered;
        if (hotkeyRegistered) Connect();
        RefreshGameProfiles();
        UpdateStatus();
        UpdateRecorder();
        UpdateBridge();
        UpdateNavigation();
        timer.Start();
    }

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        AppSettings settings = services.Settings;
        trackingSession.ApplySettings(settings);
        hotkeyRegistered = services.HotkeyRegistered;
        trackingSession.Display.HoldMode = settings.DefaultMode == MovementMode.HoldF9;
        trackingSession.Display.ToggleText = trackingSession.CursorEnabled
            ? $"Pause cursor control ({settings.Shortcut})"
            : $"Enable cursor control ({settings.Shortcut})";
        trackingSession.Display.Instructions = $"{settings.Shortcut} enables or pauses control. Keep a normal mouse available.\n" +
            (settings.KeyboardClickEnabled && trackingSession.KeyboardClick.IsInstalled
                ? $"{settings.ClickKey} performs a left click; hold it to drag."
                : "Keyboard clicking is disabled.");
        SettingsPage.SetValues(settings);
        VisualPage.RefreshProfiles();
        if (!calibrationDraftChanged) calibrationDraft = services.Calibration;
        correctionDraft = settings;
        UpdateCorrection();
        RefreshOverlayProfiles();
        RefreshGameProfiles();
        UpdateStatus();
        UpdateBridge();
    }

    private static string ActiveSettingsText(AppSettings settings) =>
        $"Correction: {settings.CorrectionMode}  |  Offset X/Y: {settings.GazeOffsetStrengthX}% / {settings.GazeOffsetStrengthY}%\n" +
        $"Manual gain X: {settings.ManualXLeftGainPercent / 100.0:F2}×–{settings.ManualXRightGainPercent / 100.0:F2}×, expo {settings.ManualXExpo}%  |  " +
        $"Y: {settings.ManualYLeftGainPercent / 100.0:F2}×–{settings.ManualYRightGainPercent / 100.0:F2}×, expo {settings.ManualYExpo}%\n" +
        $"Kalman: {settings.UseKalman}  |  Adaptive: {settings.UseAdaptiveSmoothing}  |  Dead-zone: {settings.UseVelocityDeadZone}\n" +
        $"Kalman noise: {settings.KalmanProcessNoise} / {settings.KalmanMeasurementNoise}  |  " +
        $"Adaptive process L/M/H: {settings.AdaptiveProcessNoiseLow}/{settings.AdaptiveProcessNoiseMedium}/{settings.AdaptiveProcessNoiseHigh}\n" +
        $"Adaptive measurement L/M/H: {settings.AdaptiveMeasurementNoiseLow}/{settings.AdaptiveMeasurementNoiseMedium}/{settings.AdaptiveMeasurementNoiseHigh}  |  " +
        $"Dead-zone: {settings.DeadZoneThreshold} px/ms, strength {settings.DeadZoneFreezeStrength}\n" +
        $"Smoothing: {settings.Smoothing}  |  Tracking timeout: {settings.TrackingTimeoutMs} ms  |  Auto resume: {settings.AutoResume} ({settings.ResumeWindowMs} ms)\n" +
        $"Default mode: {settings.DefaultMode}  |  Theme: {settings.Theme}  |  Keyboard click: {settings.KeyboardClickEnabled} ({settings.ClickKey})";

    private void Connect()
    {
        services.Connect();
    }

    private void ToggleControl() => services.ToggleCursorControl();

    private void SetMovementMode(bool holdMode) => services.SetMovementMode(holdMode);

    private async Task Poll()
    {
        if (trackingSession.Current == null) return;
        try
        {
            DisplayLayoutCheck displayCheck = displayMonitor.Check(trackingSession.Bounds);
            if (displayCheck != DisplayLayoutCheck.NotDue)
            {
                if (displayCheck == DisplayLayoutCheck.Changed)
                {
                    services.GameBridgeController.Selection.ClearGaze();
                    services.Calibration = calibrationDraft = null;
                    calibrationDraftChanged = false;
                    UpdateCorrection();
                    BeamTrackingClient oldTracking = trackingSession.Detach()
                        ?? throw new InvalidOperationException("The tracking client is no longer connected.");
                    try { await services.StopRecordingAsync(); }
                    finally { oldTracking.Dispose(); }
                    Pause("Display layout changed. Reconnect to Beam and calibrate again.");
                    calibrationWindow?.Abort("The display layout changed. Calibration was cancelled; reconnect to Beam.");
                    calibrationOverlayWindow?.Abort("The display layout changed. Reconnect to Beam and calibrate again.");
                    return;
                }
                if (services.Calibration is CalibrationModel calibration &&
                    !IsCalibrationDisplayAvailable(calibration))
                {
                    services.Calibration = null;
                    UpdateStatus();
                    if (services.RecordingController.GameSource != null) await services.StopRecordingAsync();
                    if (services.Settings.CorrectionMode == GazeCorrectionMode.Calibrated)
                    {
                        Pause("Display layout changed. Gaze calibration is disabled; calibrate again.");
                        calibrationOverlayWindow?.Abort("The calibrated display changed. Calibrate again.");
                    }
                    if (calibrationDraft != null && !IsCalibrationDisplayAvailable(calibrationDraft))
                    {
                        calibrationDraft = null;
                        calibrationDraftChanged = false;
                        UpdateCorrection();
                    }
                }
                if (calibrationWindow != null && !calibrationWindow.MatchesDisplay())
                {
                    calibrationWindow.Abort("The display layout changed. Calibration was cancelled.");
                    return;
                }
            }

            TrackingPollResult<UserState> result = trackingSession.Poll();
            TrackingSampleResult sample = result.Sample;
            UserState state = result.State;
            if (sample.Status == TrackingSampleStatus.NotReceiving)
            {
                LoseTracking("Not receiving tracking data. Start tracking in Beam.");
                return;
            }
            if (sample.Status == TrackingSampleStatus.Lost)
            {
                LoseTracking("Gaze tracking lost.");
                return;
            }
            if (sample.Status == TrackingSampleStatus.New)
            {
                TrackingResumeResult resume = trackingSession.OnFreshGaze(services.Settings.ResumeWindowMs);
                if (resume.Action == TrackingResumeAction.Resumed)
                {
                    trackingSession.Display.ToggleText = $"Pause cursor control ({services.Settings.Shortcut})";
                    trackingSession.Display.TrackingStatus = "Tracking restored; cursor control resumed.";
                }
                else if (resume.Action == TrackingResumeAction.Expired)
                    ShowPausedStatus($"Tracking interruption was too long; press {services.Settings.Shortcut} to resume.",
                        resume.ReleaseSucceeded);
                BeamPoint point = state.UnifiedScreenGaze.PointOfRegard;
                PointF raw = new(point.X, point.Y);
                services.GameBridgeController.Selection.AddGaze(raw, state.UnifiedScreenGaze.Confidence switch
                {
                    TrackingConfidence.High => FixationConfidence.High,
                    TrackingConfidence.Medium => FixationConfidence.Medium,
                    TrackingConfidence.Low => FixationConfidence.Low,
                    _ => FixationConfidence.LostTracking
                });
                calibrationWindow?.AddSample(trackingSession.LastSampleAt, raw);
                AppSettings settings = services.Settings;
                PointF corrected = raw;
                if (settings.CorrectionMode == GazeCorrectionMode.Manual)
                    corrected = ManualGazeCorrection.Correct(raw, CorrectionBounds, settings);
                else if (settings.CorrectionMode == GazeCorrectionMode.Calibrated && services.Calibration is CalibrationModel model)
                    corrected = model.Correct(raw, settings.GazeOffsetStrengthX, settings.GazeOffsetStrengthY);
                calibrationOverlayWindow?.UpdateGaze(raw, corrected);
                bool gazeChanged = trackingSession.GazeDisplay.Set(new StatusGazeSample(raw, corrected,
                    state.UnifiedScreenGaze.Confidence, trackingSession.Bounds));
                string description = $"SDK gaze: {raw.X:F0}, {raw.Y:F0}  |  Corrected: {corrected.X:F0}, {corrected.Y:F0}  |  Confidence: {state.UnifiedScreenGaze.Confidence}";
                if (trackingSession.Display.GazeStatus != description)
                    trackingSession.Display.GazeStatus = description;
                else if (!sample.WasFresh || gazeChanged) UpdateStatus();
                if (!trackingSession.MoveCursor(point, corrected, state.UnifiedScreenGaze.Confidence,
                        trackingSession.Display.HoldMode, out int error))
                    Pause($"Windows could not move the cursor (error {error}).");
            }
            else if (sample.Status == TrackingSampleStatus.Stale)
                LoseTracking("Gaze data is stale.");
        }
        catch (Exception ex)
        {
            services.GameBridgeController.Selection.ClearGaze();
            timer.Stop();
            trackingSession.MarkFaulted();
            calibrationWindow?.Abort($"Could not receive gaze data: {ex.Message}");
            calibrationOverlayWindow?.Abort($"Could not receive gaze data: {ex.Message}");
            Pause($"Beam error: {ex.Message} Close and reopen the prototype to retry.");
            trackingSession.Display.ToggleAvailable = false;
            trackingSession.Display.ReconnectAvailable = false;
        }
    }

    private void LoseTracking(string message)
    {
        services.GameBridgeController.Selection.ClearGaze();
        calibrationWindow?.ClearSamples();
        calibrationOverlayWindow?.ClearGaze(message);
        trackingSession.Display.GazeStatus = "No valid gaze.";
        AppSettings settings = services.Settings;
        TrackingLossResult result = trackingSession.OnTrackingLost(settings.AutoResume, settings.ResumeWindowMs);
        if (result.RecoveryStarted) trackingSession.Display.ToggleText = "Cancel automatic resume";
        switch (result.Action)
        {
            case TrackingLossAction.ReleaseFailed:
                ShowPausedStatus("Could not release the simulated mouse button.", result.ReleaseSucceeded);
                break;
            case TrackingLossAction.Paused:
                ShowPausedStatus($"{message} Cursor control paused; press {settings.Shortcut} after tracking returns.",
                    result.ReleaseSucceeded);
                break;
            case TrackingLossAction.Expired:
                ShowPausedStatus($"Tracking interruption was too long; press {settings.Shortcut} to resume.",
                    result.ReleaseSucceeded);
                break;
            case TrackingLossAction.Waiting:
                trackingSession.Display.TrackingStatus = $"{message} Waiting briefly for tracking; press {settings.Shortcut} to cancel.";
                break;
            case TrackingLossAction.AlreadyPaused:
                trackingSession.Display.TrackingStatus = $"{message} Cursor control paused.";
                break;
            default:
                throw new InvalidOperationException("Unknown tracking loss state.");
        }
    }

    private void Pause(string message) => ShowPausedStatus(message, trackingSession.PauseCursor());

    private void ShowPausedStatus(string message, bool released)
    {
        trackingSession.Display.ToggleText = $"Enable cursor control ({services.Settings.Shortcut})";
        trackingSession.Display.TrackingStatus = released
            ? message
            : "Windows could not release the simulated mouse button. Use a physical mouse to release it.";
    }

    private void OnKeyboardClickError(string message)
    {
        Pause(message);
        if (trackingSession.ReleaseClick()) trackingSession.Display.TrackingStatus = message;
        Dispatcher.BeginInvoke(new Action(() => System.Windows.MessageBox.Show(this, message, "Input error",
            MessageBoxButton.OK, MessageBoxImage.Error)));
    }

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (closingAfterShutdown) return;
        e.Cancel = true;
        if (shutdownInProgress) return;
        shutdownInProgress = true;
        IsEnabled = false;
        timer.Stop();
        trackingSession.PauseCursor();
        try { await services.StopForShutdownAsync(); }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(this, $"Could not stop the active recording cleanly: {ex.Message}",
                "Shutdown", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            trackingSession.StopInput();
            closingAfterShutdown = true;
            // Without an active recording the stop completes synchronously, so this still runs
            // inside the Closing event, where WPF forbids Close(). Close on the next dispatcher pass.
            _ = Dispatcher.BeginInvoke(new Action(Close));
        }
    }

    private void Navigate(object sender, RoutedEventArgs e)
    {
        if (updatingNavigation || sender is not System.Windows.Controls.RadioButton { Tag: string tag }) return;
        if (tag == "direct")
        {
            directSelected = true;
            visualSelected = false;
            if (!navigation.Select(0)) UpdateNavigation();
            return;
        }
        directSelected = false;
        visualSelected = tag == "visual";
        if (visualSelected) tag = "4";
        if (!int.TryParse(tag, out int page)) return;
        if (!navigation.Select(page)) UpdateNavigation();
    }

    private void UpdateNavigation()
    {
        updatingNavigation = true;
        try
        {
            StatusNav.IsChecked = navigation.Index == 0 && !directSelected;
            DirectCursorNav.IsChecked = navigation.Index == 0 && directSelected;
            CorrectionNav.IsChecked = navigation.Index == 1;
            RecorderNav.IsChecked = navigation.Index == 2;
            GameNav.IsChecked = navigation.Index == 3;
            SettingsNav.IsChecked = navigation.Index == 4 && !visualSelected;
            VisualNav.IsChecked = navigation.Index == 4 && visualSelected;
            AboutNav.IsChecked = navigation.Index == 5;
        }
        finally { updatingNavigation = false; }
        bool showStatus = backendReady && navigation.Index == 0 && !directSelected;
        bool showDirect = backendReady && navigation.Index == 0 && directSelected;
        bool showCorrection = backendReady && navigation.Index == 1;
        bool showRecorder = backendReady && navigation.Index == 2;
        bool showGame = backendReady && navigation.Index == 3;
        bool showSettings = backendReady && navigation.Index == 4 && !visualSelected;
        bool showVisual = backendReady && navigation.Index == 4 && visualSelected;
        bool showAbout = backendReady && navigation.Index == 5;
        StatusPage.Visibility = showStatus ? Visibility.Visible : Visibility.Collapsed;
        DirectPage.Visibility = showDirect ? Visibility.Visible : Visibility.Collapsed;
        CorrectionPage.Visibility = showCorrection ? Visibility.Visible : Visibility.Collapsed;
        RecorderPage.Visibility = showRecorder ? Visibility.Visible : Visibility.Collapsed;
        GamePage.Visibility = showGame ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.Visibility = showSettings ? Visibility.Visible : Visibility.Collapsed;
        VisualPage.Visibility = showVisual ? Visibility.Visible : Visibility.Collapsed;
        AboutPage.Visibility = showAbout ? Visibility.Visible : Visibility.Collapsed;
        if (showStatus || showDirect) UpdateStatus();
        if (showCorrection) UpdateCorrection();
        if (showRecorder) UpdateRecorder();
        if (showGame) { UpdateBridge(); UpdateDiagnostics(); }
    }

    private void UpdateStatus()
    {
        updatingStatus = true;
        try
        {
            StatusGazeSample? gaze = trackingSession.GazeDisplay.Current;
            AppSettings settings = services.Settings;
            TrackingDisplayState display = trackingSession.Display;
            SdkStateText.Text = trackingSession.ConnectionDisplay.Status switch
            {
                TrackingConnectionStatus.Faulted => "Error",
                TrackingConnectionStatus.Connected => "Connected",
                _ => "Disconnected"
            };
            SdkStateText.Foreground = trackingSession.ConnectionDisplay.Status switch
            {
                TrackingConnectionStatus.Faulted => Brushes.Salmon,
                TrackingConnectionStatus.Connected => Brushes.LightGreen,
                _ => Brushes.LightGray
            };
            GazeStateText.Text = gaze != null ? "Receiving" : "No fresh gaze";
            GazeStateText.Foreground = gaze != null ? Brushes.LightGreen : Brushes.LightGray;
            CursorStateText.Text = trackingSession.CursorEnabled ? "Enabled" :
                trackingSession.WaitingForResume ? "Waiting to resume" : "Paused";
            CursorStateText.Foreground = trackingSession.CursorEnabled ? Brushes.LightGreen :
                trackingSession.WaitingForResume ? Brushes.Khaki : Brushes.LightGray;
            TrackingText.Text = display.TrackingStatus;
            GazeText.Text = gaze == null ? "No fresh gaze data." : display.GazeStatus;
            RawGazeText.Text = gaze == null ? "—" : $"{gaze.Raw.X:F0}, {gaze.Raw.Y:F0} px";
            CorrectedGazeText.Text = gaze == null ? "—" : $"{gaze.Corrected.X:F0}, {gaze.Corrected.Y:F0} px";
            ConfidenceText.Text = gaze == null ? "SDK confidence: unavailable" : $"SDK confidence: {gaze.Confidence}";
            CorrectionStateText.Text = settings.CorrectionMode switch
            {
                GazeCorrectionMode.Off => "Off",
                GazeCorrectionMode.Manual => "Manual curves",
                _ => services.CalibrationAvailable ? "Calibrated" : "Calibration unavailable"
            };
            FilterStateText.Text = settings.UseKalman
                ? settings.UseAdaptiveSmoothing ? "Kalman · adaptive" : "Kalman · fixed noise"
                : $"Exponential · {settings.Smoothing}";
            DeadZoneStateText.Text = settings.UseVelocityDeadZone ? "On" : "Off";
            RecoveryStateText.Text = settings.AutoResume
                ? $"Auto resume on · timeout {settings.TrackingTimeoutMs} ms"
                : $"Auto resume off · timeout {settings.TrackingTimeoutMs} ms";
            InstructionsText.Text = display.Instructions;
            DirectTrackingText.Text = display.TrackingStatus;
            SettingsText.Text = ActiveSettingsText(settings);
            ToggleButton.Content = display.ToggleText;
            ToggleButton.IsEnabled = backendReady && display.ToggleAvailable;
            ReconnectButton.IsEnabled = backendReady && display.ReconnectAvailable;
            ContinuousMode.IsChecked = !display.HoldMode;
            HoldMode.IsChecked = display.HoldMode;
            HoldMode.Content = $"Move only while {settings.MoveKey} is held";
            UpdateGazeMap();
        }
        finally
        {
            updatingStatus = false;
        }
    }

    private void UpdateGazeMap()
    {
        StatusGazeSample? gaze = trackingSession.GazeDisplay.Current;
        GazeMapFrame.Visibility = RawMarker.Visibility = CorrectedMarker.Visibility = Visibility.Collapsed;
        GazeMapPlaceholder.Text = "Waiting for fresh gaze";
        GazeMapPlaceholder.Visibility = gaze == null ? Visibility.Visible : Visibility.Collapsed;
        if (gaze == null) return;

        System.Drawing.Rectangle bounds = gaze.Bounds;
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            GazeMapPlaceholder.Text = "Virtual desktop unavailable";
            GazeMapPlaceholder.Visibility = Visibility.Visible;
            return;
        }
        double width = Math.Max(0, GazeMap.ActualWidth - 20);
        double height = Math.Max(0, GazeMap.ActualHeight - 20);
        if (width == 0 || height == 0) return;
        double scale = Math.Min(width / bounds.Width, height / bounds.Height);
        var viewport = new Rect((GazeMap.ActualWidth - bounds.Width * scale) / 2,
            (GazeMap.ActualHeight - bounds.Height * scale) / 2, bounds.Width * scale, bounds.Height * scale);
        GazeMapFrame.Width = viewport.Width;
        GazeMapFrame.Height = viewport.Height;
        System.Windows.Controls.Canvas.SetLeft(GazeMapFrame, viewport.Left);
        System.Windows.Controls.Canvas.SetTop(GazeMapFrame, viewport.Top);
        GazeMapFrame.Visibility = Visibility.Visible;
        PlaceGazeMarker(RawMarker, gaze.Raw, bounds, viewport);
        PlaceGazeMarker(CorrectedMarker, gaze.Corrected, bounds, viewport);
    }

    private static void PlaceGazeMarker(System.Windows.Shapes.Ellipse marker, System.Drawing.PointF point,
        System.Drawing.Rectangle bounds, Rect viewport)
    {
        if (!float.IsFinite(point.X) || !float.IsFinite(point.Y) ||
            point.X < bounds.Left || point.X >= bounds.Right || point.Y < bounds.Top || point.Y >= bounds.Bottom)
            return;
        double x = viewport.Left + (point.X - bounds.Left) / bounds.Width * viewport.Width;
        double y = viewport.Top + (point.Y - bounds.Top) / bounds.Height * viewport.Height;
        System.Windows.Controls.Canvas.SetLeft(marker, x - marker.Width / 2);
        System.Windows.Controls.Canvas.SetTop(marker, y - marker.Height / 2);
        marker.Visibility = Visibility.Visible;
    }

    private void MovementModeChanged(object sender, RoutedEventArgs e)
    {
        if (backendReady && !updatingStatus)
            trackingSession.RequestMovementMode(ReferenceEquals(sender, HoldMode));
    }

    private void AttachPauseHotkeyWindow()
    {
        if (windowSource != null) return;
        IntPtr handle = new WindowInteropHelper(this).Handle;
        pauseHotkeyHost.Attach(handle);
        windowSource = HwndSource.FromHwnd(handle)
            ?? throw new InvalidOperationException("Could not attach the pause hotkey to the WPF window.");
        windowSource.AddHook(PauseHotkeyWndProc);
        ThemeManager.ApplyTitleBar(handle, true);
    }

    private void ToggleCursor(object sender, RoutedEventArgs e) => ToggleControl();
    private void Reconnect(object sender, RoutedEventArgs e) => Connect();

    private IntPtr PauseHotkeyWndProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam,
        ref bool handled)
    {
        if (pauseHotkeyHost.IsHotkeyMessage(message, wParam))
        {
            ToggleControl();
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void UpdateCorrection()
    {
        updatingCorrection = true;
        try
        {
            AppSettings draft = correctionDraft;
            GazeCorrectionMode mode = draft.CorrectionMode;
            CalibratedCorrection.IsChecked = mode == GazeCorrectionMode.Calibrated;
            ManualCorrection.IsChecked = mode == GazeCorrectionMode.Manual;
            CorrectionOff.IsChecked = mode == GazeCorrectionMode.Off;
            CalibratedCorrectionCard.Visibility = mode == GazeCorrectionMode.Calibrated ? Visibility.Visible : Visibility.Collapsed;
            ManualCorrectionCard.Visibility = mode == GazeCorrectionMode.Manual ? Visibility.Visible : Visibility.Collapsed;
            StrengthXSlider.Value = draft.GazeOffsetStrengthX;
            StrengthYSlider.Value = draft.GazeOffsetStrengthY;
            ExpoXSlider.Value = draft.ManualXExpo;
            ExpoYSlider.Value = draft.ManualYExpo;
            StrengthXLabel.Text = $"Gaze offset X strength: {draft.GazeOffsetStrengthX}%";
            StrengthYLabel.Text = $"Gaze offset Y strength: {draft.GazeOffsetStrengthY}%";
            ExpoXLabel.Text = $"X gain L/R: {draft.ManualXLeftGainPercent / 100.0:F2}× / {draft.ManualXRightGainPercent / 100.0:F2}×  |  Expo: {draft.ManualXExpo}%";
            ExpoYLabel.Text = $"Y gain L/R: {draft.ManualYLeftGainPercent / 100.0:F2}× / {draft.ManualYRightGainPercent / 100.0:F2}×  |  Expo: {draft.ManualYExpo}%";
            CalibratedPreviewHost.UpdateValues(draft, calibrationDraft);
            ManualXPreviewHost.UpdateValues(draft, null);
            ManualYPreviewHost.UpdateValues(draft, null);
        }
        finally { updatingCorrection = false; }
    }

    private void CorrectionModeChanged(object sender, RoutedEventArgs e)
    {
        if (backendReady && !updatingCorrection)
        {
            GazeCorrectionMode mode = ReferenceEquals(sender, ManualCorrection)
                ? GazeCorrectionMode.Manual
                : ReferenceEquals(sender, CorrectionOff) ? GazeCorrectionMode.Off : GazeCorrectionMode.Calibrated;
            correctionDraft = CorrectionValues() with { CorrectionMode = mode };
            UpdateCorrection();
        }
    }

    private void CorrectionValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!backendReady || updatingCorrection) return;
        correctionDraft = CorrectionValues();
        UpdateCorrection();
    }

    private AppSettings CorrectionValues() => correctionDraft with
    {
        CorrectionMode = ManualCorrection.IsChecked == true ? GazeCorrectionMode.Manual :
            CorrectionOff.IsChecked == true ? GazeCorrectionMode.Off : GazeCorrectionMode.Calibrated,
        GazeOffsetStrengthX = (int)Math.Round(StrengthXSlider.Value),
        GazeOffsetStrengthY = (int)Math.Round(StrengthYSlider.Value),
        ManualXLeftGainPercent = ManualXPreviewHost.LeftGainPercent,
        ManualXRightGainPercent = ManualXPreviewHost.RightGainPercent,
        ManualXExpo = (int)Math.Round(ExpoXSlider.Value),
        ManualYLeftGainPercent = ManualYPreviewHost.LeftGainPercent,
        ManualYRightGainPercent = ManualYPreviewHost.RightGainPercent,
        ManualYExpo = (int)Math.Round(ExpoYSlider.Value)
    };

    private void UpdateManualCurve(bool xAxis)
    {
        if (updatingCorrection) return;
        correctionDraft = CorrectionValues() with
        {
            ManualXLeftGainPercent = xAxis ? ManualXPreviewHost.LeftGainPercent : correctionDraft.ManualXLeftGainPercent,
            ManualXRightGainPercent = xAxis ? ManualXPreviewHost.RightGainPercent : correctionDraft.ManualXRightGainPercent,
            ManualYLeftGainPercent = xAxis ? correctionDraft.ManualYLeftGainPercent : ManualYPreviewHost.LeftGainPercent,
            ManualYRightGainPercent = xAxis ? correctionDraft.ManualYRightGainPercent : ManualYPreviewHost.RightGainPercent
        };
        UpdateCorrection();
    }

    private void ClearCorrection(object sender, RoutedEventArgs e)
    {
        if (CorrectionValues().CorrectionMode == GazeCorrectionMode.Calibrated)
        {
            calibrationDraft = null;
            calibrationDraftChanged = true;
        }
        else
        {
            correctionDraft = correctionDraft with
            {
                ManualXLeftGainPercent = 100, ManualXRightGainPercent = 100, ManualXExpo = 0,
                ManualYLeftGainPercent = 100, ManualYRightGainPercent = 100, ManualYExpo = 0
            };
            ManualXPreviewHost.UpdateValues(correctionDraft, null);
            ManualYPreviewHost.UpdateValues(correctionDraft, null);
            ExpoXSlider.Value = 0;
            ExpoYSlider.Value = 0;
        }
        UpdateCorrection();
    }

    private void LoadCorrection(object sender, RoutedEventArgs e) => LoadCorrectionProfile();
    private void SaveCorrection(object sender, RoutedEventArgs e) => SaveCorrectionProfile();
    private void ApplyCorrection(object sender, RoutedEventArgs e) => ApplyCorrectionSettings();
    private void StartCalibration(object sender, RoutedEventArgs e) => OpenCalibration();
    private void TestCorrection(object sender, RoutedEventArgs e) => OpenCalibrationOverlay();

    private sealed record LegacyManualCurveProfile(
        [property: JsonRequired] int Version,
        [property: JsonRequired] int XStart,
        [property: JsonRequired] int XEnd,
        [property: JsonRequired] int XExpo,
        [property: JsonRequired] int YStart,
        [property: JsonRequired] int YEnd,
        [property: JsonRequired] int YExpo);

    private sealed record ManualCurveProfile(
        [property: JsonRequired] int Version,
        [property: JsonRequired] int XLeftGainPercent,
        [property: JsonRequired] int XRightGainPercent,
        [property: JsonRequired] int XExpo,
        [property: JsonRequired] int YLeftGainPercent,
        [property: JsonRequired] int YRightGainPercent,
        [property: JsonRequired] int YExpo);

    private static int LegacyLeftGain(int outputPercent) => Math.Clamp(100 - 2 * outputPercent, 100, 200);
    private static int LegacyRightGain(int outputPercent) => Math.Clamp(2 * outputPercent - 100, 100, 200);

    private void LoadCorrectionProfile()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "JSON files (*.json)|*.json",
            Title = "Load gaze correction"
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            if (CorrectionValues().CorrectionMode == GazeCorrectionMode.Calibrated)
            {
                CalibrationModel loaded = CalibrationStore.Load(dialog.FileName);
                if (!IsCalibrationDisplayAvailable(loaded))
                    throw new InvalidDataException("Calibration does not match the current display layout.");
                calibrationDraft = loaded;
                calibrationDraftChanged = true;
            }
            else
            {
                using JsonDocument document = JsonDocument.Parse(File.ReadAllText(dialog.FileName));
                if (document.RootElement.ValueKind != JsonValueKind.Object ||
                    !document.RootElement.TryGetProperty("Version", out JsonElement versionElement) ||
                    versionElement.ValueKind != JsonValueKind.Number || !versionElement.TryGetInt32(out int version))
                    throw new InvalidDataException("Manual curve profile has no valid version.");
                AppSettings candidate;
                if (version == 1)
                {
                    var legacy = document.RootElement.Deserialize<LegacyManualCurveProfile>()
                        ?? throw new InvalidDataException("Empty manual curve profile.");
                    if (legacy.XStart is < 0 or > 50 || legacy.XEnd is < 50 or > 100 ||
                        legacy.YStart is < 0 or > 50 || legacy.YEnd is < 50 or > 100 ||
                        legacy.XStart >= legacy.XEnd || legacy.YStart >= legacy.YEnd ||
                        legacy.XExpo is < -100 or > 100 || legacy.YExpo is < -100 or > 100)
                        throw new InvalidDataException("Legacy manual curve profile values are invalid.");
                    candidate = correctionDraft with
                    {
                        CorrectionMode = GazeCorrectionMode.Manual,
                        ManualXLeftGainPercent = LegacyLeftGain(legacy.XStart),
                        ManualXRightGainPercent = LegacyRightGain(legacy.XEnd),
                        ManualXExpo = Math.Abs(legacy.XExpo),
                        ManualYLeftGainPercent = LegacyLeftGain(legacy.YStart),
                        ManualYRightGainPercent = LegacyRightGain(legacy.YEnd),
                        ManualYExpo = Math.Abs(legacy.YExpo)
                    };
                }
                else if (version == 2)
                {
                    var profile = document.RootElement.Deserialize<ManualCurveProfile>()
                        ?? throw new InvalidDataException("Empty manual curve profile.");
                    candidate = correctionDraft with
                    {
                        CorrectionMode = GazeCorrectionMode.Manual,
                        ManualXLeftGainPercent = profile.XLeftGainPercent,
                        ManualXRightGainPercent = profile.XRightGainPercent,
                        ManualXExpo = profile.XExpo,
                        ManualYLeftGainPercent = profile.YLeftGainPercent,
                        ManualYRightGainPercent = profile.YRightGainPercent,
                        ManualYExpo = profile.YExpo
                    };
                }
                else throw new InvalidDataException("Unsupported manual curve profile version.");
                candidate.Validate();
                correctionDraft = candidate;
            }
            UpdateCorrection();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or
                                   InvalidDataException or ArgumentException or NotSupportedException)
        {
            System.Windows.MessageBox.Show(this, $"Could not load gaze correction: {ex.Message}",
                "Gaze correction", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SaveCorrectionProfile()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "JSON files (*.json)|*.json",
            DefaultExt = "json",
            Title = "Save gaze correction",
            FileName = FilenameFormats.Timestamp(DateTime.Now) + ".json"
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            string path = Path.GetFullPath(dialog.FileName);
            if (string.Equals(path, Path.GetFullPath(CalibrationStore.StartupPath), StringComparison.OrdinalIgnoreCase) ||
                string.Equals(path, Path.GetFullPath(SettingsStore.StartupPath), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Use Apply to save startup data; choose another file for export.");
            if (CorrectionValues().CorrectionMode == GazeCorrectionMode.Calibrated)
            {
                if (calibrationDraft == null) throw new InvalidDataException("No calibration to save.");
                CalibrationStore.Save(dialog.FileName, calibrationDraft);
            }
            else
            {
                AppSettings values = CorrectionValues();
                var profile = new ManualCurveProfile(2, values.ManualXLeftGainPercent, values.ManualXRightGainPercent,
                    values.ManualXExpo, values.ManualYLeftGainPercent, values.ManualYRightGainPercent, values.ManualYExpo);
                File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(profile, new JsonSerializerOptions { WriteIndented = true }));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or
                                   ArgumentException or NotSupportedException)
        {
            System.Windows.MessageBox.Show(this, $"Could not save gaze correction: {ex.Message}",
                "Gaze correction", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ApplyCorrectionSettings()
    {
        if (services.RecordingController.GameSource != null || services.RecordingController.Starting)
        {
            System.Windows.MessageBox.Show(this, "Stop the recording before changing gaze correction.",
                "Gaze Recorder", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        string? backup = null;
        bool hadFile = false;
        bool changedFile = false;
        try
        {
            if (calibrationDraftChanged)
            {
                if (calibrationDraft != null && !IsCalibrationDisplayAvailable(calibrationDraft))
                    throw new InvalidDataException("Calibration does not match the current display layout.");
                hadFile = File.Exists(CalibrationStore.StartupPath);
                if (hadFile) backup = File.ReadAllText(CalibrationStore.StartupPath);
                if (calibrationDraft == null) File.Delete(CalibrationStore.StartupPath);
                else CalibrationStore.Save(CalibrationStore.StartupPath, calibrationDraft);
                changedFile = true;
            }
            string? error = services.ApplySettings(CorrectionValues());
            if (error != null) throw new InvalidDataException(error);
            if (calibrationDraftChanged)
            {
                services.Calibration = calibrationDraft;
                calibrationDraftChanged = false;
                trackingSession.ResetFilter();
                UpdateStatus();
            }
            correctionDraft = services.Settings;
            UpdateCorrection();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or
                                   ArgumentException or NotSupportedException)
        {
            string message = $"Could not apply gaze correction: {ex.Message}";
            if (changedFile)
            {
                try
                {
                    if (hadFile) CalibrationStore.SaveText(CalibrationStore.StartupPath, backup!);
                    else File.Delete(CalibrationStore.StartupPath);
                }
                catch (Exception rollback) when (rollback is IOException or UnauthorizedAccessException or
                                                  ArgumentException or NotSupportedException)
                {
                    message += $"\nCould not restore the previous calibration file: {rollback.Message}";
                }
            }
            System.Windows.MessageBox.Show(this, message, "Gaze correction",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static bool IsCalibrationDisplayAvailable(CalibrationModel model) =>
        Screen.AllScreens.Any(screen => model.MatchesScreen(screen.DeviceName, screen.Bounds, SystemInformation.VirtualScreen));

    private void OpenCalibration()
    {
        if (services.RecordingController.GameSource != null || services.RecordingController.Starting)
        {
            System.Windows.MessageBox.Show(this, "Stop the recording before calibrating.", "Gaze Recorder");
            return;
        }
        if (trackingSession.Current == null || !trackingSession.IsFresh())
        {
            System.Windows.MessageBox.Show(this, "Wait for fresh Beam gaze data before calibrating.",
                "Calibration", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        Pause("Cursor control paused for calibration.");
        if (!trackingSession.ReleaseClick())
        {
            System.Windows.MessageBox.Show(this, "Could not release the simulated mouse button. Release it before calibrating.",
                "Calibration", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        using IDisposable inputBlock = cursorInputGate.EnterModal();
        timer.Interval = 5;
        CalibrationWindow? dialog = null;
        try
        {
            dialog = new CalibrationWindow(this, CorrectionScreen, SystemInformation.VirtualScreen);
            calibrationWindow = dialog;
            bool? result;
            try { result = dialog.ShowDialog(); }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
            {
                calibrationWindow = null;
                System.Windows.MessageBox.Show(this, $"Could not open calibration: {ex.Message}",
                    "Calibration", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            calibrationWindow = null;
            if (result != true || dialog.Result == null) return;
            if (!dialog.MatchesDisplay())
            {
                System.Windows.MessageBox.Show(this, "The display layout changed. Calibration was not saved.",
                    "Calibration", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            try { CalibrationStore.Save(CalibrationStore.StartupPath, dialog.Result); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or
                                       ArgumentException or NotSupportedException)
            {
                System.Windows.MessageBox.Show(this, $"Could not save calibration: {ex.Message}\nThe previous calibration remains active.",
                    "Calibration", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            services.Calibration = calibrationDraft = dialog.Result;
            calibrationDraftChanged = false;
            trackingSession.ResetFilter();
            correctionDraft = CorrectionValues();
            UpdateCorrection();
            trackingSession.Display.TrackingStatus = services.Settings.CorrectionMode == GazeCorrectionMode.Calibrated
                ? $"Calibration applied. Fit RMS: {dialog.Result.RootMeanSquareError:F1} px. Cursor control remains paused."
                : "Calibration saved. Select Calibrate correction and Apply to activate it.";
            var savedDialog = new CalibrationSavedWindow(this, dialog.Result.RootMeanSquareError,
                services.Settings.CorrectionMode == GazeCorrectionMode.Manual);
            if (savedDialog.ShowDialog() == true)
                OpenCalibrationOverlay();
        }
        finally
        {
            calibrationWindow = null;
            if (dialog?.IsVisible == true) dialog.Close();
            timer.Interval = 20;
        }
    }

    private void OpenCalibrationOverlay()
    {
        CalibrationModel? calibration = services.Calibration;
        AppSettings settings = services.Settings;
        if (settings.CorrectionMode == GazeCorrectionMode.Calibrated &&
            (calibration == null || !IsCalibrationDisplayAvailable(calibration)))
        {
            System.Windows.MessageBox.Show(this, "A valid calibration for the current display is required.",
                "Gaze calibration overlay test", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (trackingSession.Current == null || trackingSession.ConnectionDisplay.Faulted)
        {
            System.Windows.MessageBox.Show(this, "Connect to Beam before opening the overlay test.",
                "Gaze calibration overlay test", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        Screen? screen = settings.CorrectionMode is GazeCorrectionMode.Manual or GazeCorrectionMode.Off
            ? CorrectionScreen
            : Screen.AllScreens.FirstOrDefault(item =>
                calibration != null && calibration.MatchesScreen(item.DeviceName, item.Bounds, SystemInformation.VirtualScreen));
        if (screen == null)
        {
            System.Windows.MessageBox.Show(this, "The calibrated screen is no longer available.",
                "Gaze correction", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        Pause("Cursor control paused for the gaze calibration overlay test.");
        if (!trackingSession.ReleaseClick())
        {
            System.Windows.MessageBox.Show(this, "Could not release the simulated mouse button. Release it before opening the overlay test.",
                "Gaze calibration overlay test", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        int previousInterval = timer.Interval;
        using IDisposable inputBlock = cursorInputGate.EnterModal();
        timer.Interval = 20;
        GazeCalibrationOverlayWindow? dialog = null;
        try
        {
            dialog = new GazeCalibrationOverlayWindow(this, screen);
            calibrationOverlayWindow = dialog;
            try { dialog.ShowDialog(); }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
            {
                calibrationOverlayWindow = null;
                System.Windows.MessageBox.Show(this, $"Could not open the calibration overlay: {ex.Message}",
                    "Gaze calibration overlay test", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        finally
        {
            calibrationOverlayWindow = null;
            if (dialog?.IsVisible == true) dialog.Close();
            timer.Interval = previousInterval;
        }
    }

    private void UpdateRecorder()
    {
        updatingRecorder = true;
        try
        {
            if (RecordingFolder.Text != services.RecordingDirectory)
                RecordingFolder.Text = services.RecordingDirectory;
            IncludeGame.IsChecked = services.IncludeGame;
            IncludeGame.IsEnabled = backendReady && services.IncludeGameAvailable;
            DriftVariant.SelectedValue = services.RecorderVariant;
            DriftVariant.IsEnabled = backendReady && services.DriftOptionsAvailable;
            StartRecordingButton.IsEnabled = backendReady && services.StartRecordingAvailable;
            StopRecordingButton.IsEnabled = backendReady && services.StopRecordingAvailable;
            RecordingText.Text = string.IsNullOrEmpty(services.RecorderStatus)
                ? "Not recording." : services.RecorderStatus;
        }
        finally
        {
            updatingRecorder = false;
        }
    }

    private void RecordingFolderChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (backendReady && !updatingRecorder)
            services.RecordingDirectory = RecordingFolder.Text;
    }

    private void IncludeGameChanged(object sender, RoutedEventArgs e)
    {
        if (backendReady && !updatingRecorder)
            services.IncludeGame = IncludeGame.IsChecked == true;
    }

    private void DriftVariantChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (backendReady && !updatingRecorder && DriftVariant.SelectedValue is Targeting.DriftVariant variant)
            services.RecorderVariant = variant;
    }

    private void BrowseRecordingFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            InitialDirectory = System.IO.Directory.Exists(services.RecordingDirectory)
                ? services.RecordingDirectory
                : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        if (dialog.ShowDialog(this) == true)
            services.RecordingDirectory = dialog.FolderName;
    }

    private async void StartRecording(object sender, RoutedEventArgs e) => await services.StartRecordingAsync();
    private async void StopRecording(object sender, RoutedEventArgs e) => await services.StopRecordingAsync();

    private void OnApplicationUserMessage(string title, string message, bool error) =>
        System.Windows.MessageBox.Show(this, message, title, MessageBoxButton.OK,
            error ? MessageBoxImage.Error : MessageBoxImage.Warning);

    private void UpdateBridge()
    {
        GameBridgeDisplayState bridge = GameBridgeDisplayState.Create(
            services.GameBridgeController, services.GameBridgeRuntime, services.GameBridgeHotkeyWindow);
        BridgeListenerLabel.Text = bridge.ListenerText;
        BridgeOverlayLabel.Text = bridge.OverlayText;
        BridgeSelectionLabel.Text = bridge.SelectionText;
        BridgeClickLabel.Text = bridge.ClickText;
        BridgeConnection.Text = bridge.ConnectionStatus;
        BridgeSnapshot.Text = bridge.SnapshotStatus;
        BridgeClick.Text = bridge.ClickStatus;
        BridgeError.Text = bridge.ErrorStatus;
        BridgeSelection.Text = bridge.SelectionStatus;
        BridgeListenerButton.IsEnabled = backendReady && bridge.ListenerAvailable;
        GameProfile.IsEnabled = backendReady && GameProfileChangeAllowed();
        BridgeOverlayButton.IsEnabled = backendReady && bridge.OverlayAvailable;
        BridgeSelectionButton.IsEnabled = backendReady && bridge.SelectionAvailable;
        BridgeClickButton.IsEnabled = backendReady && bridge.ClickAvailable;
    }

    private void UpdateDiagnostics()
    {
        GameBridgeController bridge = services.GameBridgeController;
        DiagnosticsLabel.Text = bridge.DiagnosticsVisible ? "Hide element list" : "Show element list";
        DiagnosticList.Visibility = bridge.DiagnosticsVisible ? Visibility.Visible : Visibility.Collapsed;
        GameNode[] nodes = bridge.DiagnosticsSnapshot?.Nodes ?? [];
        for (int i = 0; i < nodes.Length; i++)
        {
            if (i == diagnosticRows.Count) diagnosticRows.Add(new DiagnosticRow());
            diagnosticRows[i].Update(nodes[i]);
        }
        while (diagnosticRows.Count > nodes.Length) diagnosticRows.RemoveAt(diagnosticRows.Count - 1);
    }

    private void ToggleBridge(object sender, RoutedEventArgs e)
    {
        GameBridgeController bridge = services.GameBridgeController;
        if (!backendReady || bridge.Selection.Recording) return;
        if (bridge.ActiveBridge != null)
        {
            bridge.Stop();
            return;
        }
        if (!bridge.Profile.ListenerAvailable) return;
        try { bridge.Start(); }
        catch (SocketException ex) when (bridge.ActiveBridge == null)
        {
            new ErrorWindow(this, "Game bridge",
                $"Could not listen on localhost:{bridge.Profile.Port}: {ex.Message}").ShowDialog();
        }
    }

    private void ToggleBridgeOverlay(object sender, RoutedEventArgs e)
    {
        GameBridgeController bridge = services.GameBridgeController;
        if (backendReady && bridge.ActiveBridge != null) bridge.ToggleOverlay();
    }
    private void ToggleBridgeSelection(object sender, RoutedEventArgs e)
    {
        GameBridgeController bridge = services.GameBridgeController;
        if (backendReady && bridge.ActiveBridge != null) bridge.ToggleSelection();
    }

    private void ToggleBridgeClicks(object sender, RoutedEventArgs e)
    {
        GameBridgeController bridge = services.GameBridgeController;
        if (backendReady && bridge.ActiveBridge != null &&
            bridge.Selection.SelectionRequested && !bridge.Selection.Recording) bridge.ToggleClicks();
    }
    // Profiles change only while the listener is stopped and no recording runs (ROADMAP 3.4).
    private bool GameProfileChangeAllowed()
    {
        GameBridgeController bridge = services.GameBridgeController;
        return bridge.ActiveBridge == null && !bridge.Selection.Recording;
    }

    private void RefreshGameProfiles(string? message = null)
    {
        IGameProfile selected = services.GameBridgeController.Profile;
        updatingGameProfiles = true;
        try
        {
            if (GameProfile.ItemsSource == null)
                GameProfile.ItemsSource = GameProfileRegistry.All.Select(profile => profile.DisplayName).ToArray();
            GameProfile.SelectedItem = selected.DisplayName;
        }
        finally { updatingGameProfiles = false; }
        GameProfileMessage.Text = message ?? selected.Description;
    }

    private void GameProfileChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!backendReady || updatingGameProfiles || GameProfile.SelectedItem is not string name) return;
        IGameProfile profile = GameProfileRegistry.All.First(item => item.DisplayName == name);
        AppSettings current = services.Settings;
        if (current.GameProfile == profile.Id) return;
        if (!GameProfileChangeAllowed())
        {
            RefreshGameProfiles("Stop the game listener and any recording before changing the game profile.");
            return;
        }
        string? error;
        try { error = services.ApplySettings(current with { GameProfile = profile.Id }); }
        catch (System.IO.InvalidDataException ex) { error = ex.Message; }
        RefreshGameProfiles(error == null ? null : $"Could not select game profile: {error}");
        UpdateBridge();
    }

    private void PreviewProfileAction(object sender, RoutedEventArgs e) =>
        GameProfileMessage.Text = ReferenceEquals(sender, AddGameProfileButton)
            ? "Adding game profiles is not implemented yet. The current profile remains unchanged."
            : "Deleting game profiles is not implemented yet. The current profile remains unchanged.";

    private void RefreshOverlayProfiles()
    {
        OverlayProfileSet profiles = services.Settings.GetOverlayProfiles();
        updatingOverlayProfiles = true;
        try
        {
            ActiveOverlayProfile.ItemsSource = profiles.Profiles.Select(profile => profile.Name).ToArray();
            ActiveOverlayProfile.SelectedItem = profiles.ActiveName;
        }
        finally { updatingOverlayProfiles = false; }
    }

    private void ActiveOverlayProfileChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!backendReady || updatingOverlayProfiles || ActiveOverlayProfile.SelectedItem is not string name) return;
        AppSettings current = services.Settings;
        OverlayProfileSet profiles = current.GetOverlayProfiles();
        if (profiles.ActiveName == name) return;
        OverlayProfile selected = profiles.Profiles.First(profile => profile.Name == name);
        AppSettings candidate = selected.ApplyTo(current with
        {
            OverlayProfiles = new OverlayProfileSet { ActiveName = name, Profiles = profiles.Profiles.ToArray() }
        });
        string? error;
        try { error = services.ApplySettings(candidate); }
        catch (System.IO.InvalidDataException ex) { error = ex.Message; }
        if (error != null)
        {
            RefreshOverlayProfiles();
            ActiveOverlayMessage.Text = $"Could not select overlay profile: {error}";
        }
        else
        {
            ActiveOverlayMessage.Text = $"'{name}' is active and saved. Cursor control remains paused.";
        }
    }
    private void ToggleDiagnostics(object sender, RoutedEventArgs e) =>
        services.GameBridgeController.SetDiagnosticsVisible(!services.GameBridgeController.DiagnosticsVisible);

    private sealed class DiagnosticRow : INotifyPropertyChanged
    {
        private string id = "", nodeClass = "", rectangle = "", z = "", enabled = "", hovered = "", flags = "";
        public string Id => id;
        public string Class => nodeClass;
        public string Rectangle => rectangle;
        public string Z => z;
        public string Enabled => enabled;
        public string Hovered => hovered;
        public string Flags => flags;
        public event PropertyChangedEventHandler? PropertyChanged;

        public void Update(GameNode node)
        {
            Set(ref id, node.Id, nameof(Id));
            Set(ref nodeClass, node.Class, nameof(Class));
            Set(ref rectangle, string.Join(", ", node.Rect.Select(value => value.ToString("0.##"))), nameof(Rectangle));
            Set(ref z, node.Z.ToString(), nameof(Z));
            Set(ref enabled, node.Enabled ? "Yes" : "No", nameof(Enabled));
            Set(ref hovered, node.Hovered ? "Yes" : "No", nameof(Hovered));
            Set(ref flags, node.Flags?.GetRawText() ?? "", nameof(Flags));
        }

        private void Set(ref string field, string value, string property)
        {
            if (field == value) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
        }
    }
}
