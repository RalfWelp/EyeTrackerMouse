using Eyeware.BeamEyeTracker;
using System.ComponentModel;
using System.Text.Json;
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
    private readonly Button settingsButton = new() { Text = "Configuration...", AutoSize = true };
    private readonly Button calibrationButton = new() { Text = "Calibrate gaze...", AutoSize = true };
    private readonly Button overlayButton = new() { Text = "Gaze calibration overlay test...", AutoSize = true };
    private readonly Button clearCalibrationButton = new() { Text = "Clear gaze calibration...", AutoSize = true };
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
        ClientSize = new Size(800, 500);
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(700, 400);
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
        layout.Controls.Add(settingsButton);
        layout.Controls.Add(calibrationButton);
        layout.Controls.Add(overlayButton);
        layout.Controls.Add(clearCalibrationButton);
        layout.Controls.Add(status);
        layout.Controls.Add(gazeStatus);
        Controls.Add(layout);

        toggle.Click += (_, _) => ToggleControl();
        reconnect.Click += (_, _) => Connect();
        settingsButton.Click += (_, _) => OpenSettings();
        calibrationButton.Click += (_, _) => OpenCalibration();
        overlayButton.Click += (_, _) => OpenCalibrationOverlay();
        clearCalibrationButton.Click += (_, _) => ClearCalibration();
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
        instructions.Text = $"{settings.Shortcut} enables or pauses control. Keep a normal mouse available.\n" +
            (settings.KeyboardClickEnabled && keyboardClick.IsInstalled
                ? $"{settings.ClickKey} performs a left click; hold it to drag."
                : "Keyboard clicking is disabled.");
        continuous.Checked = settings.DefaultMode == MovementMode.Continuous;
        hold.Checked = settings.DefaultMode == MovementMode.HoldF9;
        cursor.ApplySettings(settings);
        toggle.Text = $"Enable cursor control ({settings.Shortcut})";
    }

    private void OpenSettings()
    {
        Pause("Cursor control paused while configuring.");
        settingsOpen = true;
        try
        {
            using var dialog = new SettingsForm(settings, ApplySettings);
            dialog.ShowDialog(this);
        }
        finally { settingsOpen = false; }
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
                    Pause("Display layout changed. Gaze calibration is disabled; calibrate again.");
                    if (overlayForm != null)
                    {
                        timer.Stop();
                        overlayForm.Abort("The calibrated display changed. Calibrate again.");
                        timer.Start();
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
                gazeStatus.Text = $"Gaze: {point.X}, {point.Y}  |  Confidence: {state.UnifiedScreenGaze.Confidence}";
                PointF raw = new(point.X, point.Y);
                calibrationForm?.AddSample(lastNewSampleAt, raw);
                if (calibration != null)
                {
                    PointF corrected = calibration.Correct(raw, settings.GazeOffsetStrengthX, settings.GazeOffsetStrengthY);
                    overlayForm?.UpdateGaze(raw, corrected);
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

    private void ClearCalibration()
    {
        if (MessageBox.Show(this, "Remove the saved gaze calibration?", "Calibration",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        try
        {
            File.Delete(CalibrationStore.StartupPath);
            calibration = null;
            Pause("Gaze calibration cleared. Cursor control is paused.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            MessageBox.Show(this, $"Could not clear calibration: {ex.Message}\nThe current calibration has not been changed.",
                "Calibration", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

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
            cursor.Reset();
            status.Text = $"Calibration applied. Fit RMS: {calibration.RootMeanSquareError:F1} px. Cursor control remains paused.";
            if (MessageBox.Show(this,
                    $"Calibration saved and applied.\nFit RMS error: {calibration.RootMeanSquareError:F1} px (training points).\n\nOpen the gaze calibration overlay test?",
                    "Calibration", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                OpenCalibrationOverlay();
        }
        finally
        {
            calibrationForm = null;
            timer.Interval = 20;
            settingsOpen = false;
        }
    }

    private void OpenCalibrationOverlay()
    {
        if (calibration == null || !IsCalibrationDisplayAvailable(calibration))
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
        Screen? screen = Screen.AllScreens.FirstOrDefault(item =>
            calibration.MatchesScreen(item.DeviceName, item.Bounds, SystemInformation.VirtualScreen));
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
