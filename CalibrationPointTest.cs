using System.ComponentModel;
using Eyeware.BeamEyeTracker;
using BeamPoint = Eyeware.BeamEyeTracker.Point;

namespace EyeTrackerMouse;

/// <summary>
/// 5-Point Calibration Test for measuring tracking accuracy.
/// User looks at 5 screen points (corners + center), 3 times each,
/// with different filter configurations tested in sequence.
/// </summary>
internal sealed class CalibrationPointTest : Form
{
    private readonly Label titleLabel = new() 
    { 
        Text = "5-Point Calibration Test (3 Repetitions)", 
        AutoSize = true, 
        Font = new Font(SystemFonts.DefaultFont.FontFamily, SystemFonts.DefaultFont.Size, FontStyle.Bold) 
    };
    
    private readonly Label instructionLabel = new() 
    { 
        AutoSize = true, 
        MaximumSize = new Size(900, 100),
        Text = "Look at each of the 5 points on screen for 2 seconds. Test repeats 3 times with same/different settings."
    };

    // Configuration selection
    private readonly GroupBox configBox = new() { Text = "Filter Configuration", AutoSize = true };
    private readonly CheckBox useKalman = new() { Text = "Kalman Filter", AutoSize = true, Checked = true };
    private readonly CheckBox useAdaptive = new() { Text = "Adaptive Smoothing", AutoSize = true, Checked = true };
    private readonly CheckBox useVelocity = new() { Text = "Velocity Dead-Zone", AutoSize = true, Checked = true };
    private readonly CheckBox use3D = new() { Text = "3D Gaze Vector", AutoSize = true };
    private readonly CheckBox useConfidence = new() { Text = "Confidence Filter", AutoSize = true, Checked = true };

    // Test control
    private readonly GroupBox testBox = new() { Text = "Test Control", AutoSize = true };
    private readonly Label statusLabel = new() { AutoSize = true, Text = "Ready to start" };
    private readonly Label currentPointLabel = new() { AutoSize = true, Text = "" };
    private readonly Label repetitionLabel = new() { AutoSize = true, Text = "" };
    private readonly ProgressBar progressBar = new() { Width = 300, Height = 20 };
    private readonly Button startButton = new() { Text = "Start Calibration Test", AutoSize = true };
    private readonly Button cancelButton = new() { Text = "Cancel", AutoSize = true, Enabled = false };

    // Results display
    private readonly GroupBox resultsBox = new() { Text = "Results Summary", AutoSize = true };
    private readonly TextBox resultsDisplay = new() 
    { 
        ReadOnly = true, 
        Multiline = true, 
        Height = 220, 
        Width = 900, 
        ScrollBars = ScrollBars.Both 
    };
    private readonly Button exportButton = new() { Text = "Export Results (JSON)", AutoSize = true };
    private readonly Button runMultipleButton = new() { Text = "Run Multiple Configurations", AutoSize = true };

    // Test data
    private List<PointTestResult> allResults = new();
    private CursorController? controller;
    private Func<BeamPoint, BeamPoint, TrackingConfidence, bool>? recordSampleCallback;

    // Test log directory
    private static readonly string TestLogDir = Path.Combine(
        AppContext.BaseDirectory, 
        "..", 
        "..", 
        "CalibrationTests"
    );
    private string currentTestLogFile = "";
    private bool testLogAutoSave = true;

    // 5 calibration points: TL, TR, BL, BR, Center
    private static readonly BeamPoint[] CalibrationPoints = new[]
    {
        new BeamPoint(50, 50),           // Top-Left
        new BeamPoint(1870, 50),         // Top-Right  
        new BeamPoint(50, 1030),         // Bottom-Left
        new BeamPoint(1870, 1030),       // Bottom-Right
        new BeamPoint(960, 540)          // Center
    };

    private static readonly string[] PointNames = new[] { "Top-Left", "Top-Right", "Bottom-Left", "Bottom-Right", "Center" };

    private PictureBox? testPanel;
    private System.Windows.Forms.Timer? testTimer;
    private int currentPointIndex;
    private int currentRepetition;
    private int samplesCollected;
    private bool isTestRunning;
    private List<GazePointSample>? currentPointSamples;
    private long pointStartTime;
    private string currentConfig = "";

