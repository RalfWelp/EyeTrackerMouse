using Eyeware.BeamEyeTracker;
using System.Text.Json;
using System.Text.Json.Serialization;
using BeamPoint = Eyeware.BeamEyeTracker.Point;

namespace EyeTrackerMouse;

/// <summary>
/// Records and analyzes gaze tracking data to measure filter accuracy impact.
/// Compares different filter configurations against baseline.
/// </summary>
internal sealed class GazeAccuracyTester
{
    [Serializable]
    public class GazeSample
    {
        [JsonPropertyName("timestamp_ms")]
        public long TimestampMs { get; set; }

        [JsonPropertyName("raw_x")]
        public float RawX { get; set; }

        [JsonPropertyName("raw_y")]
        public float RawY { get; set; }

        [JsonPropertyName("filtered_x")]
        public float FilteredX { get; set; }

        [JsonPropertyName("filtered_y")]
        public float FilteredY { get; set; }

        [JsonPropertyName("confidence")]
        public string Confidence { get; set; } = string.Empty;

        [JsonPropertyName("velocity")]
        public double Velocity { get; set; }
    }

    [Serializable]
    public class TestResults
    {
        [JsonPropertyName("test_name")]
        public required string TestName { get; set; }

        [JsonPropertyName("duration_ms")]
        public long DurationMs { get; set; }

        [JsonPropertyName("sample_count")]
        public int SampleCount { get; set; }

        [JsonPropertyName("mean_error_pixels")]
        public double MeanError { get; set; }

        [JsonPropertyName("max_error_pixels")]
        public double MaxError { get; set; }

        [JsonPropertyName("std_dev_error")]
        public double StdDevError { get; set; }

        [JsonPropertyName("mean_velocity")]
        public double MeanVelocity { get; set; }

        [JsonPropertyName("jitter_reduction_percent")]
        public double JitterReductionPercent { get; set; }

        [JsonPropertyName("samples")]
        public List<GazeSample> Samples { get; set; } = new();

        [JsonPropertyName("feature_config")]
        public Dictionary<string, bool> FeatureConfig { get; set; } = new();
    }

    private List<GazeSample>? currentSamples;
    private long testStartMs;
    private bool isRecording;
    public bool IsRecording => isRecording;

    public void StartRecording()
    {
        currentSamples = new List<GazeSample>(5000);
        testStartMs = Environment.TickCount64;
        isRecording = true;
    }

    public void RecordSample(
        BeamPoint rawPoint,
        BeamPoint filteredPoint,
        TrackingConfidence confidence,
        double velocity)
    {
        if (!isRecording || currentSamples == null)
            return;

        currentSamples.Add(new GazeSample
        {
            TimestampMs = Environment.TickCount64 - testStartMs,
            RawX = rawPoint.X,
            RawY = rawPoint.Y,
            FilteredX = filteredPoint.X,
            FilteredY = filteredPoint.Y,
            Confidence = confidence.ToString(),
            Velocity = velocity
        });
    }

