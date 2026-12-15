using Eyeware.BeamEyeTracker;
using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using EyeTrackerMouse.Targeting;
using BeamPoint = Eyeware.BeamEyeTracker.Point;
using PointF = System.Drawing.PointF;

namespace EyeTrackerMouse;

internal sealed class MainForm : Form
{
    private readonly Label instructions = new() { AutoSize = true };
    private readonly Label status = new() { AutoSize = true, MaximumSize = new Size(750, 0) };
    private readonly Label gazeStatus = new() { AutoSize = true };
    private readonly RadioButton continuous = new() { Text = "Continuous movement", AutoSize = true, Checked = true };
    private readonly RadioButton hold = new() { AutoSize = true };
    private readonly Button toggle = new() { Text = "Enable cursor control (F8)", AutoSize = true };
    private readonly Button reconnect = new() { Text = "Connect to Beam", AutoSize = true };
    private readonly TextBox recordingDirectory = new() { Width = 560 };
    private readonly RecorderState recorderState = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "EyeTrackerMouse", "GazeRecordings"));
    private readonly CheckBox recordGame = new() { Text = "Include game snapshots and clicks (required for replay)", AutoSize = true, Checked = true };
    private readonly FlowLayoutPanel driftOptions = new() { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
    private readonly Button browseRecordingDirectory = new() { Text = "Browse...", AutoSize = true };
    private readonly Button startRecording = new() { Text = "Start recording", AutoSize = true };
    private readonly Button stopRecording = new() { Text = "Stop recording", AutoSize = true, Enabled = false };
    private readonly Label recordingStatus = new() { AutoSize = true, MaximumSize = new Size(1100, 0) };
    private readonly Button calibrationButton = new() { Text = "Calibrate gaze...", AutoSize = true };
    private readonly Button overlayButton = new() { Text = "Gaze calibration overlay test...", AutoSize = true };
    private readonly Label optionsStatus = new() { AutoSize = true, MaximumSize = new Size(1100, 0) };
    private readonly RadioButton calibratedMode = new() { Text = "Calibrate correction", AutoSize = true };
    private readonly RadioButton manualMode = new() { Text = "Manual curves", AutoSize = true };
    private readonly RadioButton offMode = new() { Text = "Correction off", AutoSize = true };
    private readonly TabControl tabs = new() { Dock = DockStyle.Fill };
    private readonly TrackBar strengthX = new() { Minimum = 0, Maximum = 100, Value = 100, TickFrequency = 10, Width = 260 };
    private readonly TrackBar strengthY = new() { Minimum = 0, Maximum = 100, Value = 100, TickFrequency = 10, Width = 260 };
    private readonly TrackBar expoX = new() { Minimum = 0, Maximum = 100, TickFrequency = 10, Width = 240 };
    private readonly TrackBar expoY = new() { Minimum = 0, Maximum = 100, TickFrequency = 10, Width = 240 };
    private readonly Label strengthLabelX = new() { AutoSize = true };
    private readonly Label strengthLabelY = new() { AutoSize = true };
    private readonly Label expoLabelX = new() { AutoSize = true };
    private readonly Label expoLabelY = new() { AutoSize = true };
    private readonly GazeCorrectionView correctionPreview = new();
    private readonly GazeCorrectionView manualXPreview = new() { Manual = true, Axis = "X" };
    private readonly GazeCorrectionView manualYPreview = new() { Manual = true, Axis = "Y" };
    private readonly FlowLayoutPanel calibratedControls = new() { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
    private readonly FlowLayoutPanel manualControls = new() { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
    private SettingsForm? embeddedSettings;
    private readonly TrackingUpdateTimer timer = new();
    private readonly CursorController cursor = new();
    private readonly CursorControlState cursorControl;
    private readonly CursorMovement cursorMovement;
    private readonly TrackingDisplayState trackingDisplay = new();
    private readonly TrackingConnectionDisplayState connectionDisplay = new();
    private readonly NavigationState navigation = new(5);
    private readonly TrackingFreshness freshness = new(Constants.NullDataTimestamp);
    private readonly TrackingGazeDisplayState gazeDisplay;
    private readonly TrackingPoller<UserState> trackingPoller;
    private readonly KeyboardClick keyboardClick;
    private readonly SettingsTransaction settingsTransaction;
    private readonly Icon applicationIcon;
    private AppSettings settings = AppSettings.CreateDefault();
    private readonly string startupSettingsPath = SettingsStore.StartupPath;
    private readonly TrackingConnection<BeamTrackingClient> trackingConnection = new(bounds => new BeamTrackingClient(bounds));
    private BeamTrackingClient? tracking => trackingConnection.Current;
    private readonly RecordingController recordingController;
    private readonly GameBridgeController gameBridgeController;
    private readonly GameSelectionHotkeyWindow gameBridgeHotkeyWindow;
    private readonly GameBridgeRuntime gameBridgeRuntime;
    private GameBridge? recordingGameBridge => recordingController.GameSource as GameBridge;
    private readonly GameBridgeView gameBridgeView;
    private GazeRecorder? recorder => recordingController.Active;
    private Rectangle trackingBounds => trackingConnection.Bounds;
    private CalibrationForm? calibrationForm;
    private GazeCalibrationOverlayForm? overlayForm;
    private CalibrationModel? calibration;
    private CalibrationModel? calibrationDraft;
    private bool calibrationDraftChanged;
    private readonly DisplayLayoutMonitor displayMonitor =
        new(() => Environment.TickCount64, () => SystemInformation.VirtualScreen);
    private bool hotkeyRegistered;
    private bool settingsOpen;
    private bool startingRecording => recordingController.Starting;
    private bool stoppingRecording => recordingController.Stopping;
    private bool closingAfterRecordingStop;
    private Task? activeStartTask;
    private Task? activeStopTask;
    private int hotkeyId = 1;

    public MainForm()
    {
        using (Stream stream = typeof(MainForm).Assembly.GetManifestResourceStream("EyeTrackerMouse.Heimdall.ico")
            ?? throw new InvalidOperationException("The Project Heimdall application icon is missing."))
        using (var icon = new Icon(stream))
            applicationIcon = (Icon)icon.Clone();
        Icon = applicationIcon;
        trackingDisplay.Changed += (_, _) =>
        {
            status.Text = trackingDisplay.TrackingStatus;
            gazeStatus.Text = trackingDisplay.GazeStatus;
            toggle.Text = trackingDisplay.ToggleText;
        };
        keyboardClick = new KeyboardClick(CanClick, OnKeyboardClickError);
        cursorControl = new CursorControlState(cursor.Reset, ReleaseClick, () => Environment.TickCount64);
        cursorMovement = new CursorMovement(() => cursorControl.Enabled,
            () => WindowsInput.IsMoveKeyDown(settings.MoveKey), cursor.Reset, cursor.Move);
        gazeDisplay = new TrackingGazeDisplayState(freshness, () => Environment.TickCount64,
            () => SdkConnected, () => settings.TrackingTimeoutMs);
        trackingPoller = new TrackingPoller<UserState>(freshness, () => Environment.TickCount64);
        gameBridgeController = GameBridgeController.CreateWindows(() => new GameBridge());
        gameBridgeHotkeyWindow = new GameSelectionHotkeyWindow(gameBridgeController.Selection);
        gameBridgeRuntime = new GameBridgeRuntime(gameBridgeController, gameBridgeHotkeyWindow,
            new WindowsGameBridgeOverlayFactory());
        gameBridgeView = new GameBridgeView(gameBridgeController, gameBridgeRuntime, gameBridgeHotkeyWindow);
        recordingController = new RecordingController(recorderState, gameBridgeController.SetRecording);
        settingsTransaction = new SettingsTransaction(
            (id, candidate) => WindowsInput.RegisterPauseHotkey(Handle, id, candidate),
            id => WindowsInput.UnregisterPauseHotkey(Handle, id),
            keyboardClick.Configure,
            candidate => SettingsStore.Save(startupSettingsPath, candidate));
        Text = Program.ProductName;
        ClientSize = new Size(1600, 1000);
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(700, 400);
        var statusTab = new TabPage("Status");
        var correctionTab = new TabPage("Gaze Correction");
        var recorderTab = new TabPage("Gaze Recorder");
        var gameTab = new TabPage("Game Bridge");
        var generalTab = new TabPage("General Settings");
        tabs.TabPages.AddRange([statusTab, correctionTab, recorderTab, gameTab, generalTab]);
        var layout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(16),
            AutoScroll = true
        };
        layout.Controls.Add(instructions);
        layout.Controls.Add(continuous);
        layout.Controls.Add(hold);
        layout.Controls.Add(toggle);
        layout.Controls.Add(reconnect);
        layout.Controls.Add(status);
        layout.Controls.Add(gazeStatus);
        layout.Controls.Add(optionsStatus);
        statusTab.Controls.Add(layout);
        CreateCorrectionUi(correctionTab);
        CreateRecorderUi(recorderTab);
        gameTab.Controls.Add(gameBridgeView);
        gameBridgeController.Selection.SelectionStarted += () => Pause("Cursor control paused for the passive candidate selection test.");
        embeddedSettings = new SettingsForm(settings, ApplySettings, true) { TopLevel = false, FormBorderStyle = FormBorderStyle.None, Dock = DockStyle.Fill };
        generalTab.Controls.Add(embeddedSettings);
        embeddedSettings.Show();
        Controls.Add(tabs);
        tabs.SelectedIndexChanged += (_, _) => navigation.Select(tabs.SelectedIndex);
        navigation.Changed += (_, _) =>
        {
            if (tabs.SelectedIndex != navigation.Index) tabs.SelectedIndex = navigation.Index;
            settingsOpen = navigation.Index != 0;
            if (settingsOpen) Pause("Cursor control paused while configuring.");
            PageChanged?.Invoke(this, EventArgs.Empty);
        };

        toggle.Click += (_, _) => ToggleControl();
        reconnect.Click += (_, _) => Connect();
        calibrationButton.Click += (_, _) => OpenCalibration();
        overlayButton.Click += (_, _) => OpenCalibrationOverlay();
        continuous.CheckedChanged += (_, _) => cursor.Reset();
        hold.CheckedChanged += (_, _) => cursor.Reset();
        timer.Tick += (_, _) => { Poll(); UpdateRecorderStatus(); };
        FormClosing += MainFormClosing;
        Shown += (_, _) =>
        {
            try
            {
                if (File.Exists(startupSettingsPath)) settings = SettingsStore.Load(startupSettingsPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException or NotSupportedException)
            {
                MessageBox.Show(this, $"Could not load saved configuration: {ex.Message}\nDefaults will be used. The saved file has not been changed.",
                    "Configuration", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            try
            {
                if (File.Exists(CalibrationStore.StartupPath))
                {
                    var saved = CalibrationStore.Load(CalibrationStore.StartupPath);
                    if (IsCalibrationDisplayAvailable(saved)) calibration = saved;
                    else MessageBox.Show(this, "Saved calibration does not match the current display layout. Calibrate again.",
                        "Calibration", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException or NotSupportedException)
            {
                MessageBox.Show(this, $"Could not load calibration: {ex.Message}\nGaze correction is disabled.",
                    "Calibration", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            calibrationDraft = calibration;
            embeddedSettings.SetValues(settings);
            SyncCorrectionControls();
            UpdateSettingsUi();
            try
            {
                keyboardClick.Configure(settings.KeyboardClickEnabled, settings.ClickKey);
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
            {
                MessageBox.Show(this, $"Keyboard click is unavailable: {ex.Message}", "Input error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            UpdateSettingsUi();
            hotkeyRegistered = WindowsInput.RegisterPauseHotkey(Handle, hotkeyId, settings);
            if (!hotkeyRegistered)
            {
                trackingDisplay.TrackingStatus = $"Cannot register {settings.Shortcut}. Cursor control is disabled; choose another shortcut in Configuration.";
                toggle.Enabled = false;
            }
            else Connect();
            timer.Start();
        };
        UpdateSettingsUi();
        foreach (Control control in new Control[] { instructions, status, gazeStatus, optionsStatus, toggle, reconnect })
        {
            if (control != status && control != gazeStatus && control != toggle)
                control.TextChanged += (_, _) => StatusChanged?.Invoke(this, EventArgs.Empty);
            control.EnabledChanged += (_, _) => StatusChanged?.Invoke(this, EventArgs.Empty);
        }
        continuous.CheckedChanged += (_, _) => StatusChanged?.Invoke(this, EventArgs.Empty);
        hold.CheckedChanged += (_, _) => StatusChanged?.Invoke(this, EventArgs.Empty);
        EnabledChanged += (_, _) => recorderState.Interactive = Enabled;
    }

    protected override void Dispose(bool disposing)
    {
        try { base.Dispose(disposing); }
        finally
        {
            if (disposing)
            {
                try { timer?.Dispose(); }
                finally
                {
                    try { gameBridgeRuntime?.Dispose(); }
                    finally
                    {
                        try { gameBridgeHotkeyWindow?.Dispose(); }
                        finally
                        {
                            try { gameBridgeController?.Dispose(); }
                            finally { applicationIcon?.Dispose(); }
                        }
                    }
                }
            }
        }
    }

    internal event EventHandler? PageChanged;
    internal event EventHandler? StatusChanged;
    internal event EventHandler? RecorderChanged;
    internal event EventHandler? CorrectionChanged;
    internal event EventHandler? SettingsChanged;
    internal GameBridgeView BridgeView => gameBridgeView;
    internal GameBridgeController BridgeController => gameBridgeController;
    internal GameBridgeRuntime BridgeRuntime => gameBridgeRuntime;
    internal GameSelectionHotkeyWindow BridgeHotkeyWindow => gameBridgeHotkeyWindow;
    internal AppSettings CurrentSettings => settings;
    internal string? ApplySettingsFromUi(AppSettings candidate)
    {
        string? error = ApplySettings(candidate);
        if (error == null) embeddedSettings?.SetValues(candidate);
        return error;
    }
    internal NavigationState Navigation => navigation;
    internal int SelectedPageIndex => navigation.Index;
    internal void SelectPage(int index) => navigation.Select(index);
    internal string StatusInstructions => instructions.Text;
    internal TrackingDisplayState TrackingDisplay => trackingDisplay;
    internal TrackingConnectionDisplayState ConnectionDisplay => connectionDisplay;
    internal string ActiveSettings => optionsStatus.Text;
    internal bool SdkConnected => tracking != null && connectionDisplay.Connected;
    internal bool SdkFaulted => connectionDisplay.Faulted;
    internal bool CursorEnabled => cursorControl.Enabled;
    internal bool WaitingForResume => cursorControl.WaitingForResume;
    internal bool CalibrationAvailable => calibration != null;
    internal TrackingGazeDisplayState GazeDisplay => gazeDisplay;
    internal bool ToggleAvailable => toggle.Enabled;
    internal bool ReconnectAvailable => reconnect.Enabled;
    internal bool HoldMode => hold.Checked;
    internal void SetHoldMode(bool value) => (value ? hold : continuous).Checked = true;
    internal void ToggleFromStatus() => ToggleControl();
    internal void ReconnectFromStatus() => Connect();
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal IWin32Window? RecorderDialogOwner { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal string RecordingDirectory { get => recorderState.Directory; set => recorderState.Directory = value; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool IncludeGame { get => recorderState.IncludeGame; set => recorderState.IncludeGame = value; }
    internal bool IncludeGameAvailable => recorderState.Interactive && recorderState.OptionsEnabled;
    internal bool DriftOptionsAvailable => recorderState.Interactive && recorderState.OptionsEnabled;
    internal bool StartRecordingAvailable => recorderState.Interactive && recorderState.StartEnabled;
    internal bool StopRecordingAvailable => recorderState.Interactive && recorderState.StopEnabled;
    internal string RecorderStatus => recorderState.Status;
    internal IReadOnlyList<RecorderVariantOption> RecorderVariants => RecorderState.Variants;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal DriftVariant RecorderVariant
    {
        get => recorderState.Variant;
        set => recorderState.Variant = value;
    }
    internal Task StartRecordingFromUiAsync() => StartRecordingAsync();
    internal Task StopRecordingFromUiAsync() => StopRecordingAsync();
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal IWin32Window? CorrectionDialogOwner { get; set; }
    private IWin32Window CorrectionOwner => CorrectionDialogOwner ?? this;
    private Screen CorrectionScreen => CorrectionDialogOwner != null
        ? Screen.FromHandle(CorrectionDialogOwner.Handle) : Screen.FromControl(this);
    internal AppSettings CorrectionDraft => CorrectionValues();
    internal CalibrationModel? CorrectionCalibrationDraft => calibrationDraft;
    internal void SetManualCurveFromUi(bool xAxis, int left, int right)
    {
        if (left is < 100 or > 200 || right is < 100 or > 200)
            throw new ArgumentOutOfRangeException(nameof(left), "Manual gain must be between 100 and 200 percent.");
        (xAxis ? manualXPreview : manualYPreview).SetCurve(left, right, xAxis ? expoX.Value : expoY.Value);
        RefreshCorrectionPreview();
    }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool ManualCorrection
    {
        get => manualMode.Checked;
        set => (value ? manualMode : calibratedMode).Checked = true;
    }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal GazeCorrectionMode CorrectionMode
    {
        get => offMode.Checked ? GazeCorrectionMode.Off :
            manualMode.Checked ? GazeCorrectionMode.Manual : GazeCorrectionMode.Calibrated;
        set => (value switch
        {
            GazeCorrectionMode.Off => offMode,
            GazeCorrectionMode.Manual => manualMode,
            _ => calibratedMode
        }).Checked = true;
    }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int CorrectionStrengthX { get => strengthX.Value; set => strengthX.Value = value; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int CorrectionStrengthY { get => strengthY.Value; set => strengthY.Value = value; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int CorrectionExpoX { get => expoX.Value; set => expoX.Value = value; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int CorrectionExpoY { get => expoY.Value; set => expoY.Value = value; }
    internal string CorrectionStrengthLabelX => strengthLabelX.Text;
    internal string CorrectionStrengthLabelY => strengthLabelY.Text;
    internal string CorrectionExpoLabelX => expoLabelX.Text;
    internal string CorrectionExpoLabelY => expoLabelY.Text;
    internal void LoadCorrectionFromUi() => LoadCorrection();
    internal void SaveCorrectionFromUi() => SaveCorrection();
    internal void ClearCorrectionFromUi() => ClearCorrection();
    internal void ApplyCorrectionFromUi() => ApplyCorrection();
    internal void StartCalibrationFromUi() => OpenCalibration();
    internal void TestCorrectionFromUi() => OpenCalibrationOverlay();

    private void UpdateSettingsUi()
    {
        ThemeManager.Apply(this, settings.Theme);
        gameBridgeView.SetSettings(settings);
        embeddedSettings?.UpdateBaseSettings(settings);
        optionsStatus.Text = $"Correction: {settings.CorrectionMode}  |  Offset X/Y: {settings.GazeOffsetStrengthX}% / {settings.GazeOffsetStrengthY}%\n" +
            $"Manual gain X: {settings.ManualXLeftGainPercent / 100.0:F2}×–{settings.ManualXRightGainPercent / 100.0:F2}×, expo {settings.ManualXExpo}%  |  " +
            $"Y: {settings.ManualYLeftGainPercent / 100.0:F2}×–{settings.ManualYRightGainPercent / 100.0:F2}×, expo {settings.ManualYExpo}%\n" +
            $"Kalman: {settings.UseKalman}  |  Adaptive: {settings.UseAdaptiveSmoothing}  |  Dead-zone: {settings.UseVelocityDeadZone}\n" +
            $"Kalman noise: {settings.KalmanProcessNoise} / {settings.KalmanMeasurementNoise}  |  " +
            $"Adaptive process L/M/H: {settings.AdaptiveProcessNoiseLow}/{settings.AdaptiveProcessNoiseMedium}/{settings.AdaptiveProcessNoiseHigh}\n" +
            $"Adaptive measurement L/M/H: {settings.AdaptiveMeasurementNoiseLow}/{settings.AdaptiveMeasurementNoiseMedium}/{settings.AdaptiveMeasurementNoiseHigh}  |  " +
            $"Dead-zone: {settings.DeadZoneThreshold} px/ms, strength {settings.DeadZoneFreezeStrength}\n" +
            $"Smoothing: {settings.Smoothing}  |  Tracking timeout: {settings.TrackingTimeoutMs} ms  |  Auto resume: {settings.AutoResume} ({settings.ResumeWindowMs} ms)\n" +
            $"Default mode: {settings.DefaultMode}  |  Theme: {settings.Theme}  |  Keyboard click: {settings.KeyboardClickEnabled} ({settings.ClickKey})";
        instructions.Text = $"{settings.Shortcut} enables or pauses control. Keep a normal mouse available.\n" +
            (settings.KeyboardClickEnabled && keyboardClick.IsInstalled
                ? $"{settings.ClickKey} performs a left click; hold it to drag."
                : "Keyboard clicking is disabled.");
        continuous.Checked = settings.DefaultMode == MovementMode.Continuous;
        hold.Text = $"Move only while {settings.MoveKey} is held";
        hold.Checked = settings.DefaultMode == MovementMode.HoldF9;
        cursor.ApplySettings(settings);
        trackingDisplay.ToggleText = $"Enable cursor control ({settings.Shortcut})";
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void CreateCorrectionUi(TabPage tab)
    {
        var layout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            Padding = new Padding(16), AutoScroll = true
        };
        var modePanel = new FlowLayoutPanel { AutoSize = true };
        modePanel.Controls.AddRange([calibratedMode, manualMode, offMode]);
        layout.Controls.Add(modePanel);
        var actions = new FlowLayoutPanel { AutoSize = true };
        var load = new Button { Text = "📂 Load...", AutoSize = true };
        var save = new Button { Text = "💾 Save...", AutoSize = true };
        var clear = new Button { Text = "✖ Clear", AutoSize = true };
        var apply = new Button { Text = "✓ Apply", AutoSize = true };
        overlayButton.Text = "◉ Overlay test";
        actions.Controls.AddRange([load, save, clear, apply, overlayButton]);
        layout.Controls.Add(actions);
        calibrationButton.Text = "▶ Start calibration";
        calibratedControls.Controls.Add(calibrationButton);
        calibratedControls.Controls.Add(strengthLabelX);
        calibratedControls.Controls.Add(strengthX);
        calibratedControls.Controls.Add(strengthLabelY);
        calibratedControls.Controls.Add(strengthY);
        correctionPreview.Size = new Size(640, 380);
        calibratedControls.Controls.Add(correctionPreview);
        layout.Controls.Add(calibratedControls);
        manualControls.Controls.Add(new Label
        {
            Text = "X-axis: SDK gaze position (%)   |   Y-axis: gain multiplier (×)\n" +
                   "Dashed line = 1.0×; orange handles set edge gain; yellow dot marks the fixed centre. Expo rises toward the edges.",
            AutoSize = true
        });
        var curves = new FlowLayoutPanel { AutoSize = true };
        var xPanel = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        var yPanel = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        xPanel.Controls.AddRange([manualXPreview, expoLabelX, expoX]);
        yPanel.Controls.AddRange([manualYPreview, expoLabelY, expoY]);
        curves.Controls.AddRange([xPanel, yPanel]);
        manualControls.Controls.Add(curves);
        layout.Controls.Add(manualControls);
        tab.Controls.Add(layout);

        calibratedMode.CheckedChanged += (_, _) => RefreshCorrectionPreview();
        manualMode.CheckedChanged += (_, _) => RefreshCorrectionPreview();
        offMode.CheckedChanged += (_, _) => RefreshCorrectionPreview();
        strengthX.ValueChanged += (_, _) => RefreshCorrectionPreview();
        strengthY.ValueChanged += (_, _) => RefreshCorrectionPreview();
        expoX.ValueChanged += (_, _) => RefreshCorrectionPreview();
        expoY.ValueChanged += (_, _) => RefreshCorrectionPreview();
        manualXPreview.CurveChanged += (_, _) => RefreshCorrectionPreview();
        manualYPreview.CurveChanged += (_, _) => RefreshCorrectionPreview();
        apply.Click += (_, _) => ApplyCorrection();
        load.Click += (_, _) => LoadCorrection();
        save.Click += (_, _) => SaveCorrection();
        clear.Click += (_, _) => ClearCorrection();
        SyncCorrectionControls();
    }

    private void ClearCorrection()
    {
        if (calibratedMode.Checked)
        {
            calibrationDraft = null;
            calibrationDraftChanged = true;
        }
        else
        {
            manualXPreview.SetCurve(100, 100, 0);
            manualYPreview.SetCurve(100, 100, 0);
            expoX.Value = expoY.Value = 0;
        }
        RefreshCorrectionPreview();
    }

    private AppSettings CorrectionValues() => settings with
    {
        CorrectionMode = offMode.Checked ? GazeCorrectionMode.Off :
            manualMode.Checked ? GazeCorrectionMode.Manual : GazeCorrectionMode.Calibrated,
        GazeOffsetStrengthX = strengthX.Value, GazeOffsetStrengthY = strengthY.Value,
        ManualXLeftGainPercent = manualXPreview.LeftGainPercent,
        ManualXRightGainPercent = manualXPreview.RightGainPercent, ManualXExpo = expoX.Value,
        ManualYLeftGainPercent = manualYPreview.LeftGainPercent,
        ManualYRightGainPercent = manualYPreview.RightGainPercent, ManualYExpo = expoY.Value
    };

    private void SyncCorrectionControls()
    {
        manualXPreview.SetCurve(settings.ManualXLeftGainPercent, settings.ManualXRightGainPercent, settings.ManualXExpo);
        manualYPreview.SetCurve(settings.ManualYLeftGainPercent, settings.ManualYRightGainPercent, settings.ManualYExpo);
        strengthX.Value = settings.GazeOffsetStrengthX;
        strengthY.Value = settings.GazeOffsetStrengthY;
        expoX.Value = settings.ManualXExpo;
        expoY.Value = settings.ManualYExpo;
        calibratedMode.Checked = settings.CorrectionMode == GazeCorrectionMode.Calibrated;
        manualMode.Checked = settings.CorrectionMode == GazeCorrectionMode.Manual;
        offMode.Checked = settings.CorrectionMode == GazeCorrectionMode.Off;
        RefreshCorrectionPreview();
    }

    private void RefreshCorrectionPreview()
    {
        calibratedControls.Visible = calibratedMode.Checked;
        manualControls.Visible = manualMode.Checked;
        strengthLabelX.Text = $"Gaze offset X strength: {strengthX.Value}%";
        strengthLabelY.Text = $"Gaze offset Y strength: {strengthY.Value}%";
        expoLabelX.Text = $"X gain L/R: {manualXPreview.LeftGainPercent / 100.0:F2}× / {manualXPreview.RightGainPercent / 100.0:F2}×  |  Expo: {expoX.Value}%";
        expoLabelY.Text = $"Y gain L/R: {manualYPreview.LeftGainPercent / 100.0:F2}× / {manualYPreview.RightGainPercent / 100.0:F2}×  |  Expo: {expoY.Value}%";
        manualXPreview.SetCurve(manualXPreview.LeftGainPercent, manualXPreview.RightGainPercent, expoX.Value);
        manualYPreview.SetCurve(manualYPreview.LeftGainPercent, manualYPreview.RightGainPercent, expoY.Value);
        correctionPreview.Calibration = calibrationDraft;
        correctionPreview.Settings = CorrectionValues();
        correctionPreview.Invalidate();
        CorrectionChanged?.Invoke(this, EventArgs.Empty);
    }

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

    private void LoadCorrection()
    {
        using var dialog = new OpenFileDialog { Filter = "JSON files (*.json)|*.json", Title = "Load gaze correction" };
        if (dialog.ShowDialog(CorrectionOwner) != DialogResult.OK) return;
        try
        {
            if (calibratedMode.Checked)
            {
                var loaded = CalibrationStore.Load(dialog.FileName);
                if (!IsCalibrationDisplayAvailable(loaded)) throw new InvalidDataException("Calibration does not match the current display layout.");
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
                    if (legacy.XStart < 0 || legacy.XStart > 50 || legacy.XEnd < 50 || legacy.XEnd > 100 ||
                        legacy.YStart < 0 || legacy.YStart > 50 || legacy.YEnd < 50 || legacy.YEnd > 100 ||
                        legacy.XStart >= legacy.XEnd || legacy.YStart >= legacy.YEnd ||
                        legacy.XExpo < -100 || legacy.XExpo > 100 || legacy.YExpo < -100 || legacy.YExpo > 100)
                        throw new InvalidDataException("Legacy manual curve profile values are invalid.");
                    candidate = settings with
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
                    candidate = settings with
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
                manualXPreview.SetCurve(candidate.ManualXLeftGainPercent, candidate.ManualXRightGainPercent, candidate.ManualXExpo);
                manualYPreview.SetCurve(candidate.ManualYLeftGainPercent, candidate.ManualYRightGainPercent, candidate.ManualYExpo);
                expoX.Value = candidate.ManualXExpo;
                expoY.Value = candidate.ManualYExpo;
            }
            RefreshCorrectionPreview();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            MessageBox.Show(CorrectionOwner, $"Could not load gaze correction: {ex.Message}", "Gaze correction", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void SaveCorrection()
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "JSON files (*.json)|*.json", DefaultExt = "json", Title = "Save gaze correction",
            FileName = FilenameFormats.Timestamp(DateTime.Now) + ".json"
        };
        if (dialog.ShowDialog(CorrectionOwner) != DialogResult.OK) return;
        try
        {
            string path = Path.GetFullPath(dialog.FileName);
            if (string.Equals(path, Path.GetFullPath(CalibrationStore.StartupPath), StringComparison.OrdinalIgnoreCase) ||
                string.Equals(path, Path.GetFullPath(SettingsStore.StartupPath), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Use Apply to save startup data; choose another file for export.");
            if (calibratedMode.Checked)
            {
                if (calibrationDraft == null) throw new InvalidDataException("No calibration to save.");
                CalibrationStore.Save(dialog.FileName, calibrationDraft);
            }

            else
            {
                var profile = new ManualCurveProfile(2, manualXPreview.LeftGainPercent, manualXPreview.RightGainPercent, expoX.Value,
                    manualYPreview.LeftGainPercent, manualYPreview.RightGainPercent, expoY.Value);
                File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(profile, new JsonSerializerOptions { WriteIndented = true }));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            MessageBox.Show(CorrectionOwner, $"Could not save gaze correction: {ex.Message}", "Gaze correction", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ApplyCorrection()
    {
        if (recordingGameBridge != null || startingRecording)
        {
            MessageBox.Show(CorrectionOwner, "Stop the recording before changing gaze correction.", "Gaze Recorder");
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
            string? error = ApplySettings(CorrectionValues());
            if (error != null) throw new InvalidDataException(error);
            if (calibrationDraftChanged)
            {
                calibration = calibrationDraft;
                calibrationDraftChanged = false;
                cursor.Reset();
                StatusChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            string message = $"Could not apply gaze correction: {ex.Message}";
            if (changedFile)
            {
                try
                {
                    if (hadFile) CalibrationStore.SaveText(CalibrationStore.StartupPath, backup!);
                    else File.Delete(CalibrationStore.StartupPath);
                }
                catch (Exception rollback) when (rollback is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                {
                    message += $"\nCould not restore the previous calibration file: {rollback.Message}";
                }
            }
            MessageBox.Show(CorrectionOwner, message, "Gaze correction", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private string? ApplySettings(AppSettings candidate)
    {
        SettingsTransaction.Result result = settingsTransaction.Apply(settings, candidate,
            recordingGameBridge != null || startingRecording, keyboardClick.KeyHeld, keyboardClick.IsInstalled,
            hotkeyRegistered, hotkeyId);
        hotkeyRegistered = result.HotkeyRegistered;
        hotkeyId = result.HotkeyId;
        if (result.RefreshUi) UpdateSettingsUi();
        if (result.DisableControl) toggle.Enabled = false;
        if (!result.Applied) return result.Error;
        settings = candidate;
        UpdateSettingsUi();
        toggle.Enabled = !connectionDisplay.Faulted;
        Pause("Settings applied. Cursor control is paused.");
        return null;
    }

    private void Connect()
    {
        if (recorder != null || startingRecording || stoppingRecording) return;
        gameBridgeController.Selection.ClearGaze();
        Pause("Connecting to Beam...");
        trackingConnection.Disconnect();
        connectionDisplay.SetDisconnected();
        freshness.Reset();
        gazeDisplay.Clear();
        trackingDisplay.GazeStatus = "";
        try
        {
            trackingConnection.Connect(SystemInformation.VirtualScreen);
            connectionDisplay.SetConnected();
            trackingDisplay.TrackingStatus = "Connected to the SDK. Start Beam and its tracking; cursor control is paused.";
        }
        catch (Exception ex) when (ex is InvalidOperationException or DllNotFoundException or
                                   BadImageFormatException or EntryPointNotFoundException)
        {
            connectionDisplay.SetFaulted();
            trackingDisplay.TrackingStatus = $"Cannot connect to Beam: {ex.Message}";
        }
        UpdateRecorderStatus();
    }

    private void ToggleControl()
    {
        if (cursorControl.Enabled)
        {
            Pause("Cursor control paused.");
            return;
        }
        if (cursorControl.WaitingForResume)
        {
            Pause("Automatic resume cancelled.");
            return;
        }
        CursorEnableResult result = cursorControl.TryEnable(hotkeyRegistered, settingsOpen,
            recordingGameBridge != null, startingRecording, gameBridgeController.Selection.SelectionRequested,
            tracking != null && freshness.IsFresh(Environment.TickCount64, settings.TrackingTimeoutMs));
        if (result == CursorEnableResult.Blocked) return;
        if (result == CursorEnableResult.NoFreshGaze)
        {
            trackingDisplay.TrackingStatus = "Cannot enable: wait for fresh, valid Beam gaze data.";
            return;
        }
        trackingDisplay.ToggleText = $"Pause cursor control ({settings.Shortcut})";
        trackingDisplay.TrackingStatus = hold.Checked ? $"Enabled. Hold {settings.MoveKey} to move the cursor." : $"Enabled. Press {settings.Shortcut} to pause.";
    }

    private async void Poll()
    {
        if (tracking == null) return;
        try
        {
            DisplayLayoutCheck displayCheck = displayMonitor.Check(trackingBounds);
            if (displayCheck != DisplayLayoutCheck.NotDue)
            {
                if (displayCheck == DisplayLayoutCheck.Changed)
                {
                    gameBridgeController.Selection.ClearGaze();
                    calibration = null;
                    calibrationDraft = null;
                    calibrationDraftChanged = false;
                    RefreshCorrectionPreview();
                    freshness.Invalidate();
                    gazeDisplay.Clear();
                    BeamTrackingClient oldTracking = trackingConnection.Detach()
                        ?? throw new InvalidOperationException("The tracking client is no longer connected.");
                    connectionDisplay.SetDisconnected();
                    StatusChanged?.Invoke(this, EventArgs.Empty);
                    try { await StopRecordingAsync(); }
                    finally { oldTracking.Dispose(); }
                    Pause("Display layout changed. Reconnect to Beam and calibrate again.");
                    if (calibrationForm != null)
                    {
                        timer.Stop();
                        calibrationForm.Abort("The display layout changed. Calibration was cancelled; reconnect to Beam.");
                        timer.Start();
                    }
                    if (overlayForm != null)
                    {
                        timer.Stop();
                        overlayForm.Abort("The display layout changed. Reconnect to Beam and calibrate again.");
                        timer.Start();
                    }
                    return;
                }
                if (calibration != null && !IsCalibrationDisplayAvailable(calibration))
                {
                    calibration = null;
                    StatusChanged?.Invoke(this, EventArgs.Empty);
                    if (recordingGameBridge != null) await StopRecordingAsync();
                    if (settings.CorrectionMode == GazeCorrectionMode.Calibrated)
                    {
                        Pause("Display layout changed. Gaze calibration is disabled; calibrate again.");
                        if (overlayForm != null)
                        {
                            timer.Stop();
                            overlayForm.Abort("The calibrated display changed. Calibrate again.");
                            timer.Start();
                        }
                    }
                    if (calibrationDraft != null && !IsCalibrationDisplayAvailable(calibrationDraft))
                    {
                        calibrationDraft = null;
                        calibrationDraftChanged = false;
                        RefreshCorrectionPreview();
                    }
                }
                if (calibrationForm != null && !calibrationForm.MatchesDisplay())
                {
                    timer.Stop();
                    calibrationForm.Abort("The display layout changed. Calibration was cancelled.");
                    timer.Start();
                    return;
                }
            }
            TrackingPollResult<UserState> result = trackingPoller.Poll(tracking, settings.TrackingTimeoutMs);
            UserState state = result.State;
            TrackingSampleResult sample = result.Sample;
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
                TrackingResumeResult resume = cursorControl.OnFreshGaze(settings.ResumeWindowMs);
                if (resume.Action == TrackingResumeAction.Resumed)
                {
                    trackingDisplay.ToggleText = $"Pause cursor control ({settings.Shortcut})";
                    trackingDisplay.TrackingStatus = "Tracking restored; cursor control resumed.";
                }
                else if (resume.Action == TrackingResumeAction.Expired)
                    ShowPausedStatus($"Tracking interruption was too long; press {settings.Shortcut} to resume.",
                        resume.ReleaseSucceeded);
                BeamPoint point = state.UnifiedScreenGaze.PointOfRegard;
                PointF raw = new(point.X, point.Y);
                gameBridgeController.Selection.AddGaze(raw, state.UnifiedScreenGaze.Confidence switch
                {
                    TrackingConfidence.High => FixationConfidence.High,
                    TrackingConfidence.Medium => FixationConfidence.Medium,
                    TrackingConfidence.Low => FixationConfidence.Low,
                    _ => FixationConfidence.LostTracking
                });
                calibrationForm?.AddSample(freshness.LastSampleAt, raw);
                PointF corrected = raw;
                if (settings.CorrectionMode == GazeCorrectionMode.Manual)
                    corrected = ManualGazeCorrection.Correct(raw, CorrectionScreen.Bounds, settings);
                else if (settings.CorrectionMode == GazeCorrectionMode.Calibrated && calibration != null)
                    corrected = calibration.Correct(raw, settings.GazeOffsetStrengthX, settings.GazeOffsetStrengthY);
                overlayForm?.UpdateGaze(raw, corrected);
                bool gazeChanged = gazeDisplay.Set(new StatusGazeSample(raw, corrected, state.UnifiedScreenGaze.Confidence, trackingBounds));
                string gazeDescription = $"SDK gaze: {raw.X:F0}, {raw.Y:F0}  |  Corrected: {corrected.X:F0}, {corrected.Y:F0}  |  Confidence: {state.UnifiedScreenGaze.Confidence}";
                if (trackingDisplay.GazeStatus != gazeDescription) trackingDisplay.GazeStatus = gazeDescription;
                else if (!sample.WasFresh || gazeChanged) StatusChanged?.Invoke(this, EventArgs.Empty);
                if (!cursorMovement.Process(point, corrected, state.UnifiedScreenGaze.Confidence, hold.Checked, out int error))
                    Pause($"Windows could not move the cursor (error {error}).");
            }
            else if (sample.Status == TrackingSampleStatus.Stale)
            {
                LoseTracking("Gaze data is stale.");
            }
        }
        catch (Exception ex)
        {
            gameBridgeController.Selection.ClearGaze();
            timer.Stop();
            connectionDisplay.SetFaulted();
            freshness.Invalidate();
            gazeDisplay.Clear();
            calibrationForm?.Abort($"Could not receive gaze data: {ex.Message}");
            overlayForm?.Abort($"Could not receive gaze data: {ex.Message}");
            Pause($"Beam error: {ex.Message} Close and reopen the prototype to retry.");
            toggle.Enabled = false;
            reconnect.Enabled = false;
        }
    }

    private void LoseTracking(string message)
    {
        gameBridgeController.Selection.ClearGaze();
        freshness.Invalidate();
        gazeDisplay.Clear();
        calibrationForm?.ClearSamples();
        overlayForm?.ClearGaze(message);
        trackingDisplay.GazeStatus = "No valid gaze.";
        TrackingLossResult result = cursorControl.OnTrackingLost(settings.AutoResume, settings.ResumeWindowMs);
        if (result.RecoveryStarted)
            trackingDisplay.ToggleText = "Cancel automatic resume";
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
                trackingDisplay.TrackingStatus = $"{message} Waiting briefly for tracking; press {settings.Shortcut} to cancel.";
                break;
            case TrackingLossAction.AlreadyPaused:
                trackingDisplay.TrackingStatus = $"{message} Cursor control paused.";
                break;
            default:
                throw new InvalidOperationException("Unknown tracking loss state.");
        }
    }

    private void Pause(string message)
    {
        ShowPausedStatus(message, cursorControl.Pause());
    }

    private void ShowPausedStatus(string message, bool released)
    {
        trackingDisplay.ToggleText = $"Enable cursor control ({settings.Shortcut})";
        trackingDisplay.TrackingStatus = released ? message : "Windows could not release the simulated mouse button. Use a physical mouse to release it.";
    }

    private static bool IsCalibrationDisplayAvailable(CalibrationModel model) =>
        Screen.AllScreens.Any(screen => model.MatchesScreen(screen.DeviceName, screen.Bounds, SystemInformation.VirtualScreen));

    private void OpenCalibration()
    {
        if (recordingGameBridge != null || startingRecording)
        {
            MessageBox.Show(CorrectionOwner, "Stop the recording before calibrating.", "Gaze Recorder");
            return;
        }
        if (tracking == null || !freshness.IsFresh(Environment.TickCount64, settings.TrackingTimeoutMs))
        {
            MessageBox.Show(CorrectionOwner, "Wait for fresh Beam gaze data before calibrating.", "Calibration",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Pause("Cursor control paused for calibration.");
        if (!ReleaseClick())
        {
            MessageBox.Show(CorrectionOwner, "Could not release the simulated mouse button. Release it before calibrating.",
                "Calibration", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        bool wasSettingsOpen = settingsOpen;
        settingsOpen = true;
        timer.Interval = 5;
        try
        {
            using var dialog = new CalibrationForm(CorrectionScreen, SystemInformation.VirtualScreen);
            calibrationForm = dialog;
            DialogResult result = dialog.ShowDialog(CorrectionOwner);
            calibrationForm = null;
            if (result != DialogResult.OK || dialog.Result == null) return;
            if (!dialog.MatchesDisplay())
            {
                MessageBox.Show(CorrectionOwner, "The display layout changed. Calibration was not saved.",
                    "Calibration", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            try
            {
                CalibrationStore.Save(CalibrationStore.StartupPath, dialog.Result);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException)
            {
                MessageBox.Show(CorrectionOwner, $"Could not save calibration: {ex.Message}\nThe previous calibration remains active.",
                    "Calibration", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            calibration = dialog.Result;
            calibrationDraft = calibration;
            calibrationDraftChanged = false;
            RefreshCorrectionPreview();
            cursor.Reset();
            trackingDisplay.TrackingStatus = settings.CorrectionMode == GazeCorrectionMode.Calibrated
                ? $"Calibration applied. Fit RMS: {calibration.RootMeanSquareError:F1} px. Cursor control remains paused."
                : "Calibration saved. Select Calibrate correction and Apply to activate it.";
            if (MessageBox.Show(CorrectionOwner,
                    $"Calibration saved.\nFit RMS error: {calibration.RootMeanSquareError:F1} px (training points).\n" +
                    (settings.CorrectionMode == GazeCorrectionMode.Manual ? "Manual correction remains active until you select Calibrate correction and Apply.\n" : "") +
                    "\nOpen the overlay test for the currently applied correction?",
                    "Calibration", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                OpenCalibrationOverlay();
        }
        finally
        {
            calibrationForm = null;
            timer.Interval = 20;
            settingsOpen = wasSettingsOpen;
        }
    }

    private void OpenCalibrationOverlay()
    {
        if (settings.CorrectionMode == GazeCorrectionMode.Calibrated &&
            (calibration == null || !IsCalibrationDisplayAvailable(calibration)))
        {
            MessageBox.Show(CorrectionOwner, "A valid calibration for the current display is required.", "Gaze calibration overlay test",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (tracking == null || connectionDisplay.Faulted)
        {
            MessageBox.Show(CorrectionOwner, "Connect to Beam before opening the overlay test.", "Gaze calibration overlay test",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Screen? screen = settings.CorrectionMode is GazeCorrectionMode.Manual or GazeCorrectionMode.Off
            ? CorrectionScreen
            : Screen.AllScreens.FirstOrDefault(item =>
                calibration != null && calibration.MatchesScreen(item.DeviceName, item.Bounds, SystemInformation.VirtualScreen));
        if (screen == null)
        {
            MessageBox.Show(CorrectionOwner, "The calibrated screen is no longer available.", "Gaze correction overlay test",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Pause("Cursor control paused for the gaze calibration overlay test.");
        if (!ReleaseClick())
        {
            MessageBox.Show(CorrectionOwner, "Could not release the simulated mouse button. Release it before opening the overlay test.",
                "Gaze calibration overlay test", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        bool wasSettingsOpen = settingsOpen;
        int previousInterval = timer.Interval;
        settingsOpen = true;
        timer.Interval = 20;
        try
        {
            using var dialog = new GazeCalibrationOverlayForm(screen);
            overlayForm = dialog;
            dialog.ShowDialog(CorrectionOwner);
        }
        finally
        {
            overlayForm = null;
            timer.Interval = previousInterval;
            settingsOpen = wasSettingsOpen;
        }
    }

    private bool CanClick() => cursorControl.Enabled && !settingsOpen && tracking != null &&
        freshness.IsFresh(Environment.TickCount64, settings.TrackingTimeoutMs);

    private bool ReleaseClick() => keyboardClick.Release();

    private void OnKeyboardClickError(string message)
    {
        Pause(message);
        if (ReleaseClick()) trackingDisplay.TrackingStatus = message;
        if (IsHandleCreated && !IsDisposed && !Disposing)
            BeginInvoke(() => MessageBox.Show(this, message, "Input error", MessageBoxButtons.OK, MessageBoxIcon.Error));
        else
            MessageBox.Show(message, "Input error", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WindowsInput.HotkeyMessage && m.WParam == (IntPtr)hotkeyId) ToggleControl();
        base.WndProc(ref m);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        timer.Stop();
        timer.Dispose();
        keyboardClick.Dispose();
        if (hotkeyRegistered) WindowsInput.UnregisterPauseHotkey(Handle, hotkeyId);
        trackingConnection.Dispose();
        base.OnFormClosed(e);
    }

    private void CreateRecorderUi(TabPage tab)
    {
        recordingDirectory.Text = recorderState.Directory;
        var layout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            Padding = new Padding(16), AutoScroll = true
        };
        layout.Controls.Add(new Label
        {
            Text = "Record raw Beam gaze and head-pose samples as JSON Lines. No video is captured.",
            AutoSize = true
        });
        layout.Controls.Add(new Label { Text = "Recording folder", AutoSize = true });
        var folderRow = new FlowLayoutPanel { AutoSize = true };
        folderRow.Controls.AddRange([recordingDirectory, browseRecordingDirectory]);
        layout.Controls.Add(folderRow);
        layout.Controls.Add(recordGame);
        layout.Controls.Add(new Label { Text = "Passive drift comparison (selection is recorded; no cursor control)", AutoSize = true });
        foreach (var (variant, label) in RecorderState.Variants)
            driftOptions.Controls.Add(new RadioButton { Text = label, Tag = variant, AutoSize = true, Checked = variant == DriftVariant.SteadyStart });
        layout.Controls.Add(driftOptions);
        var buttons = new FlowLayoutPanel { AutoSize = true };
        buttons.Controls.AddRange([startRecording, stopRecording]);
        layout.Controls.Add(buttons);
        layout.Controls.Add(recordingStatus);
        tab.Controls.Add(layout);
        browseRecordingDirectory.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog
            {
                SelectedPath = Directory.Exists(recordingDirectory.Text)
                    ? recordingDirectory.Text
                    : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
            };
            if (dialog.ShowDialog(this) == DialogResult.OK) recordingDirectory.Text = dialog.SelectedPath;
        };
        startRecording.Click += async (_, _) => await StartRecordingAsync();
        stopRecording.Click += async (_, _) => await StopRecordingAsync();
        recordingDirectory.TextChanged += (_, _) => recorderState.Directory = recordingDirectory.Text;
        recordGame.CheckedChanged += (_, _) => recorderState.IncludeGame = recordGame.Checked;
        foreach (RadioButton option in driftOptions.Controls.OfType<RadioButton>())
            option.CheckedChanged += (_, _) =>
            {
                if (option.Checked) recorderState.Variant = (DriftVariant)option.Tag!;
            };
        recorderState.Changed += (_, _) =>
        {
            SyncRecorderControls();
            RecorderChanged?.Invoke(this, EventArgs.Empty);
        };
        recordingController.Changed += (_, _) => UpdateRecorderStatus();
        SyncRecorderControls();
        UpdateRecorderStatus();
    }

    private void SyncRecorderControls()
    {
        if (recordingDirectory.Text != recorderState.Directory) recordingDirectory.Text = recorderState.Directory;
        if (recordGame.Checked != recorderState.IncludeGame) recordGame.Checked = recorderState.IncludeGame;
        foreach (RadioButton option in driftOptions.Controls.OfType<RadioButton>())
            if ((DriftVariant)option.Tag! == recorderState.Variant && !option.Checked) option.Checked = true;
        recordGame.Enabled = driftOptions.Enabled = recorderState.OptionsEnabled;
        startRecording.Enabled = recorderState.StartEnabled;
        stopRecording.Enabled = recorderState.StopEnabled;
        if (recordingStatus.Text != recorderState.Status) recordingStatus.Text = recorderState.Status;
    }

    private Task StartRecordingAsync()
    {
        if (tracking == null || recorder != null || startingRecording || stoppingRecording) return Task.CompletedTask;
        GameBridge? bridge = gameBridgeController.ActiveBridge;
        string? startError = RecordingStartGuard.Check(recorderState.IncludeGame, bridge != null, calibration != null,
            freshness.IsFresh(Environment.TickCount64, settings.TrackingTimeoutMs),
            bridge?.State.LastSnapshotTicks ?? 0, Stopwatch.GetTimestamp(), Stopwatch.Frequency);
        if (startError != null)
        {
            MessageBox.Show(RecorderDialogOwner ?? this, startError, "Gaze Recorder", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return Task.CompletedTask;
        }
        if (recorderState.IncludeGame)
        {
            Pause("Cursor control paused during passive recording.");
            if (!ReleaseClick())
            {
                MessageBox.Show(RecorderDialogOwner ?? this, "Windows could not release the simulated mouse button. Recording was not started.",
                    "Gaze Recorder", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return Task.CompletedTask;
            }
        }
        activeStartTask = StartRecordingCoreAsync(tracking);
        return activeStartTask;
    }

    private async Task StartRecordingCoreAsync(BeamTrackingClient source)
    {
        try
        {
            var metadata = new GazeRecordingMetadata(
                "session", 1, Guid.NewGuid().ToString("N"), DateTimeOffset.Now,
                Stopwatch.Frequency, Stopwatch.GetTimestamp(), source.ReceptionStatus.ToString(), trackingBounds,
                settings, CloneCalibration(calibration),
                recorderState.Variant);
            GameBridge? game = recorderState.IncludeGame ? gameBridgeController.ActiveBridge : null;
            await recordingController.StartAsync(metadata, source, game,
                () => ReferenceEquals(tracking, source));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
                                   InvalidOperationException or NotSupportedException or JsonException)
        {
            MessageBox.Show(RecorderDialogOwner ?? this, $"Could not start gaze recording: {ex.Message}", "Gaze Recorder",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            activeStartTask = null;
        }
    }

    private Task StopRecordingAsync()
    {
        if (stoppingRecording) return activeStopTask ?? Task.CompletedTask;
        if (recorder == null) return Task.CompletedTask;
        activeStopTask = StopRecordingCoreAsync(recordingController.StopAsync());
        return activeStopTask;
    }

    private async Task StopRecordingCoreAsync(Task stop)
    {
        try
        {
            await stop;
        }
        catch (Exception)
        {
            MessageBox.Show(RecorderDialogOwner ?? this, recorderState.Status, "Gaze Recorder", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            activeStopTask = null;
        }
    }

    private void UpdateRecorderStatus()
    {
        if (recorder is GazeRecorder active)
        {
            string error = active.Failure is Exception ex ? $"  |  ERROR: {ex.Message}" : "";
            string rate = active.AverageSampleRateHz is double hz ? $"{hz:F1} Hz" : "calculating rate";
            if (recordingGameBridge is GameBridge game)
            {
                GameBridgeState gameState = game.State;
                if (gameState.Error != null) error += $"  |  GAME BRIDGE ERROR: {gameState.Error}";
                if (gameState.LastSnapshotTicks == 0 ||
                    (Stopwatch.GetTimestamp() - gameState.LastSnapshotTicks) / (double)Stopwatch.Frequency > 2)
                    error += "  |  GAME SNAPSHOTS STALE";
            }
            recorderState.Status =
                $"Recording: {active.SamplesWritten:N0} samples written ({active.AcceptedSamples:N0} queued), " +
                $"{active.StatusChangesWritten:N0} status changes, {active.DroppedEntries:N0} dropped entries" +
                $", game snapshots: {active.GameSnapshotsWritten:N0}, game clicks: {active.GameClicksWritten:N0}" +
                $"{error}.\n{active.CurrentPath}";
        }
        recorderState.StartEnabled = tracking != null && !connectionDisplay.Faulted && recorder == null && !startingRecording && !stoppingRecording;
        recorderState.StopEnabled = recorder != null && !stoppingRecording;
        reconnect.Enabled = !connectionDisplay.Faulted && recorder == null && !startingRecording && !stoppingRecording;
    }

    private async void MainFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (closingAfterRecordingStop || (recorder == null && !startingRecording && !stoppingRecording)) return;
        e.Cancel = true;
        if (!Enabled) return;
        Enabled = false;
        if (startingRecording && activeStartTask != null) await activeStartTask;
        await StopRecordingAsync();
        closingAfterRecordingStop = true;
        Close();
    }

    private static CalibrationModel? CloneCalibration(CalibrationModel? source) =>
        source == null ? null : new CalibrationModel
        {
            Version = source.Version,
            ScreenDevice = source.ScreenDevice,
            ScreenBounds = source.ScreenBounds,
            VirtualScreenBounds = source.VirtualScreenBounds,
            OffsetX = (double[])source.OffsetX.Clone(),
            OffsetY = (double[])source.OffsetY.Clone(),
            RootMeanSquareError = source.RootMeanSquareError
        };
}
