using System.ComponentModel;
using System.Collections.ObjectModel;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Brushes = System.Windows.Media.Brushes;

namespace EyeTrackerMouse;

public partial class MainWindow : Window
{
    private readonly MainForm legacyForm;
    private bool legacyClosed;
    private bool backendReady;
    private bool updatingStatus;
    private bool updatingRecorder;
    private bool updatingCorrection;
    private bool updatingOverlayProfiles;
    private bool updatingNavigation;
    private bool visualSelected;
    private bool directSelected;
    private readonly ObservableCollection<DiagnosticRow> diagnosticRows = new();

    public MainWindow()
    {
        InitializeComponent();
        legacyForm = new MainForm
        {
            TopLevel = false,
            FormBorderStyle = System.Windows.Forms.FormBorderStyle.None,
            Dock = System.Windows.Forms.DockStyle.Fill
        };
        SettingsPage.Initialize(legacyForm);
        VisualPage.Initialize(legacyForm);
        GazeMap.SizeChanged += (_, _) => UpdateGazeMap();
        legacyForm.PageChanged += (_, _) => UpdateNavigation();
        legacyForm.StatusChanged += (_, _) => UpdateStatus();
        legacyForm.TrackingDisplay.Changed += (_, _) => UpdateStatus();
        legacyForm.RecorderChanged += (_, _) => UpdateRecorder();
        legacyForm.CorrectionChanged += (_, _) => UpdateCorrection();
        legacyForm.SettingsChanged += (_, _) => { RefreshOverlayProfiles(); UpdateBridge(); };
        legacyForm.BridgeRuntime.Updated += (_, _) => UpdateBridge();
        legacyForm.EnabledChanged += (_, _) => UpdateBridge();
        legacyForm.BridgeController.DiagnosticsChanged += (_, _) => UpdateDiagnostics();
        DiagnosticList.ItemsSource = diagnosticRows;
        DriftVariant.ItemsSource = legacyForm.RecorderVariants;
        ManualXPreviewHost.CurveChanged += (_, _) =>
            legacyForm.SetManualCurveFromUi(true, ManualXPreviewHost.LeftGainPercent, ManualXPreviewHost.RightGainPercent);
        ManualYPreviewHost.CurveChanged += (_, _) =>
            legacyForm.SetManualCurveFromUi(false, ManualYPreviewHost.LeftGainPercent, ManualYPreviewHost.RightGainPercent);
        legacyForm.Shown += (_, _) =>
        {
            backendReady = true;
            NavigationPanel.IsEnabled = true;
            UpdateStatus();
            UpdateRecorder();
            UpdateCorrection();
            SettingsPage.SetValues(legacyForm.CurrentSettings);
            VisualPage.RefreshProfiles();
            RefreshOverlayProfiles();
            UpdateBridge();
            UpdateNavigation();
        };
        legacyForm.FormClosed += (_, _) =>
        {
            legacyClosed = true;
            Dispatcher.BeginInvoke(new Action(Close));
        };
        LegacyHost.Child = legacyForm;
        UpdateNavigation();
        Loaded += (_, _) => legacyForm.Show();
        SourceInitialized += (_, _) =>
        {
            IntPtr handle = new WindowInteropHelper(this).Handle;
            ThemeManager.ApplyTitleBar(handle, true);
            legacyForm.RecorderDialogOwner = new WindowOwner(handle);
            legacyForm.CorrectionDialogOwner = new WindowOwner(handle);
            legacyForm.BridgeView.DialogOwner = new WindowOwner(handle);
        };
    }

    private void Navigate(object sender, RoutedEventArgs e)
    {
        if (updatingNavigation || sender is not System.Windows.Controls.RadioButton { Tag: string tag }) return;
        if (tag == "direct")
        {
            directSelected = true;
            visualSelected = false;
            if (legacyForm.SelectedPageIndex == 0) UpdateNavigation();
            else legacyForm.SelectPage(0);
            return;
        }
        directSelected = false;
        visualSelected = tag == "visual";
        if (visualSelected) tag = "4";
        if (!int.TryParse(tag, out int page)) return;
        if (legacyForm.SelectedPageIndex == page) UpdateNavigation();
        else legacyForm.SelectPage(page);
    }

