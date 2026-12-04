using System.Text.Json;

namespace EyeTrackerMouse;

internal sealed class SettingsForm : Form
{
    private readonly ComboBox key = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
    private readonly CheckBox control = new() { Text = "Ctrl", AutoSize = true };
    private readonly CheckBox alt = new() { Text = "Alt", AutoSize = true };
    private readonly CheckBox shift = new() { Text = "Shift", AutoSize = true };
    private readonly ComboBox mode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly NumericUpDown smoothing = new() { Minimum = 0.01m, Maximum = 1m, DecimalPlaces = 2, Increment = 0.05m };
    private readonly TrackBar gazeOffsetStrengthX = new() { Minimum = 0, Maximum = 100, Value = 100, TickFrequency = 10, Width = 260 };
    private readonly TrackBar gazeOffsetStrengthY = new() { Minimum = 0, Maximum = 100, Value = 100, TickFrequency = 10, Width = 260 };
    private readonly Label gazeOffsetLabelX = new() { Text = "Gaze offset X strength: 100%", AutoSize = true };
    private readonly Label gazeOffsetLabelY = new() { Text = "Gaze offset Y strength: 100%", AutoSize = true };
    private readonly CheckBox useKalman = new() { Text = "Enable Kalman filter", AutoSize = true };
    private readonly CheckBox useAdaptive = new() { Text = "Adjust Kalman noise to tracking confidence", AutoSize = true };
    private readonly CheckBox useDeadZone = new() { Text = "Enable velocity dead-zone", AutoSize = true };
    private readonly NumericUpDown kalmanProcessNoise = NoiseControl();
    private readonly NumericUpDown kalmanMeasurementNoise = NoiseControl();
    private readonly NumericUpDown adaptiveProcessLow = NoiseControl();
    private readonly NumericUpDown adaptiveProcessMedium = NoiseControl();
    private readonly NumericUpDown adaptiveProcessHigh = NoiseControl();
    private readonly NumericUpDown adaptiveMeasurementLow = NoiseControl();
    private readonly NumericUpDown adaptiveMeasurementMedium = NoiseControl();
    private readonly NumericUpDown adaptiveMeasurementHigh = NoiseControl();
    private readonly NumericUpDown deadZoneThreshold = new() { Minimum = 0.01m, Maximum = 10m, DecimalPlaces = 2, Increment = 0.05m };
    private readonly NumericUpDown deadZoneFreeze = new() { Minimum = 0m, Maximum = 1m, DecimalPlaces = 2, Increment = 0.05m };
    private readonly NumericUpDown timeout = new() { Minimum = 100, Maximum = 5000, Increment = 100 };
    private readonly ComboBox theme = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
    private readonly CheckBox autoResume = new() { Text = "Resume after brief tracking loss", AutoSize = true };
    private readonly NumericUpDown resumeWindow = new() { Minimum = 1000, Maximum = 30000, Increment = 500 };
    private readonly CheckBox clickEnabled = new() { Text = "Enable keyboard left-click / drag", AutoSize = true };
    private readonly ComboBox clickKey = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
    private readonly Func<AppSettings, string?> apply;

