using Eyeware.BeamEyeTracker;
using System.ComponentModel;
using System.Text.Json;
using BeamPoint = Eyeware.BeamEyeTracker.Point;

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
    private readonly Button testButton = new() { Text = "Accuracy Test...", AutoSize = true };
    private readonly Button calibrationButton = new() { Text = "5-Point Calibration Test...", AutoSize = true };
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 20 };
    private readonly CursorController cursor = new();
    private readonly TrackingRecovery recovery = new();
    private readonly KeyboardClick keyboardClick;
    private AppSettings settings = AppSettings.CreateDefault();
    private BeamTrackingClient? tracking;
    private AccuracyTestForm? testForm;
    private CalibrationPointTest? calibrationTest;
    private bool enabled;
    private bool hotkeyRegistered;
    private bool settingsOpen;
    private bool trackingFaulted;
    private int hotkeyId = 1;
    private bool hadFreshSample;
    private double lastTimestamp = Constants.NullDataTimestamp;
    private long lastNewSampleAt;
    private BeamPoint lastRawPoint;
    private BeamPoint lastFilteredPoint;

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
        layout.Controls.Add(testButton);
        layout.Controls.Add(calibrationButton);
        layout.Controls.Add(status);
        layout.Controls.Add(gazeStatus);
        Controls.Add(layout);

        toggle.Click += (_, _) => ToggleControl();
        reconnect.Click += (_, _) => Connect();
        settingsButton.Click += (_, _) => OpenSettings();
        testButton.Click += (_, _) => OpenAccuracyTest();
        calibrationButton.Click += (_, _) => OpenCalibrationTest();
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
        cursor.Smoothing = (double)settings.Smoothing;
        cursor.Reset();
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
            tracking = new BeamTrackingClient(SystemInformation.VirtualScreen);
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
                lastRawPoint = point;
                gazeStatus.Text = $"Gaze: {point.X}, {point.Y}  |  Confidence: {state.UnifiedScreenGaze.Confidence}";
                if (enabled && (!hold.Checked || WindowsInput.IsMoveKeyDown()))
                {
                    if (!cursor.Move(point, state.UnifiedScreenGaze.Confidence, out int error))
                        Pause($"Windows could not move the cursor (error {error}).");
                }
                else
                {
                    cursor.Reset();
                }

                // Record for accuracy testing
                if (testForm != null)
                {
                    lastFilteredPoint = new BeamPoint(0, 0); // Would be set by cursor.Move ideally
                    testForm.RecordSample(lastRawPoint, lastFilteredPoint, state.UnifiedScreenGaze.Confidence);
                }
                if (calibrationTest != null)
                {
                    calibrationTest.RecordSample(lastRawPoint, lastFilteredPoint, state.UnifiedScreenGaze.Confidence);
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
            Pause($"Beam error: {ex.Message} Close and reopen the prototype to retry.");
            toggle.Enabled = false;
            reconnect.Enabled = false;
        }
    }

    private void LoseTracking(string message)
    {
        hadFreshSample = false;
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

    private void OpenAccuracyTest()
    {
        if (testForm != null && !testForm.IsDisposed)
        {
            testForm.Focus();
            return;
        }

        testForm = new AccuracyTestForm(cursor);
        testForm.FormClosed += (_, _) => testForm = null;
        testForm.Show(this);
    }

    private void OpenCalibrationTest()
    {
        if (calibrationTest != null && !calibrationTest.IsDisposed)
        {
            calibrationTest.Focus();
            return;
        }

        calibrationTest = new CalibrationPointTest(cursor, (raw, filtered, conf) => 
        {
            if (calibrationTest != null)
            {
                calibrationTest.RecordSample(raw, filtered, conf);
                return true;
            }
            return false;
        });
        calibrationTest.FormClosed += (_, _) => calibrationTest = null;
        calibrationTest.Show(this);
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