    private void UpdateNavigation()
    {
        updatingNavigation = true;
        try
        {
            StatusNav.IsChecked = legacyForm.SelectedPageIndex == 0 && !directSelected;
            DirectCursorNav.IsChecked = legacyForm.SelectedPageIndex == 0 && directSelected;
            CorrectionNav.IsChecked = legacyForm.SelectedPageIndex == 1;
            RecorderNav.IsChecked = legacyForm.SelectedPageIndex == 2;
            GameNav.IsChecked = legacyForm.SelectedPageIndex == 3;
            SettingsNav.IsChecked = legacyForm.SelectedPageIndex == 4 && !visualSelected;
            VisualNav.IsChecked = legacyForm.SelectedPageIndex == 4 && visualSelected;
        }
        finally { updatingNavigation = false; }
        bool showStatus = backendReady && legacyForm.SelectedPageIndex == 0 && !directSelected;
        bool showDirect = backendReady && legacyForm.SelectedPageIndex == 0 && directSelected;
        bool showCorrection = backendReady && legacyForm.SelectedPageIndex == 1;
        bool showRecorder = backendReady && legacyForm.SelectedPageIndex == 2;
        bool showGame = backendReady && legacyForm.SelectedPageIndex == 3;
        bool showSettings = backendReady && legacyForm.SelectedPageIndex == 4 && !visualSelected;
        bool showVisual = backendReady && legacyForm.SelectedPageIndex == 4 && visualSelected;
        LegacyHost.Visibility = showStatus || showDirect || showCorrection || showRecorder || showGame || showSettings || showVisual ? Visibility.Hidden : Visibility.Visible;
        StatusPage.Visibility = showStatus ? Visibility.Visible : Visibility.Collapsed;
        DirectPage.Visibility = showDirect ? Visibility.Visible : Visibility.Collapsed;
        CorrectionPage.Visibility = showCorrection ? Visibility.Visible : Visibility.Collapsed;
        RecorderPage.Visibility = showRecorder ? Visibility.Visible : Visibility.Collapsed;
        GamePage.Visibility = showGame ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.Visibility = showSettings ? Visibility.Visible : Visibility.Collapsed;
        VisualPage.Visibility = showVisual ? Visibility.Visible : Visibility.Collapsed;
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
            StatusGazeSample? gaze = legacyForm.GazeDisplay.Current;
            AppSettings settings = legacyForm.CurrentSettings;
            SdkStateText.Text = legacyForm.ConnectionDisplay.Status switch
            {
                TrackingConnectionStatus.Faulted => "Error",
                TrackingConnectionStatus.Connected => "Connected",
                _ => "Disconnected"
            };
            SdkStateText.Foreground = legacyForm.ConnectionDisplay.Status switch
            {
                TrackingConnectionStatus.Faulted => Brushes.Salmon,
                TrackingConnectionStatus.Connected => Brushes.LightGreen,
                _ => Brushes.LightGray
            };
            GazeStateText.Text = gaze != null ? "Receiving" : "No fresh gaze";
            GazeStateText.Foreground = gaze != null ? Brushes.LightGreen : Brushes.LightGray;
            CursorStateText.Text = legacyForm.CursorEnabled ? "Enabled" :
                legacyForm.WaitingForResume ? "Waiting to resume" : "Paused";
            CursorStateText.Foreground = legacyForm.CursorEnabled ? Brushes.LightGreen :
                legacyForm.WaitingForResume ? Brushes.Khaki : Brushes.LightGray;
            TrackingText.Text = legacyForm.TrackingDisplay.TrackingStatus;
            GazeText.Text = gaze == null ? "No fresh gaze data." : legacyForm.TrackingDisplay.GazeStatus;
            RawGazeText.Text = gaze == null ? "—" : $"{gaze.Raw.X:F0}, {gaze.Raw.Y:F0} px";
            CorrectedGazeText.Text = gaze == null ? "—" : $"{gaze.Corrected.X:F0}, {gaze.Corrected.Y:F0} px";
            ConfidenceText.Text = gaze == null ? "SDK confidence: unavailable" : $"SDK confidence: {gaze.Confidence}";
            CorrectionStateText.Text = settings.CorrectionMode switch
            {
                GazeCorrectionMode.Off => "Off",
                GazeCorrectionMode.Manual => "Manual curves",
                _ => legacyForm.CalibrationAvailable ? "Calibrated" : "Calibration unavailable"
            };
            FilterStateText.Text = settings.UseKalman
                ? settings.UseAdaptiveSmoothing ? "Kalman · adaptive" : "Kalman · fixed noise"
                : $"Exponential · {settings.Smoothing}";
            DeadZoneStateText.Text = settings.UseVelocityDeadZone ? "On" : "Off";
            RecoveryStateText.Text = settings.AutoResume
                ? $"Auto resume on · timeout {settings.TrackingTimeoutMs} ms"
                : $"Auto resume off · timeout {settings.TrackingTimeoutMs} ms";
            InstructionsText.Text = legacyForm.StatusInstructions;
            DirectTrackingText.Text = legacyForm.TrackingDisplay.TrackingStatus;
            SettingsText.Text = legacyForm.ActiveSettings;
            ToggleButton.Content = legacyForm.TrackingDisplay.ToggleText;
            ToggleButton.IsEnabled = backendReady && legacyForm.ToggleAvailable;
            ReconnectButton.IsEnabled = backendReady && legacyForm.ReconnectAvailable;
            ContinuousMode.IsChecked = !legacyForm.HoldMode;
            HoldMode.IsChecked = legacyForm.HoldMode;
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
        StatusGazeSample? gaze = legacyForm.GazeDisplay.Current;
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
            legacyForm.SetHoldMode(ReferenceEquals(sender, HoldMode));
    }

