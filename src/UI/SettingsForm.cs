using System.Text.Json;

namespace EyeTrackerMouse;

internal sealed class SettingsForm : Form
{
    private readonly ComboBox key = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
    private readonly ComboBox moveKey = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
    private readonly CheckBox control = new() { Text = "Ctrl", AutoSize = true };
    private readonly CheckBox alt = new() { Text = "Alt", AutoSize = true };
    private readonly CheckBox shift = new() { Text = "Shift", AutoSize = true };
    private readonly ComboBox mode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly NumericUpDown smoothing = new() { Minimum = 0.01m, Maximum = 1m, DecimalPlaces = 2, Increment = 0.05m };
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
    private readonly ComboBox gameRotateLeftKey = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
    private readonly ComboBox gameRotateRightKey = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
    private readonly ComboBox gameLeftClickKey = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
    private readonly ComboBox gameRightClickKey = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
    private readonly Button gradientStart = new() { AutoSize = true };
    private readonly Button gradientEnd = new() { AutoSize = true };
    private readonly NumericUpDown overlayOpacity = new() { Minimum = 10, Maximum = 100, Increment = 5 };
    private readonly NumericUpDown overlayBorder = new() { Minimum = 1, Maximum = 12 };
    private readonly NumericUpDown overlayRadius = new() { Minimum = 0, Maximum = 40 };
    private int gradientStartRgb;
    private int gradientEndRgb;
    private readonly Func<AppSettings, string?> apply;
    private AppSettings baseSettings;
    private OverlayProfileSet? overlayProfileDraft;

