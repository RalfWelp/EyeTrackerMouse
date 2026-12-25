using System.Globalization;
using System.Text.Json;

namespace EyeTrackerMouse.Targeting;

/// <summary>One parameter set of the DRG target selection (stage D2).</summary>
/// <param name="Dwell">False: the favourite is the nearest candidate of each update, without binding.</param>
/// <param name="KeepOnLowConfidence">
/// True: low-confidence gaze samples are skipped instead of resetting the selection (blink tolerance);
/// the selection then only resets after 200 ms without usable gaze.
/// </param>
/// <param name="HitCorrection">True: the gaze is corrected by the running offset from player hits (<see cref="HitOffset"/>).</param>
internal sealed record DrgSelectionConfig(double RadiusDeg, bool Dwell, int WindowMs, double Share, int ReleaseMs,
    bool KeepOnLowConfidence, bool HitCorrection = false)
{
    public string Name => (Dwell
        ? FormattableString.Invariant($"r{RadiusDeg:0.#}_w{WindowMs}_s{Share:0.##}_rel{ReleaseMs}")
        : FormattableString.Invariant($"r{RadiusDeg:0.#}_nearest")) +
        (KeepOnLowConfidence ? "_blink" : "") + (HitCorrection ? "_hitfix" : "");

    /// <summary>The live values plus a sweep around them, without and with the hit correction.</summary>
    public static IReadOnlyList<DrgSelectionConfig> Sweep()
    {
        var configs = new List<DrgSelectionConfig>();
        int release = (int)GazeDwell.DefaultRelease.TotalMilliseconds;
        foreach (bool correction in new[] { false, true })
            foreach (double radius in new[] { 2.0, 3.0, 4.0, 5.0, 8.0 })
            {
                configs.Add(new(radius, false, 0, 0, 0, false, correction));
                foreach (int window in new[] { 50, 100, 150 })
                    configs.Add(new(radius, true, window, GazeDwell.DefaultShare, release, false, correction));
            }
        configs.Add(new(5, true, 50, GazeDwell.DefaultShare, release, true, true));
        configs.Add(new(5, true, 50, GazeDwell.DefaultShare, 600, false, true));
        return configs;
    }
}

/// <summary>
/// Result of one session, configuration and horizon: for player hits (an own shot within
/// <see cref="DrgSelectionReplay.ShotWindowMs"/> before the damage), what the favourite was
/// <see cref="HorizonMs"/> before the hit. Onsets are the first player hit on an enemy after
/// <see cref="DrgSelectionReplay.OnsetGapMs"/> without one, the moment an aim lock would have to snap.
/// </summary>
internal sealed record DrgSelectionRow(
    string SessionId, string InputFile, string Config, int HorizonMs, bool OnsetsOnly,
    int Hits, int Favourite, int Other, int None, int NotCandidate, double FavouriteChangesPerMinute);

/// <summary>
/// Plausibility of one session's gaze: where the raw gaze was at player hits relative to the
/// crosshair (view centre), median in pixels and degrees. A hit enemy is near the crosshair,
/// so a large, steady offset means the tracker was off, and the hit rates are not about selection.
/// </summary>
internal sealed record DrgGazeCheck(string SessionId, string InputFile, double Minutes, int Hits, int Onsets,
    double OffsetXPx, double OffsetYPx, double OffsetDeg);

internal sealed record DrgSelectionResult(IReadOnlyList<DrgSelectionRow> Rows, DrgGazeCheck Check);

/// <summary>
/// Replays the DRG target selection of a passive recording (stage D2): the recorded gaze and
/// frames drive the live chain (line-of-sight hold, view-angle ranking, gaze binding) for
/// several parameter sets, and the enemy the player hits next is the label.
/// </summary>
internal static class DrgSelectionReplay
{
    public const int ShotWindowMs = 300;
    public const int OnsetGapMs = 1000;
    public static readonly int[] Horizons = [0, 150, 300, 500];
    private const double RecentGazeSeconds = 0.04;
    private const double StaleGazeSeconds = 0.2;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    private sealed record Frame(long Ticks, GameNode[] Available, HashSet<string> Ids, AngularTargets? Angular);
    private sealed record Hit(long Ticks, string TargetId, bool Onset);