    private void ToggleCursor(object sender, RoutedEventArgs e) => legacyForm.ToggleFromStatus();
    private void Reconnect(object sender, RoutedEventArgs e) => legacyForm.ReconnectFromStatus();

    private void UpdateCorrection()
    {
        updatingCorrection = true;
        try
        {
            GazeCorrectionMode mode = legacyForm.CorrectionMode;
            CalibratedCorrection.IsChecked = mode == GazeCorrectionMode.Calibrated;
            ManualCorrection.IsChecked = mode == GazeCorrectionMode.Manual;
            CorrectionOff.IsChecked = mode == GazeCorrectionMode.Off;
            CalibratedCorrectionCard.Visibility = mode == GazeCorrectionMode.Calibrated ? Visibility.Visible : Visibility.Collapsed;
            ManualCorrectionCard.Visibility = mode == GazeCorrectionMode.Manual ? Visibility.Visible : Visibility.Collapsed;
            StrengthXSlider.Value = legacyForm.CorrectionStrengthX;
            StrengthYSlider.Value = legacyForm.CorrectionStrengthY;
            ExpoXSlider.Value = legacyForm.CorrectionExpoX;
            ExpoYSlider.Value = legacyForm.CorrectionExpoY;
            StrengthXLabel.Text = legacyForm.CorrectionStrengthLabelX;
            StrengthYLabel.Text = legacyForm.CorrectionStrengthLabelY;
            ExpoXLabel.Text = legacyForm.CorrectionExpoLabelX;
            ExpoYLabel.Text = legacyForm.CorrectionExpoLabelY;
            AppSettings draft = legacyForm.CorrectionDraft;
            CalibratedPreviewHost.UpdateValues(draft, legacyForm.CorrectionCalibrationDraft);
            ManualXPreviewHost.UpdateValues(draft, null);
            ManualYPreviewHost.UpdateValues(draft, null);
        }
        finally { updatingCorrection = false; }
    }