    public SettingsForm(AppSettings settings, Func<AppSettings, string?> apply, bool embedded = false)
    {
        this.apply = apply;
        baseSettings = settings;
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
            if (AppSettings.IsAllowedKey(item))
                foreach (ComboBox input in new[] { key, moveKey, clickKey, gameRotateLeftKey, gameRotateRightKey,
                             gameLeftClickKey, gameRightClickKey }) input.Items.Add(item);
        mode.Items.AddRange(["Continuous", "Hold selected key"]);
        theme.Items.AddRange(["Dark", "Light"]);
        layout.Controls.Add(new Label { Text = "Direct Cursor Control keys (choose different keys)", AutoSize = true });
        layout.Controls.Add(shortcuts);
        layout.Controls.Add(new Label { Text = "Hold-to-move key", AutoSize = true });
        layout.Controls.Add(moveKey);
        layout.Controls.Add(new Label { Text = "Default movement mode", AutoSize = true });
        layout.Controls.Add(mode);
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
        layout.Controls.Add(new Label { Text = "Game Bridge keys (all four must be different)", AutoSize = true });
        AddKeyParameter(layout, "Rotate to previous candidate", gameRotateLeftKey);
        AddKeyParameter(layout, "Rotate to next candidate", gameRotateRightKey);
        AddKeyParameter(layout, "Left-click target", gameLeftClickKey);
        AddKeyParameter(layout, "Right-click target", gameRightClickKey);
        layout.Controls.Add(new Label { Text = "Theme", AutoSize = true });
        layout.Controls.Add(theme);
        layout.Controls.Add(new Label { Text = "Game selection overlay", AutoSize = true });
        layout.Controls.Add(gradientStart);
        layout.Controls.Add(gradientEnd);
        AddParameter(layout, "Overlay opacity (%)", overlayOpacity);
        AddParameter(layout, "Overlay border width (pixels)", overlayBorder);
        AddParameter(layout, "Overlay corner radius (pixels)", overlayRadius);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(12, 3, 12, 8) };
        var load = new Button { Text = "Load...", AutoSize = true };
        var save = new Button { Text = "Save As...", AutoSize = true };
        var applyButton = new Button { Text = "Apply", AutoSize = true };
        var close = new Button { Text = "Close", AutoSize = true };
        buttons.Controls.AddRange(embedded ? [load, save, applyButton] : [load, save, applyButton, close]);
        Controls.Add(layout);
        Controls.Add(buttons);
        useKalman.CheckedChanged += (_, _) => UpdateFilterControls();
        useAdaptive.CheckedChanged += (_, _) => UpdateFilterControls();
        useDeadZone.CheckedChanged += (_, _) => UpdateFilterControls();
        gradientStart.Click += (_, _) => ChooseGradientColour(true);
        gradientEnd.Click += (_, _) => ChooseGradientColour(false);
        SetValues(settings);
        ThemeManager.Apply(this, settings.Theme);
        load.Click += (_, _) => LoadProfile();
        save.Click += (_, _) => SaveProfile();
        applyButton.Click += (_, _) => ApplySettings();
        close.Click += (_, _) => Close();
    }

    private static NumericUpDown NoiseControl() =>
        new() { Minimum = 0.01m, Maximum = 100m, DecimalPlaces = 2, Increment = 0.05m };

    private void ChooseGradientColour(bool start)
    {
        int rgb = start ? gradientStartRgb : gradientEndRgb;
        using var dialog = new ColorDialog { Color = Color.FromArgb(255, Color.FromArgb(rgb)), FullOpen = true };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (start) gradientStartRgb = dialog.Color.ToArgb() & 0xFFFFFF;
        else gradientEndRgb = dialog.Color.ToArgb() & 0xFFFFFF;
        UpdateGradientButtons();
    }

    private void UpdateGradientButtons()
    {
        gradientStart.Text = $"Gradient start: #{gradientStartRgb:X6}...";
        gradientEnd.Text = $"Gradient end: #{gradientEndRgb:X6}...";
    }

    private static void AddParameter(FlowLayoutPanel layout, string text, NumericUpDown input)
    {
        layout.Controls.Add(new Label { Text = text, AutoSize = true });
        layout.Controls.Add(input);
    }

    private static void AddKeyParameter(FlowLayoutPanel layout, string text, ComboBox input)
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

    public void SetValues(AppSettings settings)
    {
        overlayProfileDraft = settings.OverlayProfiles;
        key.SelectedItem = settings.PauseKey;
        moveKey.SelectedItem = settings.MoveKey;
        control.Checked = settings.Control;
        alt.Checked = settings.Alt;
        shift.Checked = settings.Shift;
        mode.SelectedIndex = settings.DefaultMode == MovementMode.Continuous ? 0 : 1;
        smoothing.Value = settings.Smoothing;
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
        gameRotateLeftKey.SelectedItem = settings.GameRotateLeftKey;
        gameRotateRightKey.SelectedItem = settings.GameRotateRightKey;
        gameLeftClickKey.SelectedItem = settings.GameLeftClickKey;
        gameRightClickKey.SelectedItem = settings.GameRightClickKey;
        theme.SelectedIndex = settings.Theme == AppTheme.Dark ? 0 : 1;
        gradientStartRgb = settings.SelectionGradientStartRgb;
        gradientEndRgb = settings.SelectionGradientEndRgb;
        overlayOpacity.Value = settings.SelectionOpacityPercent;
        overlayBorder.Value = settings.SelectionBorderWidth;
        overlayRadius.Value = settings.SelectionCornerRadius;
        UpdateGradientButtons();
    }

    private AppSettings GetValues()
    {
        if (key.SelectedItem is not Keys selectedKey || moveKey.SelectedItem is not Keys selectedMoveKey ||
            clickKey.SelectedItem is not Keys selectedClickKey ||
            gameRotateLeftKey.SelectedItem is not Keys selectedRotateLeft ||
            gameRotateRightKey.SelectedItem is not Keys selectedRotateRight ||
            gameLeftClickKey.SelectedItem is not Keys selectedGameLeftClick ||
            gameRightClickKey.SelectedItem is not Keys selectedGameRightClick ||
            mode.SelectedIndex < 0 || theme.SelectedIndex < 0)
            throw new InvalidDataException("Select all Direct Cursor Control and Game Bridge keys, movement mode, and theme.");
        var result = baseSettings with
        {
            Version = 1, PauseKey = selectedKey, MoveKey = selectedMoveKey,
            GameRotateLeftKey = selectedRotateLeft, GameRotateRightKey = selectedRotateRight,
            GameLeftClickKey = selectedGameLeftClick, GameRightClickKey = selectedGameRightClick,
            Control = control.Checked, Alt = alt.Checked,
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
            SelectionGradientStartRgb = gradientStartRgb, SelectionGradientEndRgb = gradientEndRgb,
            SelectionOpacityPercent = (int)overlayOpacity.Value, SelectionBorderWidth = (int)overlayBorder.Value,
            SelectionCornerRadius = (int)overlayRadius.Value, OverlayProfiles = overlayProfileDraft
        };
        result = result.SynchronizeActiveOverlay();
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
        using var dialog = new SaveFileDialog
        {
            Filter = "JSON configuration (*.json)|*.json", DefaultExt = "json", Title = "Save configuration",
            FileName = FilenameFormats.Timestamp(DateTime.Now) + ".json"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            SaveProfile(dialog.FileName, GetValues());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            MessageBox.Show(this, $"Could not save configuration: {ex.Message}", "Configuration", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    internal static void SaveProfile(string fileName, AppSettings values)
    {
        string path = Path.GetFullPath(fileName);
        if (string.Equals(path, Path.GetFullPath(SettingsStore.StartupPath), StringComparison.OrdinalIgnoreCase) ||
            string.Equals(path, Path.GetFullPath(CalibrationStore.StartupPath), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Use Apply to save startup data; choose another file for a profile.");
        SettingsStore.Save(fileName, values);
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
            }
        }
        catch (InvalidDataException ex)
        {
            MessageBox.Show(this, ex.Message, "Configuration", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

    }

    public void UpdateBaseSettings(AppSettings settings) => baseSettings = settings;
}
