using System.Text.Json;
using System.Text.Json.Serialization;

namespace EyeTrackerMouse;

/// <summary>
/// Analyzes calibration test results from JSON log files.
/// Loads test results and provides comparison and statistical analysis.
/// </summary>
internal sealed class CalibrationTestAnalyzer
{
    private static readonly string TestLogDir = Path.Combine(
        AppContext.BaseDirectory,
        "..",
        "..",
        "CalibrationTests"
    );

    public class TestResultFile
    {
        [JsonPropertyName("testType")]
        public string TestType { get; set; } = "";

        [JsonPropertyName("timestamp")]
        public string Timestamp { get; set; } = "";

        [JsonPropertyName("configuration")]
        public string Configuration { get; set; } = "";

        [JsonPropertyName("totalSamples")]
        public int TotalSamples { get; set; }

        [JsonPropertyName("results")]
        public List<PointResult> Results { get; set; } = new();
    }

    public class PointResult
    {
        [JsonPropertyName("point")]
        public string Point { get; set; } = "";

        [JsonPropertyName("pointIndex")]
        public int PointIndex { get; set; }

        [JsonPropertyName("repetition")]
        public int Repetition { get; set; }

        [JsonPropertyName("meanError")]
        public double MeanError { get; set; }

        [JsonPropertyName("stdDevError")]
        public double StdDevError { get; set; }

        [JsonPropertyName("sampleCount")]
        public int SampleCount { get; set; }
    }

    /// <summary>
    /// Get all test log files in the CalibrationTests directory
    /// </summary>
    public static List<string> GetTestLogFiles()
    {
        try
        {
            if (!Directory.Exists(TestLogDir))
                return new List<string>();

            return Directory.GetFiles(TestLogDir, "test_*.json")
                .OrderByDescending(f => f)
                .ToList();
        }
        catch
        {
            return new List<string>();
        }
    }