    private void CorrectionModeChanged(object sender, RoutedEventArgs e)
    {
        if (backendReady && !updatingCorrection)
            legacyForm.CorrectionMode = ReferenceEquals(sender, ManualCorrection)
                ? GazeCorrectionMode.Manual
                : ReferenceEquals(sender, CorrectionOff) ? GazeCorrectionMode.Off : GazeCorrectionMode.Calibrated;
    }

    private void CorrectionValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!backendReady || updatingCorrection) return;
        int value = (int)Math.Round(e.NewValue);
        if (ReferenceEquals(sender, StrengthXSlider)) legacyForm.CorrectionStrengthX = value;
        else if (ReferenceEquals(sender, StrengthYSlider)) legacyForm.CorrectionStrengthY = value;
        else if (ReferenceEquals(sender, ExpoXSlider)) legacyForm.CorrectionExpoX = value;
        else if (ReferenceEquals(sender, ExpoYSlider)) legacyForm.CorrectionExpoY = value;
    }

    private void LoadCorrection(object sender, RoutedEventArgs e) => legacyForm.LoadCorrectionFromUi();
    private void SaveCorrection(object sender, RoutedEventArgs e) => legacyForm.SaveCorrectionFromUi();
    private void ClearCorrection(object sender, RoutedEventArgs e) => legacyForm.ClearCorrectionFromUi();
    private void ApplyCorrection(object sender, RoutedEventArgs e) => legacyForm.ApplyCorrectionFromUi();
    private void StartCalibration(object sender, RoutedEventArgs e) => legacyForm.StartCalibrationFromUi();
    private void TestCorrection(object sender, RoutedEventArgs e) => legacyForm.TestCorrectionFromUi();

    private void UpdateRecorder()
    {
        updatingRecorder = true;
        try
        {
            if (RecordingFolder.Text != legacyForm.RecordingDirectory)
                RecordingFolder.Text = legacyForm.RecordingDirectory;
            IncludeGame.IsChecked = legacyForm.IncludeGame;
            IncludeGame.IsEnabled = backendReady && legacyForm.IncludeGameAvailable;
            DriftVariant.SelectedValue = legacyForm.RecorderVariant;
            DriftVariant.IsEnabled = backendReady && legacyForm.DriftOptionsAvailable;
            StartRecordingButton.IsEnabled = backendReady && legacyForm.StartRecordingAvailable;
            StopRecordingButton.IsEnabled = backendReady && legacyForm.StopRecordingAvailable;
            RecordingText.Text = string.IsNullOrEmpty(legacyForm.RecorderStatus)
                ? "Not recording." : legacyForm.RecorderStatus;
        }
        finally
        {
            updatingRecorder = false;
        }
    }

    private void RecordingFolderChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (backendReady && !updatingRecorder)
            legacyForm.RecordingDirectory = RecordingFolder.Text;
    }

    private void IncludeGameChanged(object sender, RoutedEventArgs e)
    {
        if (backendReady && !updatingRecorder)
            legacyForm.IncludeGame = IncludeGame.IsChecked == true;
    }

    private void DriftVariantChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (backendReady && !updatingRecorder && DriftVariant.SelectedValue is Targeting.DriftVariant variant)
            legacyForm.RecorderVariant = variant;
    }

    private void BrowseRecordingFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            InitialDirectory = System.IO.Directory.Exists(legacyForm.RecordingDirectory)
                ? legacyForm.RecordingDirectory
                : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        if (dialog.ShowDialog(this) == true)
            legacyForm.RecordingDirectory = dialog.FolderName;
    }

    private async void StartRecording(object sender, RoutedEventArgs e) => await legacyForm.StartRecordingFromUiAsync();
    private async void StopRecording(object sender, RoutedEventArgs e) => await legacyForm.StopRecordingFromUiAsync();

    private void UpdateBridge()
    {
        GameBridgeDisplayState bridge = GameBridgeDisplayState.Create(
            legacyForm.BridgeController, legacyForm.BridgeRuntime, legacyForm.BridgeHotkeyWindow);
        BridgeListenerLabel.Text = bridge.ListenerText;
        BridgeOverlayLabel.Text = bridge.OverlayText;
        BridgeSelectionLabel.Text = bridge.SelectionText;
        BridgeClickLabel.Text = bridge.ClickText;
        BridgeConnection.Text = bridge.ConnectionStatus;
        BridgeSnapshot.Text = bridge.SnapshotStatus;
        BridgeClick.Text = bridge.ClickStatus;
        BridgeError.Text = bridge.ErrorStatus;
        BridgeSelection.Text = bridge.SelectionStatus;
        BridgeListenerButton.IsEnabled = backendReady && legacyForm.Enabled && bridge.ListenerAvailable;
        BridgeOverlayButton.IsEnabled = backendReady && legacyForm.Enabled && bridge.OverlayAvailable;
        BridgeSelectionButton.IsEnabled = backendReady && legacyForm.Enabled && bridge.SelectionAvailable;
        BridgeClickButton.IsEnabled = backendReady && legacyForm.Enabled && bridge.ClickAvailable;
    }

    private void UpdateDiagnostics()
    {
        GameBridgeController bridge = legacyForm.BridgeController;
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
        GameBridgeController bridge = legacyForm.BridgeController;
        if (!backendReady || bridge.Selection.Recording) return;
        if (bridge.ActiveBridge != null)
        {
            bridge.Stop();
            return;
        }
        try { bridge.Start(); }
        catch (SocketException ex) when (bridge.ActiveBridge == null)
        {
            new ErrorWindow(this, "Game bridge",
                $"Could not listen on localhost:{GameBridge.DefaultPort}: {ex.Message}").ShowDialog();
        }
    }

    private void ToggleBridgeOverlay(object sender, RoutedEventArgs e)
    {
        GameBridgeController bridge = legacyForm.BridgeController;
        if (backendReady && bridge.ActiveBridge != null) bridge.ToggleOverlay();
    }
    private void ToggleBridgeSelection(object sender, RoutedEventArgs e)
    {
        GameBridgeController bridge = legacyForm.BridgeController;
        if (backendReady && bridge.ActiveBridge != null) bridge.ToggleSelection();
    }

    private void ToggleBridgeClicks(object sender, RoutedEventArgs e)
    {
        GameBridgeController bridge = legacyForm.BridgeController;
        if (backendReady && bridge.ActiveBridge != null &&
            bridge.Selection.SelectionRequested && !bridge.Selection.Recording) bridge.ToggleClicks();
    }
    private void PreviewProfileAction(object sender, RoutedEventArgs e) =>
        GameProfileMessage.Text = ReferenceEquals(sender, AddGameProfileButton)
            ? "Adding game profiles is not implemented yet. The current profile remains unchanged."
            : "Deleting game profiles is not implemented yet. The current profile remains unchanged.";

    private void RefreshOverlayProfiles()
    {
        OverlayProfileSet profiles = legacyForm.CurrentSettings.GetOverlayProfiles();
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
        AppSettings current = legacyForm.CurrentSettings;
        OverlayProfileSet profiles = current.GetOverlayProfiles();
        if (profiles.ActiveName == name) return;
        OverlayProfile selected = profiles.Profiles.First(profile => profile.Name == name);
        AppSettings candidate = selected.ApplyTo(current with
        {
            OverlayProfiles = new OverlayProfileSet { ActiveName = name, Profiles = profiles.Profiles.ToArray() }
        });
        string? error;
        try { error = legacyForm.ApplySettingsFromUi(candidate); }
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
        legacyForm.BridgeController.SetDiagnosticsVisible(!legacyForm.BridgeController.DiagnosticsVisible);

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!legacyClosed)
        {
            e.Cancel = true;
            legacyForm.Close();
        }
        base.OnClosing(e);
    }

    private sealed class WindowOwner(IntPtr handle) : System.Windows.Forms.IWin32Window
    {
        public IntPtr Handle { get; } = handle;
    }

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
