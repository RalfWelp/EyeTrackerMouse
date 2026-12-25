using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using Wpf = System.Windows.Controls;

namespace EyeTrackerMouse;

public partial class SettingsPanel : System.Windows.Controls.UserControl
{
    private ApplicationServices? services;
    private bool updatingValues;
    private AppSettings? importedOverlay;
    private OverlayProfileSet? importedOverlayBaseline;

    public SettingsPanel() => InitializeComponent();

    internal void Initialize(ApplicationServices services)
    {
        this.services = services;
        var keys = Enum.GetValues<System.Windows.Forms.Keys>().Where(AppSettings.IsAllowedKey).ToArray();
        PauseKey.ItemsSource = keys;
        MoveKey.ItemsSource = keys;
        ClickKey.ItemsSource = keys;
        GameRotateLeftKey.ItemsSource = keys;
        GameRotateRightKey.ItemsSource = keys;
        GameLeftClickKey.ItemsSource = keys;
        GameRightClickKey.ItemsSource = keys;
        GameModeKey.ItemsSource = keys;
        GameLockKey.ItemsSource = keys;
        DefaultMode.ItemsSource = new[] { "Continuous", "Hold selected key" };
        Theme.ItemsSource = new[] { "Dark", "Light" };
        foreach (var input in new[] { TrackingTimeout, ResumeWindow, Smoothing, KalmanProcess, KalmanMeasurement,
                     ProcessLow, ProcessMedium, ProcessHigh, MeasurementLow, MeasurementMedium, MeasurementHigh,
                     DeadZoneThreshold, DeadZoneFreeze })
            input.TextChanged += (_, _) => MarkEdited();
        foreach (var input in new[] { ModifierControl, ModifierAlt, ModifierShift, KeyboardClick,
                     AutoResume, UseKalman, UseAdaptive, UseDeadZone })
        {
            input.Checked += (_, _) => MarkEdited();
            input.Unchecked += (_, _) => MarkEdited();
        }
        foreach (var input in new[] { PauseKey, MoveKey, ClickKey, GameRotateLeftKey, GameRotateRightKey,
                     GameLeftClickKey, GameRightClickKey, GameModeKey, GameLockKey, DefaultMode, Theme })
            input.SelectionChanged += (_, _) => MarkEdited();
        SetValues(services.Settings);
    }

    internal void SetValues(AppSettings values, bool imported = false)
    {
        updatingValues = true;
        try
        {
            PauseKey.SelectedItem = values.PauseKey;
            MoveKey.SelectedItem = values.MoveKey;
            ModifierControl.IsChecked = values.Control;
            ModifierAlt.IsChecked = values.Alt;
            ModifierShift.IsChecked = values.Shift;
            DefaultMode.SelectedIndex = values.DefaultMode == MovementMode.Continuous ? 0 : 1;
            KeyboardClick.IsChecked = values.KeyboardClickEnabled;
            ClickKey.SelectedItem = values.ClickKey;
            GameRotateLeftKey.SelectedItem = values.GameRotateLeftKey;
            GameRotateRightKey.SelectedItem = values.GameRotateRightKey;
            GameLeftClickKey.SelectedItem = values.GameLeftClickKey;
            GameRightClickKey.SelectedItem = values.GameRightClickKey;
            GameModeKey.SelectedItem = values.GameModeKey;
            GameLockKey.SelectedItem = values.GameLockKey;
            TrackingTimeout.Text = Format(values.TrackingTimeoutMs);
            AutoResume.IsChecked = values.AutoResume;
            ResumeWindow.Text = Format(values.ResumeWindowMs);
            Smoothing.Text = Format(values.Smoothing);
            UseKalman.IsChecked = values.UseKalman;
            UseAdaptive.IsChecked = values.UseAdaptiveSmoothing;
            KalmanProcess.Text = Format(values.KalmanProcessNoise);
            KalmanMeasurement.Text = Format(values.KalmanMeasurementNoise);
            ProcessLow.Text = Format(values.AdaptiveProcessNoiseLow);
            ProcessMedium.Text = Format(values.AdaptiveProcessNoiseMedium);
            ProcessHigh.Text = Format(values.AdaptiveProcessNoiseHigh);
            MeasurementLow.Text = Format(values.AdaptiveMeasurementNoiseLow);
            MeasurementMedium.Text = Format(values.AdaptiveMeasurementNoiseMedium);
            MeasurementHigh.Text = Format(values.AdaptiveMeasurementNoiseHigh);
            UseDeadZone.IsChecked = values.UseVelocityDeadZone;
            DeadZoneThreshold.Text = Format(values.DeadZoneThreshold);
            DeadZoneFreeze.Text = Format(values.DeadZoneFreezeStrength);
            importedOverlay = imported ? values : null;
            importedOverlayBaseline = imported ? services?.Settings.GetOverlayProfiles() : null;
            Theme.SelectedIndex = values.Theme == AppTheme.Dark ? 0 : 1;
            UpdateFilterControls();
        }
        finally { updatingValues = false; }
    }

