using System.ComponentModel;
using Eyeware.BeamEyeTracker;
using BeamPoint = Eyeware.BeamEyeTracker.Point;

namespace EyeTrackerMouse;

/// <summary>
/// Test configuration and execution UI.
/// Allows users to run accuracy tests and compare different filter configurations.
/// </summary>
internal sealed class AccuracyTestForm : Form
{
    private readonly Label titleLabel = new() { Text = "Gaze Accuracy Test Suite", AutoSize = true, Font = new Font(SystemFonts.DefaultFont, FontStyle.Bold) };
    private readonly Label infoLabel = new() { AutoSize = true, MaximumSize = new Size(500, 100), Text = "Record gaze data with different filter configurations and measure accuracy improvements." };

    private readonly GroupBox featureBox = new() { Text = "Filter Features", AutoSize = true };
    private readonly CheckBox useKalman = new() { Text = "Use Kalman Filter", AutoSize = true, Checked = true };
    private readonly CheckBox useAdaptive = new() { Text = "Adaptive Smoothing by Confidence", AutoSize = true, Checked = true };
    private readonly CheckBox useVelocity = new() { Text = "Velocity-based Dead-Zone", AutoSize = true, Checked = true };
    private readonly CheckBox use3D = new() { Text = "3D Gaze Vector Projection", AutoSize = true };
    private readonly CheckBox useConfidence = new() { Text = "Confidence Filtering", AutoSize = true, Checked = true };

    private readonly GroupBox testBox = new() { Text = "Test Control", AutoSize = true };
    private readonly TextBox recordDurationMs = new() { Text = "10000", Width = 80 };
    private readonly Label durationLabel = new() { Text = "Duration (ms):", AutoSize = true };
    private readonly Button startRecordButton = new() { Text = "Start Recording", AutoSize = true };
    private readonly Button stopRecordButton = new() { Text = "Stop Recording", AutoSize = true, Enabled = false };
    private readonly Label statusLabel = new() { AutoSize = true, Text = "Ready." };

    private readonly GroupBox resultsBox = new() { Text = "Results", AutoSize = true };
    private readonly TextBox resultsDisplay = new() { ReadOnly = true, Multiline = true, Height = 150, Width = 500, ScrollBars = ScrollBars.Both };
    private readonly Button saveResultsButton = new() { Text = "Save Results to JSON", AutoSize = true };
    private readonly Button compareButton = new() { Text = "Compare Configurations", AutoSize = true };

    private readonly GazeAccuracyTester tester = new();
    private readonly List<GazeAccuracyTester.TestResults> testResults = new();
    private CursorController? controller;
    private long recordUntilMs;

