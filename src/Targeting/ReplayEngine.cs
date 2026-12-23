using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace EyeTrackerMouse.Targeting;

internal sealed record ReplayRow(
    string SessionId, string InputFile, int HorizonMs, string Baseline,
    int TotalClicks, int Evaluated, int Top1Hits, int Top3Hits,
    int NoSnapshot, int MissingTarget, int NoFixation, int NoCalibration);

/// <summary>The session was recorded with a game profile replay does not evaluate.</summary>
internal sealed class UnsupportedGameProfileException(string message) : Exception(message);

internal static class ReplayEngine
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static void WriteCsv(TextWriter writer, IEnumerable<ReplayRow> rows)
    {
        writer.WriteLine("session_id,input_file,horizon_ms,baseline,total_clicks,evaluated,top1_hits,top1_rate,top3_hits,top3_rate,no_snapshot,missing_target,no_fixation,no_calibration");
        foreach (ReplayRow row in rows)
        {
            static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
            static string Rate(int hits, int count) => count == 0 ? "" : ((double)hits / count).ToString("R", CultureInfo.InvariantCulture);
            writer.WriteLine(string.Join(",", Csv(row.SessionId), Csv(row.InputFile), row.HorizonMs.ToString(CultureInfo.InvariantCulture),
                row.Baseline, row.TotalClicks, row.Evaluated, row.Top1Hits, Rate(row.Top1Hits, row.Evaluated),
                row.Top3Hits, Rate(row.Top3Hits, row.Evaluated), row.NoSnapshot, row.MissingTarget, row.NoFixation, row.NoCalibration));
        }
    }

    public static IReadOnlyList<ReplayRow> Evaluate(string path) => Load(path, false).Rows;

    public static IReadOnlyList<DriftReplayRow> EvaluateDrift(string path) => Load(path, true).DriftRows;

    private static (IReadOnlyList<ReplayRow> Rows, IReadOnlyList<DriftReplayRow> DriftRows) Load(string path, bool drift)
    {
        GazeRecordingMetadata? header = null;
        GazeRecordingSummary? summary = null;
        var samples = new List<GazeSample>();
        var snapshots = new List<RecordedGameSnapshot>();
        var clicks = new List<RecordedGameClick>();
        foreach (string line in File.ReadLines(path))
        {
            using JsonDocument document = JsonDocument.Parse(line);
            JsonElement root = document.RootElement;
            string kind = root.GetProperty("kind").GetString() ?? throw new InvalidDataException("Missing entry kind.");
            switch (kind)
            {
                case "session":
                    if (header != null) throw new InvalidDataException("Duplicate session header.");
                    header = root.Deserialize<GazeRecordingMetadata>(Options)
                        ?? throw new InvalidDataException("Invalid session header.");
                    // Checked before reading further: other profiles record other event kinds.
                    // Sessions from before game profiles have no profile id and are Slay the Spire 2.
                    if (header.GameProfile is string profile && profile != Sts2Profile.ProfileId)
                        throw new UnsupportedGameProfileException(
                            $"Session {header.SessionId} was recorded with game profile '{profile}'; replay evaluates " +
                            $"only '{Sts2Profile.ProfileId}' (Slay the Spire 2) sessions.");
                    break;
                case "sample":
                    samples.Add(root.Deserialize<GazeSample>(Options) ?? throw new InvalidDataException("Invalid sample."));
                    break;
                case "gameSnapshot":
                    var snapshot = root.Deserialize<RecordedGameSnapshot>(Options) ?? throw new InvalidDataException("Invalid snapshot.");
                    if (snapshot.Snapshot == null) throw new InvalidDataException("Missing game snapshot.");
                    Sts2Profile.Validate(snapshot.Snapshot);
                    snapshots.Add(snapshot);
                    break;
                case "gameClick":
                    var click = root.Deserialize<RecordedGameClick>(Options) ?? throw new InvalidDataException("Invalid click.");
                    if (click.Click == null) throw new InvalidDataException("Missing game click.");
                    Sts2Profile.Validate(click.Click);
                    clicks.Add(click);
                    break;
                case "summary":
                    if (summary != null) throw new InvalidDataException("Duplicate summary.");
                    summary = root.Deserialize<GazeRecordingSummary>(Options)
                        ?? throw new InvalidDataException("Invalid summary.");
                    break;
                case "status":
                    break;
                default:
                    throw new InvalidDataException($"Unknown entry kind: {kind}.");
            }
        }
        if (header is null || header.SchemaVersion != 1 || header.StopwatchFrequency <= 0 ||
            summary is null || summary.SessionId != header.SessionId)
            throw new InvalidDataException("Session header or final summary is missing or invalid.");
        if (summary.DroppedEntries != 0)
            throw new InvalidDataException($"Session has {summary.DroppedEntries} dropped entries; results would be incomplete.");
        if (summary.SamplesWritten != samples.Count)
            throw new InvalidDataException("Sample count does not match the final summary.");
        if (summary.GameSnapshotsWritten != snapshots.Count || summary.GameClicksWritten != clicks.Count)
            throw new InvalidDataException("Game event counts do not match the final summary.");
        if (snapshots.Count == 0)
            throw new InvalidDataException("No game snapshots in session; record with Game Bridge enabled.");
        header.Calibration?.Validate();
        samples.Sort((a, b) => a.LocalReceiptTicks.CompareTo(b.LocalReceiptTicks));
        snapshots.Sort((a, b) => a.LocalReceiptTicks.CompareTo(b.LocalReceiptTicks));
        clicks.Sort((a, b) => a.LocalReceiptTicks.CompareTo(b.LocalReceiptTicks));

        var rows = new List<ReplayRow>();
        if (!drift) foreach (int horizon in new[] { 300, 150, 0 })
        {
            rows.Add(EvaluateBaseline(header, path, samples, snapshots, clicks, horizon, false));
            rows.Add(EvaluateBaseline(header, path, samples, snapshots, clicks, horizon, true));
        }
        return (rows, drift ? DriftReplay.Evaluate(header, path, samples, snapshots, clicks) : []);
    }

    private static ReplayRow EvaluateBaseline(GazeRecordingMetadata header, string path,
        List<GazeSample> samples, List<RecordedGameSnapshot> snapshots, List<RecordedGameClick> clicks,
        int horizonMs, bool calibrated)
    {
        var detector = new FixationDetector(header.StopwatchFrequency);
        Fixation? previousFixation = null;
        int sampleIndex = 0, snapshotIndex = 0;
        RecordedGameSnapshot? snapshot = null;
        int evaluated = 0, top1 = 0, top3 = 0, noSnapshot = 0, missingTarget = 0, noFixation = 0, noCalibration = 0;
        foreach (RecordedGameClick recorded in clicks)
        {
            long cutoff = recorded.LocalReceiptTicks - (long)(header.StopwatchFrequency * (horizonMs / 1000.0));
            while (sampleIndex < samples.Count && samples[sampleIndex].LocalReceiptTicks <= cutoff)
            {
                GazeSample sample = samples[sampleIndex++];
                if (!Enum.TryParse(sample.GazeConfidence, out FixationConfidence confidence) || !Enum.IsDefined(confidence))
                    throw new InvalidDataException($"Unknown gaze confidence: {sample.GazeConfidence}.");
                var gaze = new PointF(sample.GazeX, sample.GazeY);
                if (calibrated && header.Calibration != null)
                    gaze = header.Calibration.Correct(gaze, header.Settings.GazeOffsetStrengthX, header.Settings.GazeOffsetStrengthY);
                Fixation? completed = detector.Add(new FixationInput(sample.LocalReceiptTicks, gaze.X, gaze.Y, confidence));
                if (completed != null) previousFixation = completed;
            }
            while (snapshotIndex < snapshots.Count && snapshots[snapshotIndex].LocalReceiptTicks <= cutoff)
                snapshot = snapshots[snapshotIndex++];
            if (calibrated && header.Calibration == null) { noCalibration++; continue; }
            if (snapshot == null || snapshot.Snapshot.Screen != recorded.Click.Screen ||
                cutoff - snapshot.LocalReceiptTicks > header.StopwatchFrequency / 2.0)
            {
                noSnapshot++;
                continue;
            }
            GameNode[] candidates = snapshot.Snapshot.Nodes.Where(node => node.Enabled).ToArray();
            if (recorded.Click.Button != "left" || string.IsNullOrEmpty(recorded.Click.NodeId) ||
                candidates.Count(node => node.Id == recorded.Click.NodeId) != 1)
            {
                missingTarget++;
                continue;
            }
            Fixation? selected = detector.Current ?? previousFixation;
            if (selected == null || cutoff - selected.Value.EndTicks > header.StopwatchFrequency * 0.6)
            {
                noFixation++;
                continue;
            }
            Fixation fixation = selected.Value;
            string[] ranked = CandidateRanking.Rank(candidates, fixation.CenterX, fixation.CenterY)
                .Take(3).Select(node => node.Id).ToArray();
            evaluated++;
            if (ranked[0] == recorded.Click.NodeId) top1++;
            if (ranked.Contains(recorded.Click.NodeId, StringComparer.Ordinal)) top3++;
        }
        return new ReplayRow(header.SessionId, Path.GetFileName(path), horizonMs, calibrated ? "calibrated" : "raw",
            clicks.Count, evaluated, top1, top3, noSnapshot, missingTarget, noFixation, noCalibration);
    }

}