    private static string Format(decimal value) => value.ToString(CultureInfo.CurrentCulture);

    internal AppSettings GetValues()
    {
        if (services == null) throw new InvalidOperationException("Settings are not initialized.");
        if (PauseKey.SelectedItem is not System.Windows.Forms.Keys pause ||
            MoveKey.SelectedItem is not System.Windows.Forms.Keys move ||
            ClickKey.SelectedItem is not System.Windows.Forms.Keys click ||
            GameRotateLeftKey.SelectedItem is not System.Windows.Forms.Keys rotateLeft ||
            GameRotateRightKey.SelectedItem is not System.Windows.Forms.Keys rotateRight ||
            GameLeftClickKey.SelectedItem is not System.Windows.Forms.Keys gameLeftClick ||
            GameRightClickKey.SelectedItem is not System.Windows.Forms.Keys gameRightClick ||
            GameModeKey.SelectedItem is not System.Windows.Forms.Keys gameMode ||
            GameLockKey.SelectedItem is not System.Windows.Forms.Keys gameLock ||
            DefaultMode.SelectedIndex < 0 || Theme.SelectedIndex < 0)
            throw new InvalidDataException("Select all Direct Cursor Control and Game Bridge keys, movement mode, and theme.");
        var result = services.Settings with
        {
            Version = 1, PauseKey = pause,
            MoveKey = move,
            Control = ModifierControl.IsChecked == true, Alt = ModifierAlt.IsChecked == true,
            Shift = ModifierShift.IsChecked == true,
            DefaultMode = DefaultMode.SelectedIndex == 0 ? MovementMode.Continuous : MovementMode.HoldF9,
            KeyboardClickEnabled = KeyboardClick.IsChecked == true, ClickKey = click,
            GameRotateLeftKey = rotateLeft, GameRotateRightKey = rotateRight,
            GameLeftClickKey = gameLeftClick, GameRightClickKey = gameRightClick, GameModeKey = gameMode, GameLockKey = gameLock,
            TrackingTimeoutMs = ReadInteger(TrackingTimeout, "Tracking timeout"),
            AutoResume = AutoResume.IsChecked == true,
            ResumeWindowMs = ReadInteger(ResumeWindow, "Resume window"),
            Smoothing = ReadDecimal(Smoothing, "Smoothing"),
            UseKalman = UseKalman.IsChecked == true, UseAdaptiveSmoothing = UseAdaptive.IsChecked == true,
            KalmanProcessNoise = ReadDecimal(KalmanProcess, "Kalman process noise"),
            KalmanMeasurementNoise = ReadDecimal(KalmanMeasurement, "Kalman measurement noise"),
            AdaptiveProcessNoiseLow = ReadDecimal(ProcessLow, "Adaptive process noise, low confidence"),
            AdaptiveProcessNoiseMedium = ReadDecimal(ProcessMedium, "Adaptive process noise, medium confidence"),
            AdaptiveProcessNoiseHigh = ReadDecimal(ProcessHigh, "Adaptive process noise, high confidence"),
            AdaptiveMeasurementNoiseLow = ReadDecimal(MeasurementLow, "Adaptive measurement noise, low confidence"),
            AdaptiveMeasurementNoiseMedium = ReadDecimal(MeasurementMedium, "Adaptive measurement noise, medium confidence"),
            AdaptiveMeasurementNoiseHigh = ReadDecimal(MeasurementHigh, "Adaptive measurement noise, high confidence"),
            UseVelocityDeadZone = UseDeadZone.IsChecked == true,
            DeadZoneThreshold = ReadDecimal(DeadZoneThreshold, "Dead-zone threshold"),
            DeadZoneFreezeStrength = ReadDecimal(DeadZoneFreeze, "Dead-zone freeze strength"),
            Theme = Theme.SelectedIndex == 0 ? AppTheme.Dark : AppTheme.Light
        };
        if (importedOverlay != null)
        {
            if (!Equals(importedOverlayBaseline, services.Settings.GetOverlayProfiles()))
                throw new InvalidDataException("Visual profiles changed since this configuration was loaded. Reload it before applying or exporting.");
            result = result with
            {
                SelectionGradientStartRgb = importedOverlay.SelectionGradientStartRgb,
                SelectionGradientEndRgb = importedOverlay.SelectionGradientEndRgb,
                SelectionOpacityPercent = importedOverlay.SelectionOpacityPercent,
                SelectionBorderWidth = importedOverlay.SelectionBorderWidth,
                SelectionCornerRadius = importedOverlay.SelectionCornerRadius,
                OverlayProfiles = importedOverlay.OverlayProfiles
            };
        }
        result.Validate();
        return result;
    }

