using System.Globalization;

namespace EyeTrackerMouse.Targeting;

internal sealed record DriftReplayRow(string SessionId, string InputFile, string Variant,
    string SelectedVariant, int HorizonMs, int TotalClicks, int Evaluated, int Top1Hits,
    int Top3Hits, int TrainingUpdates, int UnknownGestures, int DragGestures,
    int NoSnapshot, int MissingTarget, int NoFixation, int NoRawFixation, int MissingHead,
    int Top1BothHits, int Top1VariantOnly, int Top1RawOnly);

internal static class DriftReplay
{
    public static void WriteCsv(TextWriter writer, IEnumerable<DriftReplayRow> rows)
    {
        writer.WriteLine("session_id,input_file,variant,selected_variant,horizon_ms,total_clicks,evaluated,top1_hits,top1_rate,top3_hits,top3_rate,training_updates,unknown_gestures,drag_gestures,no_snapshot,missing_target,no_fixation,no_raw_fixation,missing_head,top1_both_hits,top1_variant_only,top1_raw_only");
        static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
        static string Rate(int hits, int count) => count == 0 ? "" : ((double)hits / count).ToString("R", CultureInfo.InvariantCulture);
        foreach (DriftReplayRow row in rows)
            writer.WriteLine(string.Join(",", Csv(row.SessionId), Csv(row.InputFile), row.Variant, row.SelectedVariant,
                row.HorizonMs, row.TotalClicks, row.Evaluated, row.Top1Hits, Rate(row.Top1Hits, row.Evaluated),
                row.Top3Hits, Rate(row.Top3Hits, row.Evaluated), row.TrainingUpdates, row.UnknownGestures, row.DragGestures,
                row.NoSnapshot, row.MissingTarget, row.NoFixation, row.NoRawFixation, row.MissingHead,
                row.Top1BothHits, row.Top1VariantOnly, row.Top1RawOnly));
    }

    public static IReadOnlyList<DriftReplayRow> Evaluate(
        GazeRecordingMetadata header, string path, List<GazeSample> samples,
        List<RecordedGameSnapshot> snapshots, List<RecordedGameClick> clicks)
    {
        if (header.Calibration == null) throw new InvalidDataException("Drift replay requires a calibration.");
        var rows = new List<DriftReplayRow>();
        foreach (int horizon in new[] { 300, 150, 0 })
        {
            rows.Add(EvaluateVariant(header, path, samples, snapshots, clicks, horizon, DriftVariant.SteadyStart, true));
            foreach (DriftVariant variant in Enum.GetValues<DriftVariant>())
            {
                rows.Add(EvaluateVariant(header, path, samples, snapshots, clicks, horizon, variant, false));
                if (variant != DriftVariant.SteadyStart)
                    rows.Add(EvaluateVariant(header, path, samples, snapshots, clicks, horizon, variant, true));
            }
        }
        return rows;
    }