    public SettingsForm(AppSettings settings, Func<AppSettings, string?> apply)
    {
        this.apply = apply;
        Text = "Configuration";
        ClientSize = new Size(500, 600);
        StartPosition = FormStartPosition.CenterParent;
        var layout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            Padding = new Padding(12), AutoScroll = true
        };
        var shortcuts = new FlowLayoutPanel { AutoSize = true };
        shortcuts.Controls.AddRange([key, control, alt, shift]);
        foreach (Keys item in Enum.GetValues<Keys>())
            if (AppSettings.IsAllowedKey(item)) { key.Items.Add(item); clickKey.Items.Add(item); }
        mode.Items.AddRange(["Continuous", "Hold F9"]);
        theme.Items.AddRange(["Dark", "Light"]);
        layout.Controls.Add(new Label { Text = "Pause/enable shortcut (F9 is reserved for movement)", AutoSize = true });
        layout.Controls.Add(shortcuts);
        layout.Controls.Add(new Label { Text = "Default movement mode", AutoSize = true });
        layout.Controls.Add(mode);
        layout.Controls.Add(gazeOffsetLabelX);
        layout.Controls.Add(gazeOffsetStrengthX);
        layout.Controls.Add(gazeOffsetLabelY);
        layout.Controls.Add(gazeOffsetStrengthY);
        layout.Controls.Add(new Label { Text = "Smoothing when Kalman is off (0.01 = smoother, 1.00 = none)", AutoSize = true });
        layout.Controls.Add(smoothing);
        layout.Controls.Add(useKalman);
        layout.Controls.Add(useAdaptive);
        AddParameter(layout, "Kalman process noise (adaptive off)", kalmanProcessNoise);
        AddParameter(layout, "Kalman measurement noise (adaptive off)", kalmanMeasurementNoise);
        AddParameter(layout, "Adaptive process noise: low confidence", adaptiveProcessLow);
        AddParameter(layout, "Adaptive process noise: medium confidence", adaptiveProcessMedium);
        AddParameter(layout, "Adaptive process noise: high confidence", adaptiveProcessHigh);
        AddParameter(layout, "Adaptive measurement noise: low confidence", adaptiveMeasurementLow);
        AddParameter(layout, "Adaptive measurement noise: medium confidence", adaptiveMeasurementMedium);
        AddParameter(layout, "Adaptive measurement noise: high confidence", adaptiveMeasurementHigh);
        layout.Controls.Add(useDeadZone);
        AddParameter(layout, "Dead-zone stationary threshold (pixels/ms)", deadZoneThreshold);
        AddParameter(layout, "Dead-zone freeze strength (0 = none, 1 = full)", deadZoneFreeze);
        layout.Controls.Add(new Label { Text = "Tracking timeout (milliseconds)", AutoSize = true });
        layout.Controls.Add(timeout);
        layout.Controls.Add(autoResume);
        layout.Controls.Add(new Label { Text = "Maximum tracking interruption (milliseconds)", AutoSize = true });
        layout.Controls.Add(resumeWindow);
        layout.Controls.Add(clickEnabled);
        layout.Controls.Add(new Label { Text = "Left-click key (hold to drag)", AutoSize = true });
        layout.Controls.Add(clickKey);
        layout.Controls.Add(new Label { Text = "Theme", AutoSize = true });
        layout.Controls.Add(theme);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(12, 3, 12, 8) };
        var load = new Button { Text = "Load...", AutoSize = true };
        var save = new Button { Text = "Save As...", AutoSize = true };
        var applyButton = new Button { Text = "Apply", AutoSize = true };
        var close = new Button { Text = "Close", AutoSize = true };
        buttons.Controls.AddRange([load, save, applyButton, close]);
        Controls.Add(layout);
        Controls.Add(buttons);
        useKalman.CheckedChanged += (_, _) => UpdateFilterControls();
        useAdaptive.CheckedChanged += (_, _) => UpdateFilterControls();
        useDeadZone.CheckedChanged += (_, _) => UpdateFilterControls();
        gazeOffsetStrengthX.ValueChanged += (_, _) => gazeOffsetLabelX.Text = $"Gaze offset X strength: {gazeOffsetStrengthX.Value}%";
        gazeOffsetStrengthY.ValueChanged += (_, _) => gazeOffsetLabelY.Text = $"Gaze offset Y strength: {gazeOffsetStrengthY.Value}%";
        SetValues(settings);
        ThemeManager.Apply(this, settings.Theme);
        load.Click += (_, _) => LoadProfile();
        save.Click += (_, _) => SaveProfile();
        applyButton.Click += (_, _) => ApplySettings();
        close.Click += (_, _) => Close();
    }

    private static NumericUpDown NoiseControl() =>
        new() { Minimum = 0.01m, Maximum = 100m, DecimalPlaces = 2, Increment = 0.05m };

    private static void AddParameter(FlowLayoutPanel layout, string text, NumericUpDown input)
    {
        layout.Controls.Add(new Label { Text = text, AutoSize = true });
        layout.Controls.Add(input);
    }

    private void UpdateFilterControls()
    {
        smoothing.Enabled = !useKalman.Checked;
        useAdaptive.Enabled = useKalman.Checked;
        kalmanProcessNoise.Enabled = kalmanMeasurementNoise.Enabled = useKalman.Checked && !useAdaptive.Checked;
        bool adaptiveEnabled = useKalman.Checked && useAdaptive.Checked;
        adaptiveProcessLow.Enabled = adaptiveProcessMedium.Enabled = adaptiveProcessHigh.Enabled = adaptiveEnabled;
        adaptiveMeasurementLow.Enabled = adaptiveMeasurementMedium.Enabled = adaptiveMeasurementHigh.Enabled = adaptiveEnabled;
        deadZoneThreshold.Enabled = deadZoneFreeze.Enabled = useDeadZone.Checked;
    }

    private void SetValues(AppSettings settings)
    {
        key.SelectedItem = settings.PauseKey;
        control.Checked = settings.Control;
        alt.Checked = settings.Alt;
        shift.Checked = settings.Shift;
        mode.SelectedIndex = settings.DefaultMode == MovementMode.Continuous ? 0 : 1;
        smoothing.Value = settings.Smoothing;
        gazeOffsetStrengthX.Value = settings.GazeOffsetStrengthX;
        gazeOffsetStrengthY.Value = settings.GazeOffsetStrengthY;
        useKalman.Checked = settings.UseKalman;
        useAdaptive.Checked = settings.UseAdaptiveSmoothing;
        useDeadZone.Checked = settings.UseVelocityDeadZone;
        kalmanProcessNoise.Value = settings.KalmanProcessNoise;
        kalmanMeasurementNoise.Value = settings.KalmanMeasurementNoise;
        adaptiveProcessLow.Value = settings.AdaptiveProcessNoiseLow;
        adaptiveProcessMedium.Value = settings.AdaptiveProcessNoiseMedium;
        adaptiveProcessHigh.Value = settings.AdaptiveProcessNoiseHigh;
        adaptiveMeasurementLow.Value = settings.AdaptiveMeasurementNoiseLow;
        adaptiveMeasurementMedium.Value = settings.AdaptiveMeasurementNoiseMedium;
        adaptiveMeasurementHigh.Value = settings.AdaptiveMeasurementNoiseHigh;
        deadZoneThreshold.Value = settings.DeadZoneThreshold;
        deadZoneFreeze.Value = settings.DeadZoneFreezeStrength;
        UpdateFilterControls();
        timeout.Value = settings.TrackingTimeoutMs;
        autoResume.Checked = settings.AutoResume;
        resumeWindow.Value = settings.ResumeWindowMs;
        clickEnabled.Checked = settings.KeyboardClickEnabled;
        clickKey.SelectedItem = settings.ClickKey;
        theme.SelectedIndex = settings.Theme == AppTheme.Dark ? 0 : 1;
    }

    private AppSettings GetValues()
    {
        if (key.SelectedItem is not Keys selectedKey || clickKey.SelectedItem is not Keys selectedClickKey ||
            mode.SelectedIndex < 0 || theme.SelectedIndex < 0)
            throw new InvalidDataException("Select the shortcut, click key, movement mode, and theme.");
        var result = new AppSettings
        {
            Version = 1, PauseKey = selectedKey, Control = control.Checked, Alt = alt.Checked,
            Shift = shift.Checked, DefaultMode = mode.SelectedIndex == 0 ? MovementMode.Continuous : MovementMode.HoldF9,
            Smoothing = smoothing.Value, TrackingTimeoutMs = (int)timeout.Value,
            Theme = theme.SelectedIndex == 0 ? AppTheme.Dark : AppTheme.Light,
            AutoResume = autoResume.Checked, ResumeWindowMs = (int)resumeWindow.Value,
            KeyboardClickEnabled = clickEnabled.Checked, ClickKey = selectedClickKey,
            UseKalman = useKalman.Checked, UseAdaptiveSmoothing = useAdaptive.Checked,
            UseVelocityDeadZone = useDeadZone.Checked,
            KalmanProcessNoise = kalmanProcessNoise.Value, KalmanMeasurementNoise = kalmanMeasurementNoise.Value,
            AdaptiveProcessNoiseLow = adaptiveProcessLow.Value, AdaptiveProcessNoiseMedium = adaptiveProcessMedium.Value,
            AdaptiveProcessNoiseHigh = adaptiveProcessHigh.Value, AdaptiveMeasurementNoiseLow = adaptiveMeasurementLow.Value,
            AdaptiveMeasurementNoiseMedium = adaptiveMeasurementMedium.Value, AdaptiveMeasurementNoiseHigh = adaptiveMeasurementHigh.Value,
            DeadZoneThreshold = deadZoneThreshold.Value, DeadZoneFreezeStrength = deadZoneFreeze.Value,
            GazeOffsetStrengthX = gazeOffsetStrengthX.Value, GazeOffsetStrengthY = gazeOffsetStrengthY.Value
        };
        result.Validate();
        return result;
    }

    private void LoadProfile()
    {
        using var dialog = new OpenFileDialog { Filter = "JSON configuration (*.json)|*.json", Title = "Load configuration" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try { SetValues(SettingsStore.Load(dialog.FileName)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            MessageBox.Show(this, $"Could not load configuration: {ex.Message}", "Configuration", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void SaveProfile()
    {
        using var dialog = new SaveFileDialog { Filter = "JSON configuration (*.json)|*.json", DefaultExt = "json", Title = "Save configuration" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            if (string.Equals(Path.GetFullPath(dialog.FileName), Path.GetFullPath(SettingsStore.StartupPath),
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Use Apply to save the startup configuration; choose another file for a profile.");
            SettingsStore.Save(dialog.FileName, GetValues());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            MessageBox.Show(this, $"Could not save configuration: {ex.Message}", "Configuration", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ApplySettings()
    {
        try
        {
            string? error = apply(GetValues());
            if (error != null) MessageBox.Show(this, error, "Configuration", MessageBoxButtons.OK, MessageBoxIcon.Error);
            else
            {
                ThemeManager.Apply(this, GetValues().Theme);
                MessageBox.Show(this, "Settings applied and saved for the next startup.", "Configuration");
            }
        }
        catch (InvalidDataException ex)
        {
            MessageBox.Show(this, ex.Message, "Configuration", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