    public TestResults StopRecording(string testName, CursorController controller)
    {
        isRecording = false;

        if (currentSamples == null || currentSamples.Count == 0)
            return new TestResults
            {
                TestName = testName,
                SampleCount = 0,
                DurationMs = 0,
                MeanError = 0,
                MaxError = 0,
                StdDevError = 0,
                MeanVelocity = 0,
                JitterReductionPercent = 0
            };

        long duration = Environment.TickCount64 - testStartMs;

        // Calculate errors (Euclidean distance between raw and filtered)
        var errors = currentSamples
            .Select(s =>
            {
                double dx = s.RawX - s.FilteredX;
                double dy = s.RawY - s.FilteredY;
                return Math.Sqrt(dx * dx + dy * dy);
            })
            .ToList();

        double meanError = errors.Average();
        double maxError = errors.Max();
        double variance = errors.Sum(e => (e - meanError) * (e - meanError)) / errors.Count;
        double stdDevError = Math.Sqrt(variance);

        double meanVelocity = currentSamples.Average(s => s.Velocity);

        // Calculate jitter reduction (variance reduction)
        var rawErrors = currentSamples
            .Skip(1)
            .Select((s, i) =>
            {
                var prev = currentSamples[i];
                double dx = s.RawX - prev.RawX;
                double dy = s.RawY - prev.RawY;
                return Math.Sqrt(dx * dx + dy * dy);
            })
            .ToList();

        var filteredErrors = currentSamples
            .Skip(1)
            .Select((s, i) =>
            {
                var prev = currentSamples[i];
                double dx = s.FilteredX - prev.FilteredX;
                double dy = s.FilteredY - prev.FilteredY;
                return Math.Sqrt(dx * dx + dy * dy);
            })
            .ToList();

        double rawVariance = rawErrors.Any() ? rawErrors.Sum(e => e * e) / rawErrors.Count : 0;
        double filteredVariance = filteredErrors.Any() ? filteredErrors.Sum(e => e * e) / filteredErrors.Count : 0;
        double jitterReduction = rawVariance > 0 ? (1 - filteredVariance / rawVariance) * 100 : 0;

        var results = new TestResults
        {
            TestName = testName,
            DurationMs = duration,
            SampleCount = currentSamples.Count,
            MeanError = meanError,
            MaxError = maxError,
            StdDevError = stdDevError,
            MeanVelocity = meanVelocity,
            JitterReductionPercent = jitterReduction,
            Samples = currentSamples,
            FeatureConfig = new Dictionary<string, bool>
            {
                { "UseKalman", controller.UseKalman },
                { "UseAdaptiveSmoothing", controller.UseAdaptiveSmoothing },
                { "UseVelocityDeadZone", controller.UseVelocityDeadZone },
                { "Use3DGazeVector", controller.Use3DGazeVector },
                { "UseConfidenceFiltering", controller.UseConfidenceFiltering }
            }
        };

        currentSamples = null;
        return results;
    }

    public void SaveResults(string filePath, TestResults results)
    {
        var options = new JsonSerializerOptions { WriteIndented = true };
        string json = JsonSerializer.Serialize(results, options);
        File.WriteAllText(filePath, json);
    }

    public TestResults LoadResults(string filePath)
    {
        string json = File.ReadAllText(filePath);
        return JsonSerializer.Deserialize<TestResults>(json) ??
            throw new InvalidOperationException("Failed to deserialize test results");
    }

    public string GenerateReport(List<TestResults> allResults)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("╔════════════════════════════════════════════════════════════════╗");
        sb.AppendLine("║           GAZE TRACKING ACCURACY TEST RESULTS                  ║");
        sb.AppendLine("╚════════════════════════════════════════════════════════════════╝");
        sb.AppendLine();

        foreach (var result in allResults)
        {
            sb.AppendLine($"Test: {result.TestName}");
            sb.AppendLine($"  Duration: {result.DurationMs}ms | Samples: {result.SampleCount}");
            sb.AppendLine($"  Mean Error: {result.MeanError:F2}px | Max: {result.MaxError:F2}px | StdDev: {result.StdDevError:F2}px");
            sb.AppendLine($"  Mean Velocity: {result.MeanVelocity:F2}px/ms");
            sb.AppendLine($"  Jitter Reduction: {result.JitterReductionPercent:F1}%");
            sb.AppendLine($"  Pipeline: {string.Join(", ", result.FeatureConfig.Where(kv => kv.Value).Select(kv => kv.Key))}");
            sb.AppendLine();
        }

        // Comparison analysis
        if (allResults.Count > 1)
        {
            sb.AppendLine("╔════════════════════════════════════════════════════════════════╗");
            sb.AppendLine("║                      COMPARATIVE ANALYSIS                      ║");
            sb.AppendLine("╚════════════════════════════════════════════════════════════════╝");
            sb.AppendLine();

            var baseline = allResults[0];
            foreach (var result in allResults.Skip(1))
            {
                double errorImprovement = ((baseline.MeanError - result.MeanError) / baseline.MeanError) * 100;
                double jitterImprovement = result.JitterReductionPercent - baseline.JitterReductionPercent;

                sb.AppendLine($"{result.TestName} vs {baseline.TestName}:");
                sb.AppendLine($"  Error Improvement: {errorImprovement:+0.0;-0.0}%");
                sb.AppendLine($"  Jitter Improvement: {jitterImprovement:+0.0;-0.0}%");
                sb.AppendLine();
            }
        }

        return sb.ToString();
    }
}