    private static int ReadInteger(Wpf.TextBox input, string name)
    {
        if (!int.TryParse(input.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out int value))
            throw new InvalidDataException($"{name} must be a whole number.");
        return value;
    }

    private static decimal ReadDecimal(Wpf.TextBox input, string name)
    {
        const NumberStyles style = NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign |
                                   NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite;
        if (!decimal.TryParse(input.Text, style, CultureInfo.CurrentCulture, out decimal value) &&
            !decimal.TryParse(input.Text, style, CultureInfo.InvariantCulture, out value))
            throw new InvalidDataException($"{name} must be a number.");
        return value;
    }

    private void FilterChanged(object sender, RoutedEventArgs e)
    {
        if (IsInitialized) UpdateFilterControls();
    }

    private void UpdateFilterControls()
    {
        bool kalman = UseKalman.IsChecked == true;
        bool adaptive = UseAdaptive.IsChecked == true;
        Smoothing.IsEnabled = !kalman;
        UseAdaptive.IsEnabled = kalman;
        KalmanProcess.IsEnabled = KalmanMeasurement.IsEnabled = kalman && !adaptive;
        ProcessLow.IsEnabled = ProcessMedium.IsEnabled = ProcessHigh.IsEnabled =
            MeasurementLow.IsEnabled = MeasurementMedium.IsEnabled = MeasurementHigh.IsEnabled = kalman && adaptive;
        DeadZoneThreshold.IsEnabled = DeadZoneFreeze.IsEnabled = UseDeadZone.IsChecked == true;
    }

    private void LoadProfile(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "JSON configuration (*.json)|*.json", Title = "Load configuration" };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        try
        {
            SetValues(SettingsStore.Load(dialog.FileName), imported: true);
            ShowMessage("Profile loaded. Review the settings and select Apply.", false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            ShowError($"Could not load configuration: {ex.Message}");
        }
    }

    private void SaveProfile(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "JSON configuration (*.json)|*.json", DefaultExt = ".json",
            Title = "Save configuration", FileName = FilenameFormats.Timestamp(DateTime.Now) + ".json"
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        try
        {
            SettingsStore.SaveProfile(dialog.FileName, GetValues());
            ShowMessage("Profile saved. Current settings have not been changed.", false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            ShowError($"Could not save configuration: {ex.Message}");
        }
    }

    private void ApplySettings(object sender, RoutedEventArgs e)
    {
        if (services == null) throw new InvalidOperationException("Settings are not initialized.");
        try
        {
            string? error = services.ApplySettings(GetValues());
            if (error != null) ShowError(error);
            else
            {
                SetValues(services.Settings);
                ShowMessage("Settings applied. Cursor control remains paused.", false);
            }
        }
        catch (InvalidDataException ex)
        {
            ShowError(ex.Message);
        }
    }

    private void ShowMessage(string message, bool error)
    {
        SettingsMessage.Text = message;
        SettingsMessage.Foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(error ? "#FFB1A8" : "#AEB6C3"));
    }

    private void MarkEdited()
    {
        if (!updatingValues) ShowMessage("Changes have not been applied.", false);
    }

    private void ShowError(string message)
    {
        ShowMessage(message, true);
        var window = Window.GetWindow(this) ?? throw new InvalidOperationException("Settings window is unavailable.");
        new ErrorWindow(window, "Configuration", message).ShowDialog();
    }

}