    /// <summary>
    /// Load a test result file
    /// </summary>
    public static TestResultFile? LoadTestResult(string filePath)
    {
        try
        {
            var json = File.ReadAllText(filePath);
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            return JsonSerializer.Deserialize<TestResultFile>(json, options);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error loading test file {filePath}: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Generate a summary report comparing multiple test results
    /// </summary>
    public static string GenerateComparisonReport(List<TestResultFile> results)
    {
        var report = new System.Text.StringBuilder();

        report.AppendLine("╔═══════════════════════════════════════════════════════════════╗");
        report.AppendLine("║         CALIBRATION TEST COMPARISON REPORT                    ║");
        report.AppendLine("╚═══════════════════════════════════════════════════════════════╝\n");

        report.AppendLine($"Tests Analyzed: {results.Count}\n");

        // Overview table
        report.AppendLine("CONFIGURATION OVERVIEW");
        report.AppendLine("─────────────────────────────────────────────────────────────────");
        report.AppendLine("Config | Mean Error | Std Dev | Samples | Timestamp");
        report.AppendLine("─────────────────────────────────────────────────────────────────");

        double bestError = double.MaxValue;
        string bestConfig = "";

        foreach (var test in results.OrderByDescending(r => r.Timestamp))
        {
            var overallMeanError = test.Results.Average(r => r.MeanError);
            var overallStdDev = test.Results.Average(r => r.StdDevError);
            var totalSamples = test.TotalSamples;

            var configShort = test.Configuration.Length > 20
                ? test.Configuration.Substring(0, 17) + "..."
                : test.Configuration;

            report.AppendLine($"{configShort,-20} | {overallMeanError,10:F2} | {overallStdDev,7:F2} | {totalSamples,7} | {test.Timestamp}");

            if (overallMeanError < bestError)
            {
                bestError = overallMeanError;
                bestConfig = test.Configuration;
            }
        }

        report.AppendLine("─────────────────────────────────────────────────────────────────");
        report.AppendLine($"\n✓ BEST CONFIGURATION: {bestConfig}");
        report.AppendLine($"  Mean Error: {bestError:F2}px\n");

        // Per-point analysis
        report.AppendLine("ACCURACY BY POINT");
        report.AppendLine("─────────────────────────────────────────────────────────────────");

        var pointNames = new[] { "Top-Left", "Top-Right", "Bottom-Left", "Bottom-Right", "Center" };

        foreach (var pointName in pointNames)
        {
            report.AppendLine($"\n{pointName}:");
            report.AppendLine("  Config | Mean Error | Std Dev");
            report.AppendLine("  ──────────────────────────────");

            foreach (var test in results)
            {
                var pointResults = test.Results.Where(r => r.Point == pointName).ToList();
                if (pointResults.Count > 0)
                {
                    var meanError = pointResults.Average(r => r.MeanError);
                    var stdDev = pointResults.Average(r => r.StdDevError);
                    var configShort = test.Configuration.Length > 15
                        ? test.Configuration.Substring(0, 12) + "..."
                        : test.Configuration;

                    report.AppendLine($"  {configShort,-15} | {meanError,10:F2} | {stdDev,7:F2}");
                }
            }
        }

        // Recommendations
        report.AppendLine("\n\nRECOMMENDATIONS");
        report.AppendLine("─────────────────────────────────────────────────────────────────");

        if (bestError < 25)
            report.AppendLine("✓ Accuracy is EXCELLENT (< 25px mean error)");
        else if (bestError < 50)
            report.AppendLine("⚠ Accuracy is GOOD (25-50px mean error)");
        else
            report.AppendLine("✗ Accuracy needs improvement (> 50px mean error)");

        report.AppendLine("\nSuggested next steps:");
        report.AppendLine("1. If accuracy is poor: Recalibrate Beam tracker");
        report.AppendLine("2. Enable 3D Gaze Vector if not already testing");
        report.AppendLine("3. Test with better lighting conditions");
        report.AppendLine("4. Run each configuration multiple times for consistency\n");

        return report.ToString();
    }

    /// <summary>
    /// Generate a detailed report for a single test
    /// </summary>
    public static string GenerateDetailedReport(TestResultFile test)
    {
        var report = new System.Text.StringBuilder();

        report.AppendLine("╔═══════════════════════════════════════════════════════════════╗");
        report.AppendLine("║            CALIBRATION TEST DETAILED REPORT                   ║");
        report.AppendLine("╚═══════════════════════════════════════════════════════════════╝\n");

        report.AppendLine($"Configuration: {test.Configuration}");
        report.AppendLine($"Timestamp: {test.Timestamp}");
        report.AppendLine($"Total Samples: {test.TotalSamples}\n");

        report.AppendLine("RESULTS BY POINT");
        report.AppendLine("─────────────────────────────────────────────────────────────────");

        var groupedByPoint = test.Results.GroupBy(r => r.Point);
        double totalMeanError = 0;
        int pointCount = 0;

        foreach (var pointGroup in groupedByPoint)
        {
            var results = pointGroup.ToList();
            var meanError = results.Average(r => r.MeanError);
            var stdDev = results.Average(r => r.StdDevError);
            var totalSamples = results.Sum(r => r.SampleCount);

            report.AppendLine($"\n{pointGroup.Key}:");
            report.AppendLine($"  Mean Error: {meanError:F2}px");
            report.AppendLine($"  Std Dev: {stdDev:F2}px");
            report.AppendLine($"  Samples: {totalSamples}");
            report.AppendLine($"  Repetitions: {results.Count}");

            // Show per-repetition breakdown
            report.AppendLine("  ─────────────────────────");
            foreach (var result in results.OrderBy(r => r.Repetition))
            {
                report.AppendLine($"    Rep {result.Repetition}: Error {result.MeanError:F2}px ± {result.StdDevError:F2}px ({result.SampleCount} samples)");
            }

            totalMeanError += meanError;
            pointCount++;
        }

        var overallAccuracy = pointCount > 0 ? totalMeanError / pointCount : 0;

        report.AppendLine("\n" + new string('═', 65));
        report.AppendLine($"OVERALL ACCURACY: {overallAccuracy:F2}px");
        report.AppendLine(new string('═', 65) + "\n");

        return report.ToString();
    }

    /// <summary>
    /// Export comparison data as CSV for spreadsheet analysis
    /// </summary>
    public static string ExportAsCSV(List<TestResultFile> results)
    {
        var csv = new System.Text.StringBuilder();

        // Header
        csv.AppendLine("Timestamp,Configuration,Point,Repetition,MeanError,StdDev,Samples");

        // Data rows
        foreach (var test in results)
        {
            foreach (var result in test.Results)
            {
                csv.AppendLine($"{test.Timestamp},{test.Configuration},{result.Point},{result.Repetition}," +
                    $"{result.MeanError:F4},{result.StdDevError:F4},{result.SampleCount}");
            }
        }

        return csv.ToString();
    }

    /// <summary>
    /// Create an analysis summary showing improvement between configs
    /// </summary>
    public static string AnalyzeImprovement(TestResultFile baseline, TestResultFile improved)
    {
        var report = new System.Text.StringBuilder();

        var baselineError = baseline.Results.Average(r => r.MeanError);
        var improvedError = improved.Results.Average(r => r.MeanError);
        var improvement = ((baselineError - improvedError) / baselineError) * 100;

        report.AppendLine("╔═══════════════════════════════════════════════════════════════╗");
        report.AppendLine("║               CONFIGURATION IMPROVEMENT ANALYSIS              ║");
        report.AppendLine("╚═══════════════════════════════════════════════════════════════╝\n");

        report.AppendLine($"Baseline Config: {baseline.Configuration}");
        report.AppendLine($"  Mean Error: {baselineError:F2}px\n");

        report.AppendLine($"Improved Config: {improved.Configuration}");
        report.AppendLine($"  Mean Error: {improvedError:F2}px\n");

        if (improvement > 0)
        {
            report.AppendLine($"✓ IMPROVEMENT: {improvement:F1}% better");
            report.AppendLine($"  Error reduction: {baselineError - improvedError:F2}px");
        }
        else
        {
            report.AppendLine($"✗ REGRESSION: {Math.Abs(improvement):F1}% worse");
            report.AppendLine($"  Error increase: {improvedError - baselineError:F2}px");
        }

        report.AppendLine("\nPER-POINT COMPARISON:");
        report.AppendLine("─────────────────────────────────────────────────────────────────");
        report.AppendLine("Point | Baseline | Improved | Change");
        report.AppendLine("─────────────────────────────────────────────────────────────────");

        var baselineByPoint = baseline.Results.GroupBy(r => r.Point).ToDictionary(g => g.Key);
        var improvedByPoint = improved.Results.GroupBy(r => r.Point).ToDictionary(g => g.Key);

        foreach (var point in baselineByPoint.Keys)
        {
            if (improvedByPoint.TryGetValue(point, out var improvedResults))
            {
                var baseError = baselineByPoint[point].Average(r => r.MeanError);
                var impError = improvedResults.Average(r => r.MeanError);
                var change = ((baseError - impError) / baseError) * 100;

                var symbol = change > 0 ? "✓" : "✗";
                report.AppendLine($"{point,-20} | {baseError,8:F2}px | {impError,8:F2}px | {symbol} {Math.Abs(change):F1}%");
            }
        }

        report.AppendLine("─────────────────────────────────────────────────────────────────\n");

        return report.ToString();
    }
}