    public CalibrationPointTest(CursorController cursorController, Func<BeamPoint, BeamPoint, TrackingConfidence, bool>? sampleCallback)
    {
        controller = cursorController;
        recordSampleCallback = sampleCallback;

        Text = "5-Point Calibration Test";
        ClientSize = new Size(1000, 900);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        MinimizeBox = true;
        BackColor = SystemColors.Control;
        MinimumSize = new Size(900, 800);

        // Create test panel (will display calibration points)
        testPanel = new PictureBox
        {
            Width = 900,
            Height = 500,
            BackColor = SystemColors.Window,
            BorderStyle = BorderStyle.FixedSingle
        };
        testPanel.Paint += DrawTestPoints;

        var mainPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(12),
            AutoScroll = true
        };

        // Title and instructions
        mainPanel.Controls.Add(titleLabel);
        mainPanel.Controls.Add(instructionLabel);

        // Test panel
        mainPanel.Controls.Add(new Label { Text = "Visual Test Area (Scaled Preview):", AutoSize = true });
        mainPanel.Controls.Add(testPanel);

        // Configuration
        var configPanel = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, AutoSize = true };
        configPanel.Controls.Add(useKalman);
        configPanel.Controls.Add(useAdaptive);
        configPanel.Controls.Add(useVelocity);
        configPanel.Controls.Add(use3D);
        configPanel.Controls.Add(useConfidence);
        configBox.Controls.Add(configPanel);
        mainPanel.Controls.Add(configBox);

        // Test control
        testBox.Controls.Add(statusLabel);
        testBox.Controls.Add(currentPointLabel);
        testBox.Controls.Add(repetitionLabel);
        testBox.Controls.Add(progressBar);
        testBox.Controls.Add(startButton);
        testBox.Controls.Add(cancelButton);
        mainPanel.Controls.Add(testBox);

        // Results
        resultsBox.Controls.Add(resultsDisplay);
        mainPanel.Controls.Add(resultsBox);

        var buttonPanel = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        buttonPanel.Controls.Add(exportButton);
        buttonPanel.Controls.Add(runMultipleButton);
        mainPanel.Controls.Add(buttonPanel);

        Controls.Add(mainPanel);

        // Event handlers
        startButton.Click += StartTest;
        cancelButton.Click += CancelTest;
        exportButton.Click += ExportResults;
        runMultipleButton.Click += RunMultipleConfigs;

        // Test timer (200ms polling for gaze samples)
        testTimer = new System.Windows.Forms.Timer { Interval = 200 };
        testTimer.Tick += TestTimerTick;

        RefreshPreview();
    }

    private void DrawTestPoints(object? sender, PaintEventArgs e)
    {
        if (testPanel == null) return;

        // Scale from 1920x1080 to test panel size
        float scaleX = testPanel.Width / 1920f;
        float scaleY = testPanel.Height / 1080f;

        // Draw points
        for (int i = 0; i < CalibrationPoints.Length; i++)
        {
            var point = CalibrationPoints[i];
            float x = point.X * scaleX;
            float y = point.Y * scaleY;

            // Draw circle for each point
            var color = i == currentPointIndex && isTestRunning ? Color.Red : Color.Blue;
            using (var brush = new SolidBrush(color))
            using (var pen = new Pen(color, 2))
            {
                e.Graphics.FillEllipse(brush, x - 10, y - 10, 20, 20);
                e.Graphics.DrawEllipse(pen, x - 10, y - 10, 20, 20);
            }

            // Draw label
            e.Graphics.DrawString(PointNames[i], SystemFonts.DefaultFont, Brushes.Black, x + 15, y + 15);
        }
    }

    private void RefreshPreview()
    {
        testPanel?.Invalidate();
    }

    private void StartTest(object? sender, EventArgs e)
    {
        if (controller == null) return;

        // Apply configuration
        controller.UseKalman = useKalman.Checked;
        controller.UseAdaptiveSmoothing = useAdaptive.Checked;
        controller.UseVelocityDeadZone = useVelocity.Checked;
        controller.Use3DGazeVector = use3D.Checked;
        controller.UseConfidenceFiltering = useConfidence.Checked;

        currentConfig = controller.GetPipelineDescription();

        // Reset test state
        currentPointIndex = 0;
        currentRepetition = 0;
        samplesCollected = 0;
        isTestRunning = true;
        allResults.Clear();

        // Disable configuration changes during test
        useKalman.Enabled = false;
        useAdaptive.Enabled = false;
        useVelocity.Enabled = false;
        use3D.Enabled = false;
        useConfidence.Enabled = false;
        startButton.Enabled = false;
        cancelButton.Enabled = true;

        statusLabel.Text = "Test running... Look at the red point.";
        currentPointSamples = new List<GazePointSample>();
        pointStartTime = Environment.TickCount64;

        testTimer?.Start();
        RefreshPreview();
        UpdateUI();
    }

    private void CancelTest(object? sender, EventArgs e)
    {
        isTestRunning = false;
        testTimer?.Stop();

        useKalman.Enabled = true;
        useAdaptive.Enabled = true;
        useVelocity.Enabled = true;
        use3D.Enabled = true;
        useConfidence.Enabled = true;
        startButton.Enabled = true;
        cancelButton.Enabled = false;

        statusLabel.Text = "Test cancelled.";
        currentPointLabel.Text = "";
        repetitionLabel.Text = "";
        progressBar.Value = 0;
        RefreshPreview();
    }

    private void TestTimerTick(object? sender, EventArgs e)
    {
        if (!isTestRunning || currentPointSamples == null) return;

        long elapsedMs = Environment.TickCount64 - pointStartTime;

        // 2 seconds per point (2000ms)
        if (elapsedMs >= 2000)
        {
            // Move to next point
            if (currentPointSamples.Count > 0)
            {
                allResults.Add(new PointTestResult
                {
                    PointName = PointNames[currentPointIndex],
                    PointIndex = currentPointIndex,
                    RepetitionNumber = currentRepetition + 1,
                    Configuration = currentConfig,
                    Samples = currentPointSamples.ToList(),
                    MeanError = CalculateMeanError(currentPointSamples),
                    StdDevError = CalculateStdDev(currentPointSamples),
                    SampleCount = currentPointSamples.Count
                });
            }

            currentPointIndex++;
            if (currentPointIndex >= CalibrationPoints.Length)
            {
                currentPointIndex = 0;
                currentRepetition++;

                if (currentRepetition >= 3)
                {
                    // Test complete
                    CompleteTest();
                    return;
                }
            }

            currentPointSamples = new List<GazePointSample>();
            pointStartTime = Environment.TickCount64;
        }

        UpdateUI();
    }

    public void RecordSample(BeamPoint rawPoint, BeamPoint filteredPoint, TrackingConfidence confidence)
    {
        if (!isTestRunning || currentPointSamples == null) return;

        // Only record if we're within the point collection window
        long elapsedMs = Environment.TickCount64 - pointStartTime;
        if (elapsedMs < 2000)
        {
            var targetPoint = CalibrationPoints[currentPointIndex];
            double distanceToTarget = Math.Sqrt(
                Math.Pow(filteredPoint.X - targetPoint.X, 2) +
                Math.Pow(filteredPoint.Y - targetPoint.Y, 2)
            );

            currentPointSamples.Add(new GazePointSample
            {
                RawPoint = rawPoint,
                FilteredPoint = filteredPoint,
                Confidence = confidence,
                ErrorDistance = distanceToTarget,
                Timestamp = Environment.TickCount64
            });

            samplesCollected++;
        }
    }

    private void UpdateUI()
    {
        if (!isTestRunning) return;

        currentPointLabel.Text = $"Current Point: {PointNames[currentPointIndex]}";
        repetitionLabel.Text = $"Repetition: {currentRepetition + 1}/3";
        progressBar.Maximum = 15; // 5 points × 3 repetitions
        progressBar.Value = (currentRepetition * 5) + currentPointIndex;

        RefreshPreview();
    }

    private void CompleteTest()
    {
        isTestRunning = false;
        testTimer?.Stop();

        useKalman.Enabled = true;
        useAdaptive.Enabled = true;
        useVelocity.Enabled = true;
        use3D.Enabled = true;
        useConfidence.Enabled = true;
        startButton.Enabled = true;
        cancelButton.Enabled = false;

        statusLabel.Text = "Test complete! Results below.";
        progressBar.Value = progressBar.Maximum;

        DisplayResults();
        
        // Auto-save to project directory
        if (testLogAutoSave)
        {
            AutoSaveResults();
        }
        
        RefreshPreview();
    }

    private void AutoSaveResults()
    {
        try
        {
            // Ensure test log directory exists
            Directory.CreateDirectory(TestLogDir);

            // Generate filename with timestamp and config
            string configName = currentConfig.Replace(" ", "_").Replace("+", "_");
            string filename = $"test_{DateTime.Now:yyyyMMdd_HHmmss}_{configName}.json";
            currentTestLogFile = Path.Combine(TestLogDir, filename);

            ExportToJson(currentTestLogFile, allResults);

            statusLabel.Text = $"Test complete! Results saved to: {filename}";
        }
        catch (Exception ex)
        {
            statusLabel.Text = $"Test complete, but couldn't auto-save: {ex.Message}";
        }
    }

    private void DisplayResults()
    {
        var report = new System.Text.StringBuilder();
        report.AppendLine("=== 5-POINT CALIBRATION TEST RESULTS ===\n");
        report.AppendLine($"Configuration: {currentConfig}");
        report.AppendLine($"Total Samples: {samplesCollected}");
        report.AppendLine($"Test Points: 5 × 3 Repetitions\n");

        // Summary per point
        report.AppendLine("ACCURACY BY POINT:");
        report.AppendLine("─────────────────────────────────────");

        var pointGroups = allResults.GroupBy(r => r.PointName);
        double totalMeanError = 0;
        int pointCount = 0;

        foreach (var group in pointGroups)
        {
            var results = group.ToList();
            double avgMeanError = results.Average(r => r.MeanError);
            double avgStdDev = results.Average(r => r.StdDevError);
            int totalSamples = results.Sum(r => r.SampleCount);

            report.AppendLine($"{group.Key}:");
            report.AppendLine($"  Mean Error: {avgMeanError:F2}px");
            report.AppendLine($"  Std Dev: {avgStdDev:F2}px");
            report.AppendLine($"  Samples: {totalSamples}");

            totalMeanError += avgMeanError;
            pointCount++;
        }

        double overallAccuracy = pointCount > 0 ? totalMeanError / pointCount : 0;
        
        report.AppendLine("\n=== OVERALL STATISTICS ===");
        report.AppendLine($"Overall Mean Error: {overallAccuracy:F2}px");
        report.AppendLine($"Total Samples Recorded: {samplesCollected}");
        report.AppendLine($"Points Tested Successfully: {allResults.Count}/15");

        resultsDisplay.Text = report.ToString();
    }

    private double CalculateMeanError(List<GazePointSample> samples)
    {
        return samples.Count > 0 ? samples.Average(s => s.ErrorDistance) : 0;
    }

    private double CalculateStdDev(List<GazePointSample> samples)
    {
        if (samples.Count < 2) return 0;
        double mean = samples.Average(s => s.ErrorDistance);
        double variance = samples.Average(s => Math.Pow(s.ErrorDistance - mean, 2));
        return Math.Sqrt(variance);
    }

    private void ExportResults(object? sender, EventArgs e)
    {
        if (allResults.Count == 0)
        {
            MessageBox.Show(this, "No test results to export. Run a test first.", "No Data", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var dialog = new SaveFileDialog
        {
            Filter = "JSON files (*.json)|*.json",
            DefaultExt = "json",
            FileName = $"5point_calibration_{DateTime.Now:yyyyMMdd_HHmmss}.json"
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            ExportToJson(dialog.FileName, allResults);
            MessageBox.Show(this, $"Results exported to:\n{dialog.FileName}", "Success", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    private void ExportToJson(string filename, List<PointTestResult> results)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(new
        {
            testType = "5-Point Calibration",
            timestamp = DateTime.Now,
            configuration = currentConfig,
            totalSamples = samplesCollected,
            results = results.Select(r => new
            {
                point = r.PointName,
                pointIndex = r.PointIndex,
                repetition = r.RepetitionNumber,
                meanError = r.MeanError,
                stdDevError = r.StdDevError,
                sampleCount = r.SampleCount
            })
        }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });

        File.WriteAllText(filename, json);
    }

    private void RunMultipleConfigs(object? sender, EventArgs e)
    {
        MessageBox.Show(this,
            "To test multiple configurations:\n\n" +
            "1. Select first configuration\n" +
            "2. Click 'Start Calibration Test'\n" +
            "3. When done, click 'Export Results'\n" +
            "4. Change configuration\n" +
            "5. Run test again\n\n" +
            "Export each result to compare configurations.",
            "Testing Multiple Configs", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private class GazePointSample
    {
        public BeamPoint RawPoint { get; set; }
        public BeamPoint FilteredPoint { get; set; }
        public TrackingConfidence Confidence { get; set; }
        public double ErrorDistance { get; set; }
        public long Timestamp { get; set; }
    }

    private class PointTestResult
    {
        public string PointName { get; set; } = "";
        public int PointIndex { get; set; }
        public int RepetitionNumber { get; set; }
        public string Configuration { get; set; } = "";
        public List<GazePointSample> Samples { get; set; } = new();
        public double MeanError { get; set; }
        public double StdDevError { get; set; }
        public int SampleCount { get; set; }
    }
}
