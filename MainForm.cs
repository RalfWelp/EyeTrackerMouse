using Eyeware.BeamEyeTracker;
using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using BeamPoint = Eyeware.BeamEyeTracker.Point;
using PointF = System.Drawing.PointF;

namespace EyeTrackerMouse;

internal sealed class MainForm : Form
{
    private readonly Label instructions = new() { AutoSize = true };
    private readonly Label status = new() { AutoSize = true, MaximumSize = new Size(750, 0) };
    private readonly Label gazeStatus = new() { AutoSize = true };
    private readonly RadioButton continuous = new() { Text = "Continuous movement", AutoSize = true, Checked = true };
    private readonly RadioButton hold = new() { Text = "Move only while F9 is held", AutoSize = true };
    private readonly Button toggle = new() { Text = "Enable cursor control (F8)", AutoSize = true };
    private readonly Button reconnect = new() { Text = "Connect to Beam", AutoSize = true };
    private readonly Button calibrationButton = new() { Text = "Calibrate gaze...", AutoSize = true };
    private readonly Button overlayButton = new() { Text = "Gaze calibration overlay test...", AutoSize = true };
    private readonly Label optionsStatus = new() { AutoSize = true, MaximumSize = new Size(1100, 0) };
    private readonly RadioButton calibratedMode = new() { Text = "Calibrate correction", AutoSize = true };
    private readonly RadioButton manualMode = new() { Text = "Manual curves", AutoSize = true };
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
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 20 };
    private readonly CursorController cursor = new();
    private readonly TrackingRecovery recovery = new();
    private readonly KeyboardClick keyboardClick;
    private AppSettings settings = AppSettings.CreateDefault();
    private BeamTrackingClient? tracking;
    private Rectangle trackingBounds;
    private CalibrationForm? calibrationForm;
    private GazeCalibrationOverlayForm? overlayForm;
    private CalibrationModel? calibration;
    private CalibrationModel? calibrationDraft;
    private bool calibrationDraftChanged;
    private long nextDisplayCheck;
    private bool enabled;
    private bool hotkeyRegistered;
    private bool settingsOpen;
    private bool trackingFaulted;
    private int hotkeyId = 1;
    private bool hadFreshSample;
    private double lastTimestamp = Constants.NullDataTimestamp;
    private long lastNewSampleAt;

    public MainForm()
    {
        keyboardClick = new KeyboardClick(CanClick, OnKeyboardClickError);
        Text = "Beam gaze mouse prototype";
        ClientSize = new Size(1600, 1000);
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(700, 400);
        var tabs = new TabControl { Dock = DockStyle.Fill };
        var statusTab = new TabPage("Status");
        var correctionTab = new TabPage("Gaze Correction");
        var generalTab = new TabPage("General Settings");
        tabs.TabPages.AddRange([statusTab, correctionTab, generalTab]);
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
        embeddedSettings = new SettingsForm(settings, ApplySettings, true) { TopLevel = false, FormBorderStyle = FormBorderStyle.None, Dock = DockStyle.Fill };
        generalTab.Controls.Add(embeddedSettings);
        embeddedSettings.Show();
        Controls.Add(tabs);
        tabs.SelectedIndexChanged += (_, _) =>
        {
            settingsOpen = tabs.SelectedTab != statusTab;
            if (settingsOpen) Pause("Cursor control paused while configuring.");
        };

        toggle.Click += (_, _) => ToggleControl();
        reconnect.Click += (_, _) => Connect();
        calibrationButton.Click += (_, _) => OpenCalibration();
        overlayButton.Click += (_, _) => OpenCalibrationOverlay();
        continuous.CheckedChanged += (_, _) => cursor.Reset();
        hold.CheckedChanged += (_, _) => cursor.Reset();
        timer.Tick += (_, _) => Poll();
        Shown += (_, _) =>
        {
            try
            {
                if (File.Exists(SettingsStore.StartupPath)) settings = SettingsStore.Load(SettingsStore.StartupPath);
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
                status.Text = $"Cannot register {settings.Shortcut}. Cursor control is disabled; choose another shortcut in Configuration.";
                toggle.Enabled = false;
            }
            else Connect();
            timer.Start();
        };
        UpdateSettingsUi();
    }

    private void UpdateSettingsUi()
    {
        ThemeManager.Apply(this, settings.Theme);
        embeddedSettings?.UpdateBaseSettings(settings);
        optionsStatus.Text = $"Correction: {settings.CorrectionMode}  |  Offset X/Y: {settings.GazeOffsetStrengthX}% / {settings.GazeOffsetStrengthY}%\n" +
            $"Manual X: {settings.ManualXStart}–{settings.ManualXEnd}%, expo {settings.ManualXExpo}  |  " +
            $"Y: {settings.ManualYStart}–{settings.ManualYEnd}%, expo {settings.ManualYExpo}\n" +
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
        hold.Checked = settings.DefaultMode == MovementMode.HoldF9;
        cursor.ApplySettings(settings);
        toggle.Text = $"Enable cursor control ({settings.Shortcut})";
    }

    private void CreateCorrectionUi(TabPage tab)
    {
        var layout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            Padding = new Padding(16), AutoScroll = true
        };
        var modePanel = new FlowLayoutPanel { AutoSize = true };
        modePanel.Controls.AddRange([calibratedMode, manualMode]);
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
            Text = "Blue: corrected position   |   Dashed: no correction   |   Red: drag output limits\n" +
                   "The centre stays at 50%. Expo moves gaze outward toward the chosen limits.",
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
        strengthX.ValueChanged += (_, _) => RefreshCorrectionPreview();
        strengthY.ValueChanged += (_, _) => RefreshCorrectionPreview();
        expoX.ValueChanged += (_, _) => RefreshCorrectionPreview();
        expoY.ValueChanged += (_, _) => RefreshCorrectionPreview();
        manualXPreview.CurveChanged += (_, _) => RefreshCorrectionPreview();
        manualYPreview.CurveChanged += (_, _) => RefreshCorrectionPreview();
        apply.Click += (_, _) => ApplyCorrection();
        load.Click += (_, _) => LoadCorrection();
        save.Click += (_, _) => SaveCorrection();
        clear.Click += (_, _) =>
        {
            if (calibratedMode.Checked)
            {
                calibrationDraft = null;
                calibrationDraftChanged = true;
                RefreshCorrectionPreview();
            }
            else
            {
                manualXPreview.SetCurve(0, 100, 0);
                manualYPreview.SetCurve(0, 100, 0);
                expoX.Value = expoY.Value = 0;
                RefreshCorrectionPreview();
            }
        };
        SyncCorrectionControls();
    }

    private AppSettings CorrectionValues() => settings with
    {
        CorrectionMode = manualMode.Checked ? GazeCorrectionMode.Manual : GazeCorrectionMode.Calibrated,
        GazeOffsetStrengthX = strengthX.Value, GazeOffsetStrengthY = strengthY.Value,
        ManualXStart = manualXPreview.Start, ManualXEnd = manualXPreview.End, ManualXExpo = expoX.Value,
        ManualYStart = manualYPreview.Start, ManualYEnd = manualYPreview.End, ManualYExpo = expoY.Value
    };

    private void SyncCorrectionControls()
    {
        manualXPreview.SetCurve(settings.ManualXStart, settings.ManualXEnd, settings.ManualXExpo);
        manualYPreview.SetCurve(settings.ManualYStart, settings.ManualYEnd, settings.ManualYExpo);
        strengthX.Value = settings.GazeOffsetStrengthX;
        strengthY.Value = settings.GazeOffsetStrengthY;
        expoX.Value = settings.ManualXExpo;
        expoY.Value = settings.ManualYExpo;
        calibratedMode.Checked = settings.CorrectionMode == GazeCorrectionMode.Calibrated;
        manualMode.Checked = settings.CorrectionMode == GazeCorrectionMode.Manual;
        RefreshCorrectionPreview();
    }

    private void RefreshCorrectionPreview()
    {
        calibratedControls.Visible = calibratedMode.Checked;
        manualControls.Visible = manualMode.Checked;
        strengthLabelX.Text = $"Gaze offset X strength: {strengthX.Value}%";
        strengthLabelY.Text = $"Gaze offset Y strength: {strengthY.Value}%";
        expoLabelX.Text = $"X outward expo: {expoX.Value}%";
        expoLabelY.Text = $"Y outward expo: {expoY.Value}%";
        manualXPreview.SetCurve(manualXPreview.Start, manualXPreview.End, expoX.Value);
        manualYPreview.SetCurve(manualYPreview.Start, manualYPreview.End, expoY.Value);
        correctionPreview.Calibration = calibrationDraft;
        correctionPreview.Settings = CorrectionValues();
        correctionPreview.Invalidate();
    }

    private sealed record ManualCurveProfile(
        [property: JsonRequired] int Version,
        [property: JsonRequired] int XStart,
        [property: JsonRequired] int XEnd,
        [property: JsonRequired] int XExpo,
        [property: JsonRequired] int YStart,
        [property: JsonRequired] int YEnd,
        [property: JsonRequired] int YExpo);

    private void LoadCorrection()
    {
        using var dialog = new OpenFileDialog { Filter = "JSON files (*.json)|*.json", Title = "Load gaze correction" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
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
                var profile = JsonSerializer.Deserialize<ManualCurveProfile>(File.ReadAllText(dialog.FileName))
                    ?? throw new InvalidDataException("Empty manual curve profile.");
                if (profile.Version != 1) throw new InvalidDataException("Unsupported manual curve profile version.");
                var candidate = settings with { CorrectionMode = GazeCorrectionMode.Manual,
                    ManualXStart = profile.XStart, ManualXEnd = profile.XEnd, ManualXExpo = profile.XExpo,
                    ManualYStart = profile.YStart, ManualYEnd = profile.YEnd, ManualYExpo = profile.YExpo };
                candidate.Validate();
                manualXPreview.SetCurve(profile.XStart, profile.XEnd, Math.Abs(profile.XExpo));
                manualYPreview.SetCurve(profile.YStart, profile.YEnd, Math.Abs(profile.YExpo));
                expoX.Value = Math.Abs(profile.XExpo);
                expoY.Value = Math.Abs(profile.YExpo);
            }
            RefreshCorrectionPreview();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            MessageBox.Show(this, $"Could not load gaze correction: {ex.Message}", "Gaze correction", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void SaveCorrection()
    {
        using var dialog = new SaveFileDialog { Filter = "JSON files (*.json)|*.json", DefaultExt = "json", Title = "Save gaze correction" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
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
                var profile = new ManualCurveProfile(1, manualXPreview.Start, manualXPreview.End, expoX.Value,
                    manualYPreview.Start, manualYPreview.End, expoY.Value);
                File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(profile, new JsonSerializerOptions { WriteIndented = true }));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            MessageBox.Show(this, $"Could not save gaze correction: {ex.Message}", "Gaze correction", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ApplyCorrection()
    {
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
            MessageBox.Show(this, message, "Gaze correction", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private string? ApplySettings(AppSettings candidate)
    {
        candidate.Validate();
        if (keyboardClick.KeyHeld) return "Release the click key before applying settings.";
        bool shortcutChanged = candidate.PauseKey != settings.PauseKey || candidate.Control != settings.Control ||
                               candidate.Alt != settings.Alt || candidate.Shift != settings.Shift;
        bool registerNew = shortcutChanged || !hotkeyRegistered;
        int newId = hotkeyId == 1 ? 2 : 1;
        if (registerNew && !WindowsInput.RegisterPauseHotkey(Handle, newId, candidate))
            return $"Cannot register {candidate.Shortcut}. Choose a different shortcut; the previous settings remain active.";
        bool clickChanged = candidate.KeyboardClickEnabled != settings.KeyboardClickEnabled ||
                            candidate.ClickKey != settings.ClickKey ||
                            candidate.KeyboardClickEnabled != keyboardClick.IsInstalled;
        if (clickChanged)
        {
            try { keyboardClick.Configure(candidate.KeyboardClickEnabled, candidate.ClickKey); }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
            {
                if (registerNew) WindowsInput.UnregisterPauseHotkey(Handle, newId);
                try { keyboardClick.Configure(settings.KeyboardClickEnabled, settings.ClickKey); }
                catch (Exception rollback) when (rollback is Win32Exception or InvalidOperationException)
                {
                    UpdateSettingsUi();
                    return $"Could not configure keyboard clicking: {ex.Message} Restoring it also failed: {rollback.Message}";
                }
                return $"Could not configure keyboard clicking: {ex.Message}";
            }
        }
        try
        {
            SettingsStore.Save(SettingsStore.StartupPath, candidate);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            if (clickChanged)
            {
                try { keyboardClick.Configure(settings.KeyboardClickEnabled, settings.ClickKey); }
                catch (Exception rollback) when (rollback is Win32Exception or InvalidOperationException)
                {
                    if (registerNew) WindowsInput.UnregisterPauseHotkey(Handle, newId);
                    UpdateSettingsUi();
                    return $"Could not save settings: {ex.Message} Restoring keyboard clicking also failed: {rollback.Message}";
                }
            }
            if (registerNew && !WindowsInput.UnregisterPauseHotkey(Handle, newId))
                return $"Could not save settings: {ex.Message} Also could not release the new shortcut; restart the application.";
            return $"Could not save settings: {ex.Message} The previous settings remain active.";
        }
        if (registerNew)
        {
            if (hotkeyRegistered && !WindowsInput.UnregisterPauseHotkey(Handle, hotkeyId))
            {
                WindowsInput.UnregisterPauseHotkey(Handle, newId);
                hotkeyRegistered = false;
                toggle.Enabled = false;
                return "Could not release the previous shortcut. Control is disabled; restart the application. The new settings were saved.";
            }
            hotkeyId = newId;
            hotkeyRegistered = true;
        }
        settings = candidate;
        UpdateSettingsUi();
        toggle.Enabled = !trackingFaulted;
        Pause("Settings applied. Cursor control is paused.");
        return null;
    }

    private void Connect()
    {
        Pause("Connecting to Beam...");
        tracking?.Dispose();
        tracking = null;
        lastTimestamp = Constants.NullDataTimestamp;
        hadFreshSample = false;
        try
        {
            trackingBounds = SystemInformation.VirtualScreen;
            tracking = new BeamTrackingClient(trackingBounds);
            status.Text = "Connected to the SDK. Start Beam and its tracking; cursor control is paused.";
        }
        catch (Exception ex) when (ex is InvalidOperationException or DllNotFoundException or
                                   BadImageFormatException or EntryPointNotFoundException)
        {
            status.Text = $"Cannot connect to Beam: {ex.Message}";
        }
    }

    private void ToggleControl()
    {
        if (enabled)
        {
            Pause("Cursor control paused.");
            return;
        }
        if (recovery.Waiting)
        {
            Pause("Automatic resume cancelled.");
            return;
        }
        if (!hotkeyRegistered || settingsOpen) return;
        if (tracking == null || !hadFreshSample || Environment.TickCount64 - lastNewSampleAt > settings.TrackingTimeoutMs)
        {
            status.Text = "Cannot enable: wait for fresh, valid Beam gaze data.";
            return;
        }
        enabled = true;
        cursor.Reset();
        toggle.Text = $"Pause cursor control ({settings.Shortcut})";
        status.Text = hold.Checked ? "Enabled. Hold F9 to move the cursor." : $"Enabled. Press {settings.Shortcut} to pause.";
    }

    private void Poll()
    {
        if (tracking == null) return;
        try
        {
            long now = Environment.TickCount64;
            if (now >= nextDisplayCheck)
            {
                nextDisplayCheck = now + 1000;
                if (trackingBounds != SystemInformation.VirtualScreen)
                {
                    calibration = null;
                    calibrationDraft = null;
                    calibrationDraftChanged = false;
                    RefreshCorrectionPreview();
                    hadFreshSample = false;
                    tracking.Dispose();
                    tracking = null;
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
            UserState state = tracking.GetLatestUserState();
            
            // Check if we have valid data first (before checking reception status)
            if (state.TimestampInSeconds == Constants.NullDataTimestamp ||
                state.UnifiedScreenGaze.Confidence == TrackingConfidence.LostTracking)
            {
                // If we have no data at all, check reception status
                if (tracking.ReceptionStatus != TrackingDataReceptionStatus.ReceivingTrackingData)
                {
                    LoseTracking("Not receiving tracking data. Start tracking in Beam.");
                    return;
                }
                LoseTracking("Gaze tracking lost.");
                return;
            }

            if (state.TimestampInSeconds != lastTimestamp)
            {
                lastTimestamp = state.TimestampInSeconds;
                lastNewSampleAt = Environment.TickCount64;
                hadFreshSample = true;
                if (recovery.Waiting)
                {
                    bool resume = recovery.CanResume(Environment.TickCount64, settings.ResumeWindowMs);
                    recovery.Cancel();
                    if (resume)
                    {
                        enabled = true;
                        cursor.Reset();
                        toggle.Text = $"Pause cursor control ({settings.Shortcut})";
                        status.Text = "Tracking restored; cursor control resumed.";
                    }
                    else Pause($"Tracking interruption was too long; press {settings.Shortcut} to resume.");
                }
                BeamPoint point = state.UnifiedScreenGaze.PointOfRegard;
                PointF raw = new(point.X, point.Y);
                calibrationForm?.AddSample(lastNewSampleAt, raw);
                PointF corrected = raw;
                if (settings.CorrectionMode == GazeCorrectionMode.Manual)
                    corrected = GazeCorrectionView.CorrectManual(raw, Screen.FromControl(this).Bounds, settings);
                else if (calibration != null)
                    corrected = calibration.Correct(raw, settings.GazeOffsetStrengthX, settings.GazeOffsetStrengthY);
                overlayForm?.UpdateGaze(raw, corrected);
                gazeStatus.Text = $"SDK gaze: {raw.X:F0}, {raw.Y:F0}  |  Corrected: {corrected.X:F0}, {corrected.Y:F0}  |  Confidence: {state.UnifiedScreenGaze.Confidence}";
                if (corrected != raw)
                {
                    point = new BeamPoint((int)Math.Round(corrected.X), (int)Math.Round(corrected.Y));
                }
                if (enabled && (!hold.Checked || WindowsInput.IsMoveKeyDown()))
                {
                    if (!cursor.Move(point, state.UnifiedScreenGaze.Confidence, out int error))
                        Pause($"Windows could not move the cursor (error {error}).");
                }
                else
                {
                    cursor.Reset();
                }
            }
            else if (!hadFreshSample || Environment.TickCount64 - lastNewSampleAt > settings.TrackingTimeoutMs)
            {
                LoseTracking("Gaze data is stale.");
            }
        }
        catch (Exception ex)
        {
            timer.Stop();
            trackingFaulted = true;
            hadFreshSample = false;
            calibrationForm?.Abort($"Could not receive gaze data: {ex.Message}");
            overlayForm?.Abort($"Could not receive gaze data: {ex.Message}");
            Pause($"Beam error: {ex.Message} Close and reopen the prototype to retry.");
            toggle.Enabled = false;
            reconnect.Enabled = false;
        }
    }

    private void LoseTracking(string message)
    {
        hadFreshSample = false;
        calibrationForm?.ClearSamples();
        overlayForm?.ClearGaze(message);
        gazeStatus.Text = "No valid gaze.";
        if (enabled && settings.AutoResume)
        {
            enabled = false;
            cursor.Reset();
            if (!ReleaseClick()) { Pause("Could not release the simulated mouse button."); return; }
            recovery.Start(Environment.TickCount64);
            toggle.Text = "Cancel automatic resume";
        }
        else if (enabled)
        {
            Pause($"{message} Cursor control paused; press {settings.Shortcut} after tracking returns.");
            return;
        }
        if (recovery.Waiting && recovery.Expired(Environment.TickCount64, settings.ResumeWindowMs))
            Pause($"Tracking interruption was too long; press {settings.Shortcut} to resume.");
        else if (recovery.Waiting)
            status.Text = $"{message} Waiting briefly for tracking; press {settings.Shortcut} to cancel.";
        else if (!enabled)
            status.Text = $"{message} Cursor control paused.";
    }

    private void Pause(string message)
    {
        enabled = false;
        recovery.Cancel();
        cursor.Reset();
        toggle.Text = $"Enable cursor control ({settings.Shortcut})";
        status.Text = ReleaseClick() ? message : "Windows could not release the simulated mouse button. Use a physical mouse to release it.";
    }

    private static bool IsCalibrationDisplayAvailable(CalibrationModel model) =>
        Screen.AllScreens.Any(screen => model.MatchesScreen(screen.DeviceName, screen.Bounds, SystemInformation.VirtualScreen));

    private void OpenCalibration()
    {
        if (tracking == null || !hadFreshSample || Environment.TickCount64 - lastNewSampleAt > settings.TrackingTimeoutMs)
        {
            MessageBox.Show(this, "Wait for fresh Beam gaze data before calibrating.", "Calibration",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Pause("Cursor control paused for calibration.");
        if (!ReleaseClick())
        {
            MessageBox.Show(this, "Could not release the simulated mouse button. Release it before calibrating.",
                "Calibration", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        bool wasSettingsOpen = settingsOpen;
        settingsOpen = true;
        timer.Interval = 5;
        try
        {
            using var dialog = new CalibrationForm(Screen.FromControl(this), SystemInformation.VirtualScreen);
            calibrationForm = dialog;
            DialogResult result = dialog.ShowDialog(this);
            calibrationForm = null;
            if (result != DialogResult.OK || dialog.Result == null) return;
            if (!dialog.MatchesDisplay())
            {
                MessageBox.Show(this, "The display layout changed. Calibration was not saved.",
                    "Calibration", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            try
            {
                CalibrationStore.Save(CalibrationStore.StartupPath, dialog.Result);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException)
            {
                MessageBox.Show(this, $"Could not save calibration: {ex.Message}\nThe previous calibration remains active.",
                    "Calibration", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            calibration = dialog.Result;
            calibrationDraft = calibration;
            calibrationDraftChanged = false;
            RefreshCorrectionPreview();
            cursor.Reset();
            status.Text = settings.CorrectionMode == GazeCorrectionMode.Calibrated
                ? $"Calibration applied. Fit RMS: {calibration.RootMeanSquareError:F1} px. Cursor control remains paused."
                : "Calibration saved. Select Calibrate correction and Apply to activate it.";
            if (MessageBox.Show(this,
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
            MessageBox.Show(this, "A valid calibration for the current display is required.", "Gaze calibration overlay test",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (tracking == null || trackingFaulted)
        {
            MessageBox.Show(this, "Connect to Beam before opening the overlay test.", "Gaze calibration overlay test",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Screen? screen = settings.CorrectionMode == GazeCorrectionMode.Manual
            ? Screen.FromControl(this)
            : Screen.AllScreens.FirstOrDefault(item =>
                calibration != null && calibration.MatchesScreen(item.DeviceName, item.Bounds, SystemInformation.VirtualScreen));
        if (screen == null)
        {
            MessageBox.Show(this, "The calibrated screen is no longer available.", "Gaze calibration overlay test",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Pause("Cursor control paused for the gaze calibration overlay test.");
        if (!ReleaseClick())
        {
            MessageBox.Show(this, "Could not release the simulated mouse button. Release it before opening the overlay test.",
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
            dialog.ShowDialog(this);
        }
        finally
        {
            overlayForm = null;
            timer.Interval = previousInterval;
            settingsOpen = wasSettingsOpen;
        }
    }

    private bool CanClick() => enabled && !settingsOpen && tracking != null && hadFreshSample &&
        Environment.TickCount64 - lastNewSampleAt <= settings.TrackingTimeoutMs;

    private bool ReleaseClick() => keyboardClick.Release();

    private void OnKeyboardClickError(string message)
    {
        Pause(message);
        if (ReleaseClick()) status.Text = message;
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
        tracking?.Dispose();
        base.OnFormClosed(e);
    }
}