    private static DriftReplayRow EvaluateVariant(GazeRecordingMetadata header, string path,
        List<GazeSample> samples, List<RecordedGameSnapshot> snapshots, List<RecordedGameClick> clicks,
        int horizonMs, DriftVariant variant, bool rawInput)
    {
        long frequency = header.StopwatchFrequency;
        var detector = new FixationDetector(frequency);
        var rawDetector = new FixationDetector(frequency);
        var model = new DriftModel(variant, header.Calibration!.ScreenBounds);
        int sampleIndex = 0, snapshotIndex = 0, trainingIndex = 0;
        int evaluated = 0, top1 = 0, top3 = 0, noSnapshot = 0, missingTarget = 0, noFixation = 0, noRawFixation = 0, missingHead = 0;
        int bothHits = 0, variantOnly = 0, rawOnly = 0;
        Fixation? completed = null, rawCompleted = null;
        RecordedGameSnapshot? snapshot = null;

        GazeHeadPoseSample? HeadAt(long ticks)
        {
            int low = 0, high = sampleIndex - 1, match = -1;
            while (low <= high)
            {
                int mid = low + (high - low) / 2;
                if (samples[mid].LocalReceiptTicks <= ticks) { match = mid; low = mid + 1; }
                else high = mid - 1;
            }

            return match >= 0 && ticks - samples[match].LocalReceiptTicks <= frequency / 10
                ? samples[match].HeadPose : null;
        }

        RecordedGameSnapshot? SnapshotAt(long ticks)
        {
            int low = 0, high = snapshotIndex - 1, match = -1;
            while (low <= high)
            {
                int mid = low + (high - low) / 2;
                if (snapshots[mid].LocalReceiptTicks <= ticks) { match = mid; low = mid + 1; }
                else high = mid - 1;
            }
            return match >= 0 ? snapshots[match] : null;
        }

        void Advance(long cutoff)
        {
            while (sampleIndex < samples.Count && samples[sampleIndex].LocalReceiptTicks <= cutoff)
            {
                GazeSample sample = samples[sampleIndex++];
                while (snapshotIndex < snapshots.Count && snapshots[snapshotIndex].LocalReceiptTicks <= sample.LocalReceiptTicks)
                    snapshot = snapshots[snapshotIndex++];
                if (!Enum.TryParse(sample.GazeConfidence, out FixationConfidence confidence) || !Enum.IsDefined(confidence))
                    throw new InvalidDataException($"Unknown gaze confidence: {sample.GazeConfidence}.");
                PointF p = header.Calibration.Correct(new PointF(sample.GazeX, sample.GazeY),
                    header.Settings.GazeOffsetStrengthX, header.Settings.GazeOffsetStrengthY);
                Fixation? rawEnded = rawDetector.Add(new FixationInput(sample.LocalReceiptTicks, sample.GazeX, sample.GazeY, confidence));
                if (rawEnded != null) rawCompleted = rawEnded;
                Fixation? ended = detector.Add(new FixationInput(sample.LocalReceiptTicks, p.X, p.Y, confidence));
                if (ended != null) completed = ended;
                Fixation? modelEnded = rawInput ? rawEnded : ended;
                if (modelEnded is Fixation fixation && variant == DriftVariant.SilentAlign)
                {
                    RecordedGameSnapshot? fixationSnapshot = SnapshotAt(fixation.EndTicks);
                    if (fixationSnapshot != null &&
                        fixation.EndTicks - fixationSnapshot.LocalReceiptTicks <= frequency / 2)
                    {
                        var candidates = fixationSnapshot.Snapshot.Nodes.Where(n => n.Enabled)
                            .Select(n => (Node: n, Distance: CandidateRanking.DistanceSquared(fixation.CenterX, fixation.CenterY, n.Rect)))
                            .OrderBy(item => item.Distance).Take(2).ToArray();
                        if (candidates.Length == 2 && candidates[0].Node.Rect[2] <= 120 &&
                            candidates[0].Node.Rect[3] <= 120 && candidates[0].Distance <= 625 && candidates[1].Distance >= 10000)
                        {
                            double[] rect = candidates[0].Node.Rect;
                            model.Observe(fixation.CenterX, fixation.CenterY, rect[0] + rect[2] / 2,
                                rect[1] + rect[3] / 2, rect[2], rect[3], HeadAt(fixation.EndTicks), 0.1);
                        }
                    }
                }
            }
            while (snapshotIndex < snapshots.Count && snapshots[snapshotIndex].LocalReceiptTicks <= cutoff)
                snapshot = snapshots[snapshotIndex++];
        }

        Fixation? Current(FixationDetector source, Fixation? previous, long cutoff)
        {
            Fixation? fixation = source.Current ?? previous;
            return fixation != null && cutoff - fixation.Value.EndTicks <= frequency * 0.6 ? fixation : null;
        }

        bool Target(RecordedGameClick click, long cutoff, out GameNode[] candidates, out GameNode? target)
        {
            candidates = [];
            target = null;
            if (snapshot == null || snapshot.Snapshot.Screen != click.Click.Screen ||
                cutoff - snapshot.LocalReceiptTicks > frequency / 2.0) return false;
            candidates = snapshot.Snapshot.Nodes.Where(node => node.Enabled).ToArray();
            if (click.Click.Button != "left" || string.IsNullOrEmpty(click.Click.NodeId)) return false;
            GameNode[] matches = candidates.Where(node => node.Id == click.Click.NodeId).ToArray();
            if (matches.Length != 1) return false;
            target = matches[0];
            return true;
        }

        for (int clickIndex = 0; clickIndex < clicks.Count; clickIndex++)
        {
            RecordedGameClick click = clicks[clickIndex];
            long cutoff = click.LocalReceiptTicks - (long)(frequency * horizonMs / 1000.0);
            while (trainingIndex < clicks.Count && clicks[trainingIndex].LocalReceiptTicks < cutoff &&
                   trainingIndex < clickIndex)
            {
                RecordedGameClick training = clicks[trainingIndex++];
                Advance(training.LocalReceiptTicks);
                Fixation? fixation = rawInput
                    ? Current(rawDetector, rawCompleted, training.LocalReceiptTicks)
                    : Current(detector, completed, training.LocalReceiptTicks);
                if (variant != DriftVariant.SilentAlign && training.Click.IsDrag == false &&
                    fixation is Fixation fix && Target(training, training.LocalReceiptTicks, out _, out GameNode? target))
                {
                    double[] r = target!.Rect;
                    double[] cursor = training.Click.Cursor;
                    if (CandidateRanking.DistanceSquared(cursor[0], cursor[1], r) == 0)
                        model.Observe(fix.CenterX, fix.CenterY, cursor[0], cursor[1],
                            r[2], r[3], HeadAt(fix.EndTicks));
                }
            }
            Advance(cutoff);
            if (click.Click.IsDrag != false) continue;
            if (snapshot == null || snapshot.Snapshot.Screen != click.Click.Screen ||
                cutoff - snapshot.LocalReceiptTicks > frequency / 2.0) { noSnapshot++; continue; }
            if (!Target(click, cutoff, out GameNode[] nodes, out _)) { missingTarget++; continue; }
            Fixation? current = Current(detector, completed, cutoff);
            if (current is not Fixation calibrated) { noFixation++; continue; }
            Fixation? rawCurrent = Current(rawDetector, rawCompleted, cutoff);
            if (rawCurrent is not Fixation raw) { noRawFixation++; continue; }
            Fixation selected = rawInput ? raw : calibrated;
            GazeHeadPoseSample? head = HeadAt(selected.EndTicks);
            if (!DriftModel.HasUsableHead(head)) missingHead++;
            var delta = model.Predict(selected.CenterX, selected.CenterY, head);
            string[] Rank(double x, double y) => CandidateRanking.Rank(nodes, x, y)
                .Take(3).Select(node => node.Id).ToArray();
            string[] rawRanked = Rank(raw.CenterX, raw.CenterY);
            string[] ranked = Rank(selected.CenterX + delta.X, selected.CenterY + delta.Y);
            evaluated++;
            bool hit = ranked[0] == click.Click.NodeId;
            bool rawHit = rawRanked[0] == click.Click.NodeId;
            if (hit) top1++;
            if (hit && rawHit) bothHits++;
            else if (hit) variantOnly++;
            else if (rawHit) rawOnly++;
            if (ranked.Contains(click.Click.NodeId, StringComparer.Ordinal)) top3++;
        }
        string name = rawInput ? variant == DriftVariant.SteadyStart ? "RawGaze" : $"Raw{variant}" : variant.ToString();
        return new DriftReplayRow(header.SessionId, Path.GetFileName(path), name,
            header.SelectedDriftVariant?.ToString() ?? "unspecified", horizonMs, clicks.Count, evaluated,
            top1, top3, model.Updates, clicks.Count(c => c.Click.IsDrag == null), clicks.Count(c => c.Click.IsDrag == true),
            noSnapshot, missingTarget, noFixation, noRawFixation, missingHead, bothHits, variantOnly, rawOnly);
    }

}