    public static void WriteCsv(TextWriter writer, IEnumerable<DrgSelectionRow> rows)
    {
        writer.WriteLine("session_id,input_file,config,horizon_ms,onsets_only,hits,favourite,favourite_rate,other,none,not_candidate,favourite_changes_per_min");
        foreach (DrgSelectionRow row in rows)
        {
            static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
            static string Rate(int hits, int count) => count == 0 ? "" : ((double)hits / count).ToString("0.000", CultureInfo.InvariantCulture);
            writer.WriteLine(string.Join(",", Csv(row.SessionId), Csv(row.InputFile), Csv(row.Config),
                row.HorizonMs.ToString(CultureInfo.InvariantCulture), row.OnsetsOnly ? "1" : "0", row.Hits,
                row.Favourite, Rate(row.Favourite, row.Hits), row.Other, row.None, row.NotCandidate,
                row.FavouriteChangesPerMinute.ToString("0.0", CultureInfo.InvariantCulture)));
        }
    }

    public static DrgSelectionResult Evaluate(string path) =>
        Evaluate(path, DrgSelectionConfig.Sweep());

    public static DrgSelectionResult Evaluate(string path, IReadOnlyList<DrgSelectionConfig> configs)
    {
        GazeRecordingMetadata? header = null;
        GazeRecordingSummary? summary = null;
        var samples = new List<GazeSample>();
        var frames = new List<RecordedDrgFrame>();
        var events = new List<RecordedDrgEvent>();
        foreach (string line in File.ReadLines(path))
        {
            using JsonDocument document = JsonDocument.Parse(line);
            JsonElement root = document.RootElement;
            switch (root.GetProperty("kind").GetString())
            {
                case "session":
                    header = root.Deserialize<GazeRecordingMetadata>(Options) ?? throw new InvalidDataException("Invalid session header.");
                    if (header.GameProfile != DrgProfile.ProfileId)
                        throw new UnsupportedGameProfileException(
                            $"Session {header.SessionId} was recorded with game profile '{header.GameProfile ?? Sts2Profile.ProfileId}'; " +
                            $"--drg-select evaluates only '{DrgProfile.ProfileId}' sessions.");
                    break;
                case "sample":
                    samples.Add(root.Deserialize<GazeSample>(Options) ?? throw new InvalidDataException("Invalid sample."));
                    break;
                case "drgFrame":
                    RecordedDrgFrame frame = root.Deserialize<RecordedDrgFrame>(Options) ?? throw new InvalidDataException("Invalid frame.");
                    DrgProtocol.Validate(frame.Frame ?? throw new InvalidDataException("Missing frame."));
                    frames.Add(frame);
                    break;
                case "drgEvent":
                    RecordedDrgEvent drgEvent = root.Deserialize<RecordedDrgEvent>(Options) ?? throw new InvalidDataException("Invalid event.");
                    DrgProtocol.Validate(drgEvent.Event ?? throw new InvalidDataException("Missing event."));
                    events.Add(drgEvent);
                    break;
                case "summary":
                    summary = root.Deserialize<GazeRecordingSummary>(Options) ?? throw new InvalidDataException("Invalid summary.");
                    break;
            }
        }
        if (header is null || summary is null || summary.SessionId != header.SessionId || header.StopwatchFrequency <= 0)
            throw new InvalidDataException("Session header or final summary is missing or invalid.");
        if (summary.DroppedEntries != 0)
            throw new InvalidDataException($"Session has {summary.DroppedEntries} dropped entries; results would be incomplete.");
        if (frames.Count == 0)
            throw new InvalidDataException("No DRG frames in session; record while the bridge listens to DRG.");
        samples.Sort((a, b) => a.LocalReceiptTicks.CompareTo(b.LocalReceiptTicks));
        frames.Sort((a, b) => a.LocalReceiptTicks.CompareTo(b.LocalReceiptTicks));
        events.Sort((a, b) => a.LocalReceiptTicks.CompareTo(b.LocalReceiptTicks));

        long frequency = header.StopwatchFrequency;
        Frame[] prepared = Prepare(frames, frequency);
        Hit[] hits = PlayerHits(events, frequency);
        double minutes = (samples.Count > 0 ? samples[^1].LocalReceiptTicks - samples[0].LocalReceiptTicks : 0) / (double)frequency / 60;
        string file = Path.GetFileName(path);

        var rows = new List<DrgSelectionRow>();
        foreach (DrgSelectionConfig config in configs)
        {
            List<(long Ticks, string? Id)> timeline = Simulate(config, samples, events, prepared, frequency);
            int changes = timeline.Count(change => change.Id != null);
            double perMinute = minutes > 0 ? changes / minutes : 0;
            foreach (bool onsets in new[] { false, true })
                foreach (int horizon in Horizons)
                {
                    int count = 0, favourite = 0, other = 0, none = 0, notCandidate = 0;
                    foreach (Hit hit in hits.Where(hit => !onsets || hit.Onset))
                    {
                        long at = hit.Ticks - (long)(horizon / 1000.0 * frequency);
                        count++;
                        string? id = FavouriteAt(timeline, at);
                        if (id == hit.TargetId) favourite++;
                        else if (FrameAt(prepared, at) is not Frame frame || !frame.Ids.Contains(hit.TargetId)) notCandidate++;
                        else if (id != null) other++;
                        else none++;
                    }
                    rows.Add(new DrgSelectionRow(header.SessionId, file, config.Name, horizon, onsets,
                        count, favourite, other, none, notCandidate, perMinute));
                }
        }
        return new DrgSelectionResult(rows, CheckGaze(header.SessionId, file, minutes, samples, frames, hits, frequency));
    }