    // Callback delegates - note: these are not serializable, so we suppress the WinForms warning
    [System.Diagnostics.CodeAnalysis.SuppressMessage("WinForms.Naming", "WFO1000:PropertySerializationNotConfigured")]
    public Action<string>? OnFeatureToggled { get; set; }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("WinForms.Naming", "WFO1000:PropertySerializationNotConfigured")]
    public Func<BeamPoint, BeamPoint, TrackingConfidence, bool>? OnRecordSample { get; set; }

    public AccuracyTestForm(CursorController cursorController)
    {
        controller = cursorController;
        Text = "Gaze Accuracy Test";
        ClientSize = new Size(550, 700);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;

        var mainPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(12),
            AutoScroll = true
        };

        // Title
        mainPanel.Controls.Add(titleLabel);
        mainPanel.Controls.Add(infoLabel);

        // Features
        var featurePanel = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, AutoSize = true };
        featurePanel.Controls.Add(useKalman);
        featurePanel.Controls.Add(useAdaptive);
        featurePanel.Controls.Add(useVelocity);
        featurePanel.Controls.Add(use3D);
        featurePanel.Controls.Add(useConfidence);
        featureBox.Controls.Add(featurePanel);
        mainPanel.Controls.Add(featureBox);

        // Test control
        var durationPanel = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        durationPanel.Controls.Add(durationLabel);
        durationPanel.Controls.Add(recordDurationMs);
        testBox.Controls.Add(durationPanel);
        testBox.Controls.Add(startRecordButton);
        testBox.Controls.Add(stopRecordButton);
        testBox.Controls.Add(statusLabel);
        mainPanel.Controls.Add(testBox);

        // Results
        resultsBox.Controls.Add(resultsDisplay);
        mainPanel.Controls.Add(resultsBox);

        var buttonPanel = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        buttonPanel.Controls.Add(saveResultsButton);
        buttonPanel.Controls.Add(compareButton);
        mainPanel.Controls.Add(buttonPanel);

        Controls.Add(mainPanel);

        // Event handlers
        startRecordButton.Click += StartRecording;
        stopRecordButton.Click += StopRecording;
        saveResultsButton.Click += SaveResults;
        compareButton.Click += CompareResults;

        useKalman.CheckedChanged += (_, _) => ApplyFeatureConfig();
        useAdaptive.CheckedChanged += (_, _) => ApplyFeatureConfig();
        useVelocity.CheckedChanged += (_, _) => ApplyFeatureConfig();
        use3D.CheckedChanged += (_, _) => ApplyFeatureConfig();
        useConfidence.CheckedChanged += (_, _) => ApplyFeatureConfig();
    }

    private void ApplyFeatureConfig()
    {
        if (controller == null) return;

        controller.UseKalman = useKalman.Checked;
        controller.UseAdaptiveSmoothing = useAdaptive.Checked;
        controller.UseVelocityDeadZone = useVelocity.Checked;
        controller.Use3DGazeVector = use3D.Checked;
        controller.UseConfidenceFiltering = useConfidence.Checked;

        statusLabel.Text = $"Pipeline: {controller.GetPipelineDescription()}";
    }

    private void StartRecording(object? sender, EventArgs e)
    {
        if (!int.TryParse(recordDurationMs.Text, out int duration) || duration < 1000 || duration > 120000)
        {
            MessageBox.Show(this, "Invalid duration. Use 1000-120000 ms.", "Input Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        ApplyFeatureConfig();
        tester.StartRecording();
        recordUntilMs = Environment.TickCount64 + duration;

        startRecordButton.Enabled = false;
        stopRecordButton.Enabled = true;
        useKalman.Enabled = false;
        useAdaptive.Enabled = false;
        useVelocity.Enabled = false;
        use3D.Enabled = false;
        useConfidence.Enabled = false;

        statusLabel.Text = $"Recording... ({duration}ms) - Move your gaze naturally";
    }

    private void StopRecording(object? sender, EventArgs e)
    {
        if (controller == null) return;

        var result = tester.StopRecording($"Config_{controller.GetPipelineDescription()}", controller);
        testResults.Add(result);

        startRecordButton.Enabled = true;
        stopRecordButton.Enabled = false;
        useKalman.Enabled = true;
        useAdaptive.Enabled = true;
        useVelocity.Enabled = true;
        use3D.Enabled = true;
        useConfidence.Enabled = true;

        DisplayResults(result);
    }

    public void RecordSample(BeamPoint rawPoint, BeamPoint filteredPoint, TrackingConfidence confidence)
    {
        if (!tester.IsRecording) return;

        double velocity = controller?.LastVelocity ?? 0;
        tester.RecordSample(rawPoint, filteredPoint, confidence, velocity);

        if (Environment.TickCount64 >= recordUntilMs && tester.IsRecording)
            StopRecording(null, EventArgs.Empty);
    }

    private void DisplayResults(GazeAccuracyTester.TestResults result)
    {
        var report = new System.Text.StringBuilder();
        report.AppendLine($"Test: {result.TestName}");
        report.AppendLine($"Duration: {result.DurationMs}ms | Samples: {result.SampleCount}");
        report.AppendLine();
        report.AppendLine($"Mean Error: {result.MeanError:F2}px");
        report.AppendLine($"Max Error: {result.MaxError:F2}px");
        report.AppendLine($"Std Dev: {result.StdDevError:F2}px");
        report.AppendLine($"Mean Velocity: {result.MeanVelocity:F2}px/ms");
        report.AppendLine($"Jitter Reduction: {result.JitterReductionPercent:F1}%");
        report.AppendLine();
        report.AppendLine("Features:");
        foreach (var (key, value) in result.FeatureConfig)
            report.AppendLine($"  {key}: {value}");

        resultsDisplay.Text = report.ToString();
    }

    private void SaveResults(object? sender, EventArgs e)
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "JSON files (*.json)|*.json",
            DefaultExt = "json",
            FileName = $"gaze_test_{DateTime.Now:yyyyMMdd_HHmmss}.json"
        };

        if (dialog.ShowDialog(this) == DialogResult.OK && testResults.Count > 0)
        {
            tester.SaveResults(dialog.FileName, testResults[testResults.Count - 1]);
            MessageBox.Show(this, $"Results saved to {dialog.FileName}", "Success", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    private void CompareResults(object? sender, EventArgs e)
    {
        if (testResults.Count < 2)
        {
            MessageBox.Show(this, "Run at least 2 tests to compare.", "Need More Data", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        string report = tester.GenerateReport(testResults);
        resultsDisplay.Text = report;
    }
}