    private static DrgGazeCheck CheckGaze(string sessionId, string file, double minutes, List<GazeSample> samples,
        List<RecordedDrgFrame> frames, Hit[] hits, long frequency)
    {
        var dx = new List<double>();
        var dy = new List<double>();
        var degrees = new List<double>();
        long recentTicks = (long)(RecentGazeSeconds * frequency);
        foreach (Hit hit in hits)
        {
            int frameIndex = frames.FindLastIndex(frame => frame.LocalReceiptTicks <= hit.Ticks);
            if (frameIndex < 0 || DrgProtocol.ToAngularTargets(frames[frameIndex].Frame) is not AngularTargets angular) continue;
            GazeSample[] recent = samples
                .Where(sample => sample.LocalReceiptTicks <= hit.Ticks && hit.Ticks - sample.LocalReceiptTicks <= recentTicks &&
                                 sample.GazeConfidence is "High" or "Medium")
                .ToArray();
            if (recent.Length == 0) continue;
            double x = recent.Average(sample => sample.GazeX), y = recent.Average(sample => sample.GazeY);
            ViewProjection view = angular.View;
            dx.Add(x - view.CenterX);
            dy.Add(y - view.CenterY);
            degrees.Add(view.AngleDeg(x, y, view.CenterX, view.CenterY));
        }
        static double Median(List<double> values)
        {
            if (values.Count == 0) return double.NaN;
            values.Sort();
            return values.Count % 2 == 1 ? values[values.Count / 2] : (values[values.Count / 2 - 1] + values[values.Count / 2]) / 2;
        }
        return new DrgGazeCheck(sessionId, file, minutes, hits.Length, hits.Count(hit => hit.Onset), Median(dx), Median(dy), Median(degrees));
    }

    /// <summary>The frames as the live bridge sees them: after the line-of-sight hold, enabled candidates only.</summary>
    private static Frame[] Prepare(List<RecordedDrgFrame> frames, long frequency)
    {
        var hold = new VisibilityHold(VisibilityHold.DefaultHold, frequency);
        return frames.Select(recorded =>
        {
            IReadOnlyDictionary<string, HeldVisibility> visibility =
                hold.Update(DrgProtocol.LineOfSight(recorded.Frame), recorded.LocalReceiptTicks);
            GameSnapshot snapshot = DrgProtocol.ToDebugSnapshot(recorded.Frame, visibility);
            GameNode[] available = snapshot.Nodes.Where(node => node.Enabled).ToArray();
            return new Frame(recorded.LocalReceiptTicks, available,
                available.Select(node => node.Id).ToHashSet(StringComparer.Ordinal), snapshot.Angular);
        }).ToArray();
    }

    /// <summary>Damage with an own shot shortly before; other damage (Bosco, team mates, freezing, falls) is not the player's aim.</summary>
    private static Hit[] PlayerHits(List<RecordedDrgEvent> events, long frequency)
    {
        long shotWindow = (long)(ShotWindowMs / 1000.0 * frequency), onsetGap = (long)(OnsetGapMs / 1000.0 * frequency);
        long lastShot = long.MinValue;
        var lastHit = new Dictionary<string, long>(StringComparer.Ordinal);
        var hits = new List<Hit>();
        foreach (RecordedDrgEvent recorded in events)
        {
            long now = recorded.LocalReceiptTicks;
            if (recorded.Event.Type == "shot") lastShot = now;
            else if (recorded.Event is { Type: "damage", TargetId: string target } &&
                     lastShot != long.MinValue && now - lastShot <= shotWindow)
            {
                bool onset = !lastHit.TryGetValue(target, out long previous) || now - previous > onsetGap;
                lastHit[target] = now;
                hits.Add(new Hit(now, target, onset));
            }
        }
        return hits.ToArray();
    }

    /// <summary>
    /// The live chain of <c>GameGazeSelection</c> for 3D views: each sample feeds a 40 ms gaze
    /// mean, each frame ranks the candidates by view angle and updates the binding. Returns
    /// the favourite's changes in time order.
    /// </summary>
    private static List<(long Ticks, string? Id)> Simulate(DrgSelectionConfig config, List<GazeSample> samples,
        List<RecordedDrgEvent> events, Frame[] frames, long frequency)
    {
        HitOffset? hitOffset = config.HitCorrection ? new HitOffset(frequency) : null;
        var dwell = config.Dwell
            ? new GazeDwell(TimeSpan.FromMilliseconds(config.WindowMs), config.Share, TimeSpan.FromMilliseconds(config.ReleaseMs), frequency)
            : null;
        var recent = new Queue<(long Ticks, double X, double Y)>();
        long lastGaze = 0;
        string? favourite = null;
        var timeline = new List<(long Ticks, string? Id)>();
        void Set(long ticks, string? id)
        {
            if (id == favourite) return;
            favourite = id;
            timeline.Add((ticks, id));
        }
        void Clear(long ticks)
        {
            recent.Clear();
            lastGaze = 0;
            dwell?.Reset();
            Set(ticks, null);
        }

        int sampleIndex = 0, eventIndex = 0;
        Frame? previous = null;
        foreach (Frame frame in frames)
        {
            while (true)
            {
                long sampleTicks = sampleIndex < samples.Count ? samples[sampleIndex].LocalReceiptTicks : long.MaxValue;
                long eventTicks = hitOffset != null && eventIndex < events.Count ? events[eventIndex].LocalReceiptTicks : long.MaxValue;
                if (Math.Min(sampleTicks, eventTicks) > frame.Ticks) break;
                if (eventTicks < sampleTicks)
                {
                    // Live, the hit uses the enemy's aim point of the latest frame, as here.
                    DrgEvent drgEvent = events[eventIndex++].Event;
                    if (drgEvent.Type == "shot") hitOffset!.Shot(eventTicks);
                    else if (drgEvent is { Type: "damage", TargetId: string target } &&
                             previous?.Angular?.Aim.TryGetValue(target, out double[]? aim) == true)
                        hitOffset!.Damage(eventTicks, aim[0], aim[1]);
                    continue;
                }
                GazeSample sample = samples[sampleIndex++];
                long now = sample.LocalReceiptTicks;
                if (sample.GazeConfidence is not ("High" or "Medium"))
                {
                    if (!config.KeepOnLowConfidence) Clear(now);
                    continue;
                }
                hitOffset?.AddGaze(now, sample.GazeX, sample.GazeY);
                lastGaze = now;
                recent.Enqueue((now, sample.GazeX, sample.GazeY));
                while ((now - recent.Peek().Ticks) / (double)frequency > RecentGazeSeconds) recent.Dequeue();
            }
            previous = frame;
            if (lastGaze == 0 || (frame.Ticks - lastGaze) / (double)frequency > StaleGazeSeconds)
            {
                Clear(frame.Ticks);
                continue;
            }
            if (frame.Angular is not AngularTargets angular) continue;
            double x = recent.Average(sample => sample.X), y = recent.Average(sample => sample.Y);
            if (hitOffset?.Offset is (double offsetX, double offsetY)) { x -= offsetX; y -= offsetY; }
            string? nearest = CandidateRanking.Rank(frame.Available, x, y, angular with { RadiusDeg = config.RadiusDeg })
                .FirstOrDefault()?.Id;
            Set(frame.Ticks, dwell is null ? nearest : dwell.Update(frame.Ticks, nearest, frame.Ids.Contains));
        }
        return timeline;
    }

    private static string? FavouriteAt(List<(long Ticks, string? Id)> timeline, long ticks)
    {
        int low = 0, high = timeline.Count - 1, found = -1;
        while (low <= high)
        {
            int middle = (low + high) / 2;
            if (timeline[middle].Ticks <= ticks) { found = middle; low = middle + 1; }
            else high = middle - 1;
        }
        return found < 0 ? null : timeline[found].Id;
    }

    private static Frame? FrameAt(Frame[] frames, long ticks)
    {
        int low = 0, high = frames.Length - 1, found = -1;
        while (low <= high)
        {
            int middle = (low + high) / 2;
            if (frames[middle].Ticks <= ticks) { found = middle; low = middle + 1; }
            else high = middle - 1;
        }
        return found < 0 ? null : frames[found];
    }
}
