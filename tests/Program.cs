using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using EyeTrackerMouse;
using EyeTrackerMouse.Targeting;
using Sts2GazeBridge;

string directory = Path.Combine(Path.GetTempPath(), $"eyetracker-settings-test-{Guid.NewGuid():N}");
string profile = Path.Combine(directory, "profile.json");
Directory.CreateDirectory(directory);
try
{
    SettingsTransactionTests.Run();
    TrackingConnectionTests.Run();
    TrackingPollerTests.Run();
    TrackingSafetyTransitionTests.Run();
    DisplayLayoutMonitorTests.Run();
    NavigationStateTests.Run();
    TrackingConnectionDisplayStateTests.Run();
    GameSelectionHotkeyTests.Run();
    GameBridgeControllerTests.Run();
    GameBridgeSelectionControllerTests.Run();
    GameTargetActionTests.Run();
    AppSettings original = AppSettings.CreateDefault() with
    {
        PauseKey = Keys.F7, MoveKey = Keys.F10, Control = true, Shift = true,
        DefaultMode = MovementMode.HoldF9, Smoothing = 0.12m, TrackingTimeoutMs = 1200, Theme = AppTheme.Light,
        AutoResume = false, ResumeWindowMs = 8000, KeyboardClickEnabled = true, ClickKey = Keys.F5,
        UseKalman = false, UseAdaptiveSmoothing = false, UseVelocityDeadZone = false,
        KalmanProcessNoise = 0.21m, KalmanMeasurementNoise = 7m,
        AdaptiveProcessNoiseLow = 0.31m, AdaptiveProcessNoiseMedium = 0.16m, AdaptiveProcessNoiseHigh = 0.09m,
        AdaptiveMeasurementNoiseLow = 9m, AdaptiveMeasurementNoiseMedium = 6m, AdaptiveMeasurementNoiseHigh = 3m,
        DeadZoneThreshold = 0.7m, DeadZoneFreezeStrength = 0.8m,
        GazeOffsetStrengthX = 25, GazeOffsetStrengthY = 75, CorrectionMode = GazeCorrectionMode.Manual,
        ManualXLeftGainPercent = 125, ManualXRightGainPercent = 140, ManualXExpo = 50,
        ManualYLeftGainPercent = 110, ManualYRightGainPercent = 200, ManualYExpo = 25,
        SelectionGradientStartRgb = 0x112233, SelectionGradientEndRgb = 0xABCDEF,
        SelectionOpacityPercent = 60, SelectionBorderWidth = 6, SelectionCornerRadius = 20
    };
    SettingsStore.Save(profile, original);
    Check(SettingsStore.Load(profile) == original, "profile round-trip");
    OverlayProfileSet presets = original.GetOverlayProfiles();
    Check(presets.ActiveName == "Current" && presets.Active == OverlayProfile.FromSettings("Current", original) &&
          presets.Profiles.Select(item => item.Name).SequenceEqual(new[] { "Current", "Gold", "Beam", "Teal" }),
        "legacy overlay values remain active alongside the three presets");
    OverlayProfile gold = presets.Profiles.Single(item => item.Name == "Gold");
    var selectedGold = gold.ApplyTo(original with
    {
        OverlayProfiles = new OverlayProfileSet { ActiveName = gold.Name, Profiles = presets.Profiles }
    });
    SettingsStore.Save(profile, selectedGold);
    Check(SettingsStore.Load(profile) == selectedGold, "overlay profiles and active selection round-trip by value");
    var changedLegacy = (selectedGold with { SelectionOpacityPercent = 45 }).SynchronizeActiveOverlay();
    Check(changedLegacy.OverlayProfiles!.Active.Opacity == 45 && changedLegacy.OverlayProfiles.Profiles
        .Single(item => item.Name == "Current").Opacity == original.SelectionOpacityPercent,
        "legacy overlay edits update only the active profile");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, selectedGold with
    {
        OverlayProfiles = new OverlayProfileSet { ActiveName = "Gold", Profiles = [gold, gold with { Name = "gold" }] }
    }), "duplicate overlay profile names rejected");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, selectedGold with
    {
        OverlayProfiles = new OverlayProfileSet { ActiveName = "Missing", Profiles = presets.Profiles }
    }), "missing active overlay profile rejected");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, selectedGold with { SelectionBorderWidth = 9 }),
        "active overlay and rendered values cannot diverge");
    JsonObject brokenOverlay = JsonNode.Parse(File.ReadAllText(profile))!.AsObject();
    brokenOverlay["OverlayProfiles"]!["Profiles"]![0]!.AsObject().Remove("Opacity");
    File.WriteAllText(profile, brokenOverlay.ToJsonString());
    Expect<JsonException>(() => SettingsStore.Load(profile), "incomplete overlay profile rejected");
    SettingsStore.Save(profile, original);
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { ManualYExpo = -25 }),
        "expo must increase outward");
    JsonObject legacySettings = JsonNode.Parse(File.ReadAllText(profile))!.AsObject();
    legacySettings.Remove("ManualXLeftGainPercent");
    legacySettings.Remove("ManualXRightGainPercent");
    legacySettings.Remove("ManualYLeftGainPercent");
    legacySettings.Remove("ManualYRightGainPercent");
    legacySettings["ManualXStart"] = 0;
    legacySettings["ManualXEnd"] = 100;
    legacySettings["ManualYStart"] = 0;
    legacySettings["ManualYEnd"] = 100;
    legacySettings["ManualXExpo"] = -25;
    legacySettings["ManualYExpo"] = -50;
    File.WriteAllText(profile, legacySettings.ToJsonString());
    AppSettings migrated = SettingsStore.Load(profile);
    Check(migrated.ManualXLeftGainPercent == 100 && migrated.ManualXRightGainPercent == 100 &&
          migrated.ManualYLeftGainPercent == 100 && migrated.ManualYRightGainPercent == 100 &&
          migrated.ManualXExpo == 25 && migrated.ManualYExpo == 50,
        "legacy manual settings migrate to valid outward gain curves");
    SettingsStore.Save(profile, AppSettings.CreateDefault());
    Check(SettingsStore.Load(profile) == AppSettings.CreateDefault(), "overwrite");
    SettingsStore.Save(profile, original with { CorrectionMode = GazeCorrectionMode.Off });
    Check(SettingsStore.Load(profile).CorrectionMode == GazeCorrectionMode.Off, "disabled correction mode round-trips");
    SettingsStore.Save(profile, AppSettings.CreateDefault());
    SettingsStore.Save(profile, original with { PauseKey = Keys.F9 });
    Check(SettingsStore.Load(profile).PauseKey == Keys.F9, "F9 can be assigned as a configurable key");
    SettingsStore.Save(profile, original);
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { Smoothing = 0 }), "smoothing bounds");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { TrackingTimeoutMs = 99 }), "timeout bounds");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { Version = 2 }), "version");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { Theme = (AppTheme)99 }), "theme");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { ResumeWindowMs = 999 }), "resume window bounds");
    SettingsStore.Save(profile, original with { ClickKey = Keys.F9 });
    Check(SettingsStore.Load(profile).ClickKey == Keys.F9, "F9 can be assigned as a configurable click key");
    SettingsStore.Save(profile, AppSettings.CreateDefault());
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { ClickKey = original.MoveKey }),
        "conflicting direct-control keys");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { ClickKey = original.PauseKey }),
        "conflicting click and pause key");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { GameLeftClickKey = original.GameRotateLeftKey }),
        "conflicting Game Bridge keys");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { KalmanProcessNoise = 0 }), "Kalman noise bounds");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { AdaptiveMeasurementNoiseLow = 101 }), "adaptive noise bounds");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { DeadZoneThreshold = 0 }), "dead-zone threshold bounds");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { DeadZoneFreezeStrength = 1.01m }), "dead-zone strength bounds");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { GazeOffsetStrengthX = -1 }), "X offset strength lower bound");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { GazeOffsetStrengthY = 101 }), "Y offset strength upper bound");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { ManualXLeftGainPercent = 99 }), "manual gain lower bound");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { ManualYRightGainPercent = 201 }), "manual gain upper bound");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { ManualYExpo = -101 }), "manual expo bounds");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { SelectionOpacityPercent = 9 }),
        "selection overlay opacity bounds");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { SelectionGradientStartRgb = 0x1000000 }),
        "selection overlay colour bounds");
    Check(SettingsStore.Load(profile) == AppSettings.CreateDefault(), "invalid save leaves existing file intact");
    string oldProfile = File.ReadAllText(profile);
    using (JsonDocument document = JsonDocument.Parse(oldProfile))
    {
        var oldSettings = new Dictionary<string, JsonElement>();
        foreach (JsonProperty property in document.RootElement.EnumerateObject())
            if (property.Name != "Theme" && property.Name != "AutoResume" && property.Name != "ResumeWindowMs" &&
                property.Name != "KeyboardClickEnabled" && property.Name != "ClickKey" &&
                property.Name != "MoveKey" && property.Name != "GameRotateLeftKey" && property.Name != "GameRotateRightKey" &&
                property.Name != "GameLeftClickKey" && property.Name != "GameRightClickKey" &&
                property.Name != "UseKalman" && property.Name != "UseAdaptiveSmoothing" && property.Name != "UseVelocityDeadZone" &&
                property.Name != "GazeOffsetStrengthX" && property.Name != "GazeOffsetStrengthY" &&
                property.Name != "CorrectionMode" && !property.Name.StartsWith("Manual") &&
                !property.Name.StartsWith("Kalman") && !property.Name.StartsWith("Adaptive") &&
                !property.Name.StartsWith("DeadZone") && !property.Name.StartsWith("Selection"))
                oldSettings[property.Name] = property.Value.Clone();
        File.WriteAllText(profile, JsonSerializer.Serialize(oldSettings));
    }
    Check(SettingsStore.Load(profile).Theme == AppTheme.Dark, "older profile defaults to dark");
    AppSettings old = SettingsStore.Load(profile);
    Check(old.SelectionOpacityPercent == 85 && old.SelectionBorderWidth == 4 && old.SelectionCornerRadius == 14,
        "older profiles receive selection overlay defaults");
    Check(old.AutoResume && old.ResumeWindowMs == 5000 && !old.KeyboardClickEnabled && old.ClickKey == Keys.F6,
        "older profiles use safe click defaults and automatic recovery");
    Check(old.MoveKey == Keys.F9 && old.GameRotateLeftKey == Keys.F14 && old.GameRotateRightKey == Keys.F16 &&
          old.GameLeftClickKey == Keys.F17 && old.GameRightClickKey == Keys.F18,
        "older profiles receive default movement and Game Bridge shortcuts");
    Check(old.UseKalman && old.UseAdaptiveSmoothing && old.UseVelocityDeadZone &&
          old.KalmanProcessNoise == 0.1m && old.KalmanMeasurementNoise == 4m &&
          old.AdaptiveProcessNoiseLow == 0.3m && old.AdaptiveMeasurementNoiseHigh == 2m &&
          old.DeadZoneThreshold == 0.5m && old.DeadZoneFreezeStrength == 0.3m,
        "older profiles retain existing filter defaults");
    Check(old.GazeOffsetStrengthX == 100 && old.GazeOffsetStrengthY == 100,
        "older profiles retain full calibration correction");
    Check(old.CorrectionMode == GazeCorrectionMode.Calibrated && old.ManualXLeftGainPercent == 100 &&
          old.ManualXRightGainPercent == 100 && old.ManualYExpo == 0,
        "older profiles use calibrated mode and identity manual gain curves");
    var gesture = new MouseGesture();
    gesture.Release(1, 1, 100, 1000);
    Check(gesture.LastDrag(100, 1000) == null, "unmatched release is unknown");
    gesture.Press(0, 0, 100);
    gesture.Move(5, 0);
    gesture.Release(5, 0, 200, 1000);
    Check(gesture.LastDrag(200, 1000) == false && gesture.LastDrag(451, 1000) == null,
        "short gesture is a click and expires");
    gesture.Press(0, 0, 500);
    gesture.Move(9, 0);
    gesture.Release(0, 0, 600, 1000);
    Check(gesture.LastDrag(600, 1000) == true, "maximum motion identifies a drag even after returning");
    gesture.Press(0, 0, 700);
    gesture.Release(0, 0, 1701, 1000);
    Check(gesture.LastDrag(1701, 1000) == true, "long hold is not a training click");
    gesture.Press(0, 0, 1800);
    gesture.Cancel();
    gesture.Release(0, 0, 1900, 1000);
    Check(gesture.LastDrag(1900, 1000) == null, "cancelled gesture is unknown");
    var compass = new DriftModel(DriftVariant.DriftCompass, new Rectangle(0, 0, 1000, 1000));
    compass.Observe(100, 100, 200, 100, 20, 20, null);
    Check(compass.Predict(100, 100, null).X is > 0 and < 100, "drift correction moves towards the observation");
    var steady = new DriftModel(DriftVariant.SteadyStart, new Rectangle(0, 0, 1000, 1000));
    steady.Observe(100, 100, 200, 100, 20, 20, null);
    Check(steady.Updates == 0 && steady.Predict(100, 100, null) == (0, 0),
        "steady baseline never learns");
    var headModel = new DriftModel(DriftVariant.HeadCompass, new Rectangle(0, 0, 1000, 1000));
    headModel.Observe(100, 100, 200, 100, 20, 20, null);
    Check(headModel.Updates == 0, "head model refuses observations without a usable pose");
    foreach (DriftVariant variant in new[] { DriftVariant.DriftCompass, DriftVariant.DriftPilot, DriftVariant.GazeMap, DriftVariant.HeadCompass })
    {
        var adaptive = new DriftModel(variant, new Rectangle(0, 0, 1000, 1000));
        var pose = new GazeHeadPoseSample("High", 1, 0, 0, 0, [1, 0, 0, 0, 1, 0, 0, 0, 1]);
        for (int i = 0; i < 1000; i++)
            adaptive.Observe(100 + i % 600, 100, 150 + i % 600, 100, 20, 20, pose);
        adaptive.Observe(100, 100, 1000000, -1000000, 20, 20, pose);
        var prediction = adaptive.Predict(500, 100, pose);
        Check(double.IsFinite(prediction.X) && double.IsFinite(prediction.Y) &&
              prediction.X > 0 && Math.Abs(prediction.X) <= 300 && Math.Abs(prediction.Y) <= 300,
            $"{variant} remains bounded after repeated updates and an outlier");
    }
    var detector = new FixationDetector(1000);
    Check(detector.Add(new FixationInput(0, 100, 100, FixationConfidence.High)) == null &&
          detector.Add(new FixationInput(50, 110, 110, FixationConfidence.Medium)) == null &&
          detector.Add(new FixationInput(100, 120, 120, FixationConfidence.High)) == null,
        "I-DT accepts the exact duration and dispersion thresholds");
    Fixation? firstFixation = detector.Add(new FixationInput(110, 300, 300, FixationConfidence.High));
    Check(firstFixation is Fixation first && first.StartTicks == 0 && first.EndTicks == 100 &&
          first.SampleCount == 3 && first.CenterX == 110 && first.CenterY == 110 &&
          first.DispersionPixels == 40,
        "I-DT ends a fixation on movement without including the moving sample");
    detector.Add(new FixationInput(160, 300, 300, FixationConfidence.High));
    detector.Add(new FixationInput(210, 300, 300, FixationConfidence.High));
    Fixation? secondFixation = detector.Add(new FixationInput(220, 300, 300, FixationConfidence.Low));
    Check(secondFixation is Fixation second && second.StartTicks == 110 && second.EndTicks == 210 &&
          second.SampleCount == 3, "low confidence ends a fixation");
    detector.Add(new FixationInput(230, 300, 300, FixationConfidence.High));
    detector.Add(new FixationInput(280, 300, 300, FixationConfidence.High));
    Check(detector.Add(new FixationInput(281, 300, 300, FixationConfidence.LostTracking)) == null,
        "tracking loss discards a candidate shorter than the minimum duration");
    detector.Add(new FixationInput(300, 100, 100, FixationConfidence.High));
    detector.Add(new FixationInput(350, 100, 100, FixationConfidence.High));
    detector.Add(new FixationInput(400, 100, 100, FixationConfidence.High));
    Fixation? gapFixation = detector.Add(new FixationInput(501, 100, 100, FixationConfidence.High));
    Check(gapFixation is Fixation gap && gap.StartTicks == 300 && gap.EndTicks == 400,
        "a long sample gap ends a fixation");
    detector.Add(new FixationInput(551, 100, 100, FixationConfidence.High));
    detector.Add(new FixationInput(601, 100, 100, FixationConfidence.High));
    Check(detector.Complete() is Fixation finalFixation && finalFixation.StartTicks == 501 &&
          finalFixation.EndTicks == 601 && detector.Complete() == null,
        "end of input flushes the last fixation exactly once");
    var slidingDetector = new FixationDetector(1000);
    slidingDetector.Add(new FixationInput(0, 0, 0, FixationConfidence.High));
    slidingDetector.Add(new FixationInput(10, 100, 100, FixationConfidence.High));
    slidingDetector.Add(new FixationInput(60, 100, 100, FixationConfidence.High));
    slidingDetector.Add(new FixationInput(110, 100, 100, FixationConfidence.High));
    Check(slidingDetector.Complete() is Fixation sliding && sliding.StartTicks == 10,
        "I-DT slides past an unstable candidate to find a later fixation");
    slidingDetector.Add(new FixationInput(200, 1, 1, FixationConfidence.High));
    Expect<ArgumentException>(() => slidingDetector.Add(new FixationInput(199, 1, 1, FixationConfidence.High)),
        "I-DT rejects out-of-order input");
    Expect<ArgumentException>(() => slidingDetector.Add(new FixationInput(201, double.NaN, 1, FixationConfidence.High)),
        "I-DT rejects non-finite coordinates");

    if (args.Length > 0)
    {
        if (args.Length != 2 || args[0] != "--fixation-recording")
            throw new ArgumentException("Expected --fixation-recording <JSONL file>.");
        FixationDetector? recordedDetector = null;
        long frequency = 0, previousEnd = -1, sampleCount = 0;
        int fixationCount = 0;
        void CheckRecordedFixation(Fixation? value)
        {
            if (value is not Fixation fixation) return;
            if (fixation.StartTicks <= previousEnd || fixation.EndTicks - fixation.StartTicks < frequency / 10.0 ||
                fixation.DispersionPixels > 40 || fixation.SampleCount < 2)
                throw new InvalidDataException("A recorded fixation violates detector invariants.");
            previousEnd = fixation.EndTicks;
            fixationCount++;
        }
        foreach (string line in File.ReadLines(args[1]))
        {
            using JsonDocument document = JsonDocument.Parse(line);
            JsonElement entry = document.RootElement;
            string kind = entry.GetProperty("kind").GetString() ?? throw new InvalidDataException("Missing entry kind.");
            if (kind == "session")
            {
                if (recordedDetector != null) throw new InvalidDataException("Duplicate session header.");
                frequency = entry.GetProperty("stopwatchFrequency").GetInt64();
                recordedDetector = new FixationDetector(frequency);
            }
            else if (kind == "sample")
            {
                if (recordedDetector == null) throw new InvalidDataException("Sample before session header.");
                string confidence = entry.GetProperty("gazeConfidence").GetString() ?? "";
                if (!Enum.TryParse(confidence, out FixationConfidence parsedConfidence) || !Enum.IsDefined(parsedConfidence))
                    throw new InvalidDataException("Unknown gaze confidence.");
                CheckRecordedFixation(recordedDetector.Add(new FixationInput(
                    entry.GetProperty("localReceiptTicks").GetInt64(),
                    entry.GetProperty("gazeX").GetDouble(),
                    entry.GetProperty("gazeY").GetDouble(), parsedConfidence)));
                sampleCount++;
            }
        }
        if (recordedDetector == null) throw new InvalidDataException("Missing session header.");
        CheckRecordedFixation(recordedDetector.Complete());
        Check(sampleCount > 0 && fixationCount > 0,
            $"recorded gaze produces valid fixation intervals ({sampleCount} samples, {fixationCount} fixations)");
    }

    Check(FilenameFormats.Timestamp(new DateTime(2025, 2, 3, 4, 5, 6)) == "2025_02_03_04_05_06",
        "timestamp filenames use the requested invariant format");
    string recordingDirectory = Path.Combine(directory, "recordings");
    var recordingMetadata = new GazeRecordingMetadata(
        "session", 1, "test-session", DateTimeOffset.UtcNow, Stopwatch.Frequency,
        Stopwatch.GetTimestamp(), "ReceivingTrackingData", new Rectangle(0, 0, 1920, 1080),
        AppSettings.CreateDefault(), null);
    await RecordingSessionTests.Run(Path.Combine(directory, "session-tests"), recordingMetadata);
    GazeRecorder recorder = await GazeRecorder.StartAsync(recordingDirectory, recordingMetadata);
    for (int i = 1; i <= 3; i++)
    {
        var sample = new GazeSample(
            "sample", i, Stopwatch.GetTimestamp(), i / 60.0, i / 60.0, i * 10, i * 20,
            i * 10 + 1, i * 20 + 1, "High",
            new GazeHeadPoseSample("Medium", 7, 1, 2, 3, [1, 0, 0, 0, 1, 0, 0, 0, 1]));
        Check(recorder.TryRecordSample(sample), $"queue gaze sample {i}");
    }
    Check(recorder.TryRecordStatus(new GazeStatusSample("status", 4, Stopwatch.GetTimestamp(), "NotReceivingTrackingData")),
        "queue tracking status change");
    await recorder.StopAsync();
    string recordingPath = recorder.CurrentPath ?? throw new Exception("Recorder has no output path.");
    string[] recordingLines = await File.ReadAllLinesAsync(recordingPath);
    using (JsonDocument header = JsonDocument.Parse(recordingLines[0]))
    using (JsonDocument firstSample = JsonDocument.Parse(recordingLines[1]))
    using (JsonDocument summary = JsonDocument.Parse(recordingLines[^1]))
    {
        Check(recorder.IsFinalized && !recordingPath.EndsWith(".partial", StringComparison.Ordinal) &&
              recordingLines.Length == 6 && header.RootElement.GetProperty("kind").GetString() == "session" &&
              firstSample.RootElement.GetProperty("sequence").GetInt64() == 1 &&
              recordingLines[4].Contains("NotReceivingTrackingData", StringComparison.Ordinal) &&
              summary.RootElement.GetProperty("samplesWritten").GetInt64() == 3 &&
              summary.RootElement.GetProperty("statusChangesWritten").GetInt64() == 1,
            "gaze recorder writes ordered JSONL metadata, samples, status changes, and a drained summary");
    }
    Check(Regex.IsMatch(Path.GetFileName(recordingPath),
            @"^\d{4}_\d{2}_\d{2}_\d{2}_\d{2}_\d{2}(?:_\d{3})?\.jsonl$"),
        "gaze recordings use timestamped filenames");
    GazeRecorder secondRecorder = await GazeRecorder.StartAsync(recordingDirectory, recordingMetadata);
    await secondRecorder.StopAsync();
    Check(!string.Equals(recordingPath, secondRecorder.CurrentPath, StringComparison.OrdinalIgnoreCase),
        "same-time recordings never overwrite an existing file");
    string fileAsDirectory = Path.Combine(directory, "not-a-directory");
    File.WriteAllText(fileAsDirectory, "occupied");
    try
    {
        await GazeRecorder.StartAsync(fileAsDirectory, recordingMetadata);
        throw new Exception("Expected recording startup to report an invalid directory.");
    }
    catch (IOException)
    {
        Check(true, "recording startup reports directory errors");
    }
    var replayCalibration = new CalibrationModel
    {
        ScreenDevice = "test", ScreenBounds = new Rectangle(0, 0, 1000, 1000),
        VirtualScreenBounds = new Rectangle(0, 0, 1000, 1000),
        OffsetX = [200, 0, 0, 0, 0, 0], OffsetY = [0, 0, 0, 0, 0, 0]
    };
    var replayMetadata = recordingMetadata with { SessionId = "replay-test", Calibration = replayCalibration };
    GazeRecorder replayRecorder = await GazeRecorder.StartAsync(recordingDirectory, replayMetadata);
    long tickBase = Stopwatch.Frequency;
    var target = new GameNode("target", "Button", [290, 90, 20, 20], 0, true, false, null);
    var distractor = new GameNode("other", "Button", [90, 90, 20, 20], 0, true, false, null);
    var replaySnapshot = new GameSnapshot("test", new GameWindow(0, 0, 1000, 1000, 1), [target, distractor]);
    var third = new GameNode("third", "Button", [490, 90, 20, 20], 0, true, false, null);
    var selector = new CandidateSelection();
    var selectionSnapshot = replaySnapshot with { Nodes = [target, third, distractor] };
    var fixationA = new Fixation(100, 200, 100, 100, 0, 6);
    var fixationB = new Fixation(300, 400, 300, 100, 0, 6);
    selector.Update(selectionSnapshot, fixationA);
    Check(selector.Current is { Node.Id: "other", Position: 1, Count: 3, Manual: false },
        "selection starts with the nearest enabled target");
    selector.Rotate(1);
    Check(selector.Current is { Node.Id: "target", Position: 2, Count: 3, Manual: true },
        "wheel advances and freezes the spatial order");
    selector.Update(selectionSnapshot, fixationA with { CenterX = 500, EndTicks = 250 });
    Check(selector.Current is { Node.Id: "target", Position: 2, Count: 3, Manual: true },
        "changes within the same fixation do not change manual selection");
    selector.Rotate(1);
    Check(selector.Current is { Node.Id: "third", Position: 3, Count: 3 },
        "all candidates are reachable in the frozen order");
    selector.Rotate(1);
    Check(selector.Current is { Node.Id: "third", Position: 3 }, "wheel stops at the right edge");
    selector.Rotate(-1);
    Check(selector.Current is { Node.Id: "target", Position: 2 }, "wheel left moves to the left neighbour");
    selector.Rotate(1);
    selector.Update(selectionSnapshot, fixationA with { StartTicks = 260, EndTicks = 290 });
    Check(selector.Current is { Node.Id: "third", Manual: true },
        "a new fixation on the original gaze target does not unlock selection");
    selector.Update(selectionSnapshot, fixationB);
    Check(selector.Current is { Node.Id: "target", Position: 2, Manual: false },
        "a new fixation on another target returns to automatic selection");
    selector.Rotate(-1);
    Check(selector.Current is { Node.Id: "other", Position: 1 }, "wheel chooses the spatially left target");
    selector.Rotate(-1);
    Check(selector.Current is { Node.Id: "other", Position: 1 }, "wheel stops at the left edge");
    selector.Reset();
    selector.Update(selectionSnapshot, fixationB);
    selector.Rotate(1);
    string chosenId = selector.Current!.Node.Id;
    var movedSnapshot = selectionSnapshot with
    {
        Nodes = selectionSnapshot.Nodes.Select(n => n.Id == chosenId
            ? n with { Rect = [700, 700, 20, 20] } : n).ToArray()
    };
    selector.Update(movedSnapshot, fixationB);
    Check(selector.Current is { Manual: true } && selector.Current.Node.Rect[0] == 700,
        "frozen selection uses the latest rectangle");
    selector.Update(movedSnapshot with
    {
        Nodes = movedSnapshot.Nodes.Select(n => n.Id == chosenId ? n with { Enabled = false } : n).ToArray()
    }, fixationB);
    Check(selector.Current is { Node.Id: "target", Position: 2, Manual: false },
        "disabling the chosen target resets to an available gaze target");
    selector.Update(selectionSnapshot with { Nodes = [distractor, distractor, target] }, fixationA);
    Check(selector.Current is { Node.Id: "target", Count: 1 }, "ambiguous duplicate IDs are not selectable");
    selector.Update(selectionSnapshot with { Screen = "other" }, fixationB);
    Check(selector.Current is { Node.Id: "target", Manual: false }, "screen changes reset selection");
    selector.Update(selectionSnapshot, null);
    Check(selector.Current == null, "selection clears without a usable fixation");
    GameNode tieA = distractor with { Id = "a" };
    GameNode tieB = distractor with { Id = "b" };
    selector.Update(selectionSnapshot with { Nodes = [tieB, tieA] }, fixationA);
    Check(selector.Current is { Node.Id: "a" }, "equal-distance candidates use ordinal ID order");
    var leftHand = distractor with { Id = "left-hand", Class = "NCardHolderHitbox" };
    var rightHand = third with { Id = "right-hand", Class = "NCardHolderHitbox" };
    var middleHand = target with { Id = "middle-hand", Class = "NCardHolderHitbox" };
    var combatSnapshot = selectionSnapshot with { Screen = "NCombatRoom", Nodes = [leftHand, target, rightHand, middleHand] };
    selector.Update(combatSnapshot, fixationB);
    Check(selector.Current is { Node.Id: "middle-hand", Count: 3 },
        "combat hand-card wheel group excludes interleaved other controls");
    selector.Rotate(-1);
    Check(selector.Current is { Node.Id: "left-hand", Position: 1 },
        "turning left from a hand card chooses the next hand card");
    selector.Rotate(-1);
    Check(selector.Current is { Node.Id: "left-hand" }, "hand-card wheel stops at the edge");
    selector.Reset();
    var aim = new GameAim("card-play-1", "AnyEnemy", [target, third]);
    var aimingSnapshot = selectionSnapshot with { Aim = aim };
    GameBridge.Validate(aimingSnapshot);
    var gazeSelection = new GameGazeSelection(1000);
    gazeSelection.Update(selectionSnapshot, 1000);
    gazeSelection.AddGaze(new PointF(100, 100), FixationConfidence.High, 1100);
    gazeSelection.AddGaze(new PointF(100, 100), FixationConfidence.High, 1150);
    gazeSelection.AddGaze(new PointF(100, 100), FixationConfidence.High, 1200);
    gazeSelection.Update(selectionSnapshot, 1200);
    Check(gazeSelection.Current is { Node.Id: "other" } && gazeSelection.LastGazeTicks == 1200,
        "game gaze selection uses a stable fresh fixation");
    gazeSelection.Update(aimingSnapshot, 1200);
    Check(gazeSelection.Current is { Node.Id: "target" } && gazeSelection.LastGazeTicks == 1200 &&
          ReferenceEquals(gazeSelection.Snapshot, aimingSnapshot),
        "entering card aim keeps the fixation and uses the new target snapshot");
    gazeSelection.Update(aimingSnapshot with { Aim = aim with { TargetType = "AnyAlly" } }, 1200);
    Check(gazeSelection.Current == null, "unsupported aiming disables game target selection");
    gazeSelection.Update(aimingSnapshot, 1200);
    gazeSelection.Update(aimingSnapshot, 1400);
    Check(gazeSelection.Current != null, "game gaze is fresh at the 200 ms boundary");
    gazeSelection.Update(aimingSnapshot, 1401);
    Check(gazeSelection.Current == null && gazeSelection.Snapshot == null && gazeSelection.LastGazeTicks == 0,
        "stale game gaze clears target selection");
    gazeSelection.AddGaze(new PointF(100, 100), FixationConfidence.Low, 1402);
    Check(gazeSelection.LastGazeTicks == 0 && gazeSelection.Current == null,
        "low-confidence game gaze cannot restore selection");
    gazeSelection.AddGaze(new PointF(100, 100), FixationConfidence.High, 1403);
    gazeSelection.Update(aimingSnapshot with { Screen = "other" }, 1403);
    Check(gazeSelection.Current == null && gazeSelection.LastGazeTicks == 0,
        "game screen change requires new gaze");
    gazeSelection.ClearContext();
    Check(gazeSelection.Screen == null, "losing the game context clears its screen");
    selector.Reset();
    selector.Update(aimingSnapshot with { Nodes = aim.Targets }, fixationA);
    Check(selector.Current is { Node.Id: "target", Count: 2 },
        "aiming ranks enemy targets without selecting the card or other controls");
    selector.Rotate(1);
    Check(selector.Current is { Node.Id: "third", Manual: true },
        "dial selection switches between aiming targets");
    var follower = new AimFollow();
    Rectangle[] aimScreens = [new Rectangle(0, 0, 1000, 1000)];
    SelectedCandidate enemy = selector.Current!;
    Check(follower.Plan(aimingSnapshot, enemy, false, aimScreens, out _) == AimMoveDecision.Inactive &&
          follower.Plan(selectionSnapshot, enemy, true, aimScreens, out _) == AimMoveDecision.Inactive &&
          follower.Plan(aimingSnapshot with { Aim = aim with { TargetType = "AnyAlly" } }, enemy, true, aimScreens, out _) == AimMoveDecision.Inactive,
        "cursor following requires an active supported aiming phase");
    Check(follower.Plan(aimingSnapshot, enemy, true, aimScreens, out Point aimPoint) == AimMoveDecision.Move &&
          aimPoint == new Point(500, 100), "aiming moves to the chosen enemy");
    follower.Moved(enemy.Node.Id, aimPoint);
    Check(follower.Plan(aimingSnapshot, enemy, true, aimScreens, out _) == AimMoveDecision.Unchanged,
        "unchanged enemy does not repeatedly move the cursor");
    selector.Rotate(-1);
    Check(follower.Plan(aimingSnapshot, selector.Current, true, aimScreens, out Point nextAimPoint) == AimMoveDecision.Move &&
          nextAimPoint == new Point(300, 100), "dial choice moves the cursor to another enemy");
    Check(follower.Plan(aimingSnapshot with { Aim = aim with { Targets = [third] } },
          selector.Current, true, aimScreens, out _) == AimMoveDecision.InvalidTarget,
        "removed or ambiguous enemies cannot move the cursor");
    follower.Plan(aimingSnapshot, null, false, aimScreens, out _);
    Check(follower.Plan(aimingSnapshot, enemy, true, aimScreens, out _) == AimMoveDecision.Move,
        "following restarts after focus or tracking is lost");
    var playZone = new GameNode("play-zone", "NCardPlayZone", [399, 299, 2, 2], 0, true, false, null);
    var zoneSelection = new SelectedCandidate(playZone, 1, 1, false);
    foreach (string type in new[] { "None", "Self", "AllEnemies", "RandomEnemy", "AllAllies" })
    {
        follower.Reset();
        var zoneSnapshot = selectionSnapshot with { Aim = new GameAim("card-play-2", type, [playZone]) };
        Check(follower.Plan(zoneSnapshot, zoneSelection, true, aimScreens, out Point zonePoint) == AimMoveDecision.Move &&
              zonePoint == new Point(400, 300),
            $"{type} card moves the cursor to its reported play zone");
    }
    Check(PlayZoneGeometry.TryGetPoint(10, 20, 1000, 800, 620, out float zoneX, out float zoneY) &&
          zoneX == 510 && zoneY == 320 && zoneY < 620,
        "play-zone point lies within the game's current threshold");
    Check(PlayZoneGeometry.TryGetPoint(10, 20, 1000, 800, 1000, out _, out zoneY) &&
          zoneY == 420, "play-zone point remains inside the viewport if the threshold exceeds it");
    Check(!PlayZoneGeometry.TryGetPoint(0, 0, 1000, 800, 1, out _, out _) &&
          !PlayZoneGeometry.TryGetPoint(0, 0, 1000, 800, float.NaN, out _, out _),
        "invalid or empty play zones do not produce a target");
    Expect<JsonException>(() => GameBridge.Validate(aimingSnapshot with
        { Aim = aim with { Targets = [target with { Rect = [1, 2, 0, 3] }] } }),
        "invalid aiming hitboxes are rejected");
    Rectangle[] displays = [new Rectangle(-1000, 0, 1000, 1000), new Rectangle(0, 0, 1000, 1000)];
    Check(CandidateClick.TryGetPoint(target, selectionSnapshot.Window, displays, out Point targetPoint) &&
          targetPoint == new Point(300, 100), "target click uses the selected rectangle's centre");
    var equivalentSnapshot = selectionSnapshot with { Nodes = [target with { Rect = [290.1, 90.1, 20, 20] }, third, distractor] };
    Check(CandidateClick.MatchesCurrent(selectionSnapshot, target, targetPoint, equivalentSnapshot, displays),
        "a fresh snapshot with the same actionable target and pixel does not reject the click");
    Check(!CandidateClick.MatchesCurrent(selectionSnapshot, target, targetPoint,
              equivalentSnapshot with { Nodes = [target with { Enabled = false }, third] }, displays) &&
          !CandidateClick.MatchesCurrent(selectionSnapshot, target, targetPoint,
              equivalentSnapshot with { Nodes = [target with { Rect = [310, 90, 20, 20] }] }, displays) &&
          !CandidateClick.MatchesCurrent(selectionSnapshot, target, targetPoint,
              equivalentSnapshot with { Screen = "other" }, displays) &&
          !CandidateClick.MatchesCurrent(selectionSnapshot, target, targetPoint,
              equivalentSnapshot with { Aim = aim }, displays) &&
          !CandidateClick.MatchesCurrent(selectionSnapshot, target, targetPoint,
              equivalentSnapshot with { Nodes = [target, target] }, displays),
        "changed, disabled, ambiguous or different-phase targets cannot pass fresh-snapshot validation");
    Check(!CandidateClick.TryGetPoint(target with { Enabled = false }, selectionSnapshot.Window, displays, out _) &&
          !CandidateClick.TryGetPoint(target with { Rect = [1500, 90, 20, 20] }, selectionSnapshot.Window, displays, out _) &&
          !CandidateClick.TryGetPoint(target with { Rect = [0.2, 0.2, 0.1, 0.1] }, selectionSnapshot.Window, displays, out _) &&
          !CandidateClick.TryGetPoint(target, selectionSnapshot.Window, [new Rectangle(500, 500, 100, 100)], out _),
        "target click rejects disabled targets and centres outside a screen, game window or rectangle");
    var negativeNode = target with { Rect = [-310, 90, 20, 20] };
    Check(CandidateClick.TryGetPoint(negativeNode, new GameWindow(-1000, 0, 1000, 1000, 1), displays, out Point negativePoint) &&
          negativePoint == new Point(-300, 100), "target click supports displays with negative coordinates");
    var handCard = new GameNode("hand-1", "NCardHolderHitbox", [100, 900, 200, 300], 0, true, false, null);
    var handSnapshot = new GameSnapshot("NCombatRoom", selectionSnapshot.Window, [handCard]);
    Check(!CandidateClick.TryGetPoint(handCard, handSnapshot.Window, displays, out _) &&
          CandidateClick.TryGetPoint(handCard, handSnapshot, displays, out Point handPoint) &&
          handPoint == new Point(200, 950),
        "partially off-screen combat card uses the centre of its visible area");
    var coveringCard = handCard with { Id = "hand-2", Rect = [220, 850, 100, 250] };
    Check(CandidateClick.TryGetPoint(handCard, handSnapshot with { Nodes = [handCard, coveringCard] },
              displays, out handPoint) && handPoint == new Point(160, 950),
        "combat card click avoids the neighbouring card's bounding box");
    coveringCard = coveringCard with { Rect = [50, 850, 300, 200], Enabled = false };
    Check(!CandidateClick.TryGetPoint(handCard, handSnapshot with { Nodes = [handCard, coveringCard] }, displays, out _) &&
          !CandidateClick.TryGetPoint(handCard, handSnapshot with { Screen = "NDeckViewScreen" }, displays, out _) &&
          !CandidateClick.TryGetPoint(handCard, handSnapshot, [new Rectangle(500, 500, 100, 100)], out _),
        "covered or invisible cards are not clicked and non-combat targets retain their centre");
    var leftCard = handCard with { Rect = [-400, 900, 200, 300] };
    var leftSnapshot = handSnapshot with
    {
        Window = new GameWindow(-1000, 0, 1000, 1000, 1), Nodes = [leftCard]
    };
    Check(CandidateClick.TryGetPoint(leftCard, leftSnapshot, displays, out handPoint) &&
          handPoint == new Point(-300, 950), "clipped combat cards work on a negative-coordinate display");
    replayRecorder.RecordGameClick(new RecordedGameClick("gameClick", tickBase + Stopwatch.Frequency / 2,
        new GameClick("test", "left", [300, 100], "target")));
    replayRecorder.RecordGameClick(new RecordedGameClick("gameClick", tickBase + 15 * Stopwatch.Frequency / 100,
        new GameClick("test", "left", [300, 100], "target")));
    replayRecorder.RecordGameSnapshot(new RecordedGameSnapshot("gameSnapshot", tickBase, replaySnapshot));
    for (int i = 0; i <= 10; i++)
        replayRecorder.RecordSample(new GazeSample("sample", i + 1, tickBase + i * Stopwatch.Frequency / 100,
            i / 100.0, i / 100.0, 100, 100, 100, 100, "High",
            new GazeHeadPoseSample("High", 1, 0, 0, 0, null)));
    await replayRecorder.StopAsync();
    IReadOnlyList<ReplayRow> replayRows = ReplayEngine.Evaluate(replayRecorder.CurrentPath!);
    Check(replayRows.Count == 6 &&
          replayRows.All(row => row.Evaluated == (row.HorizonMs == 0 ? 2 : 1)) &&
          replayRows.Where(row => row.Baseline == "raw").All(row => row.Top1Hits == 0) &&
          replayRows.Where(row => row.Baseline == "calibrated").All(row => row.Top1Hits == row.Evaluated) &&
          replayRows.Where(row => row.HorizonMs == 300).All(row => row.NoSnapshot == 1) &&
          replayRows.Where(row => row.HorizonMs == 150).All(row => row.NoFixation == 1),
        "replay sorts concurrent records, avoids future data, and compares raw and calibrated predictions");
    var driftMetadata = replayMetadata with
    {
        StopwatchFrequency = 1000,
        Calibration = new CalibrationModel
        {
            ScreenDevice = "test", ScreenBounds = new Rectangle(0, 0, 1000, 1000),
            VirtualScreenBounds = new Rectangle(0, 0, 1000, 1000),
            OffsetX = [0, 0, 0, 0, 0, 0], OffsetY = [0, 0, 0, 0, 0, 0]
        }
    };
    var driftSamples = Enumerable.Range(0, 21).Select(i => new GazeSample(
        "sample", i, i * 50, 0, 0, 100, 100, 100, 100, "High",
        new GazeHeadPoseSample("High", 1, 0, 0, 0, [1, 0, 0, 0, 1, 0, 0, 0, 1]))).ToList();
    var driftSnapshots = new List<RecordedGameSnapshot>
    {
        new("gameSnapshot", 0, replaySnapshot),
        new("gameSnapshot", 400, replaySnapshot),
        new("gameSnapshot", 800, replaySnapshot)
    };
    var driftClicks = new List<RecordedGameClick>
    {
        new("gameClick", 150, new GameClick("test", "left", [300, 100], "target", false)),
        new("gameClick", 500, new GameClick("test", "left", [300, 100], "target", false)),
        new("gameClick", 900, new GameClick("test", "left", [300, 100], "target", false))
    };
    var singleRows = DriftReplay.Evaluate(driftMetadata, "synthetic", driftSamples, driftSnapshots, [driftClicks[0]]);
    Check(singleRows.Where(row => row.Variant != "SilentAlign").All(row => row.TrainingUpdates == 0),
        "current click is not used to predict itself");
    var driftRows = DriftReplay.Evaluate(driftMetadata, "synthetic", driftSamples, driftSnapshots, driftClicks);
    Check(driftRows.Count == 36 && driftRows.Where(row => row.HorizonMs == 0).All(row => row.Evaluated == 3) &&
          driftRows.Single(row => row.HorizonMs == 0 && row.Variant == "DriftCompass").TrainingUpdates == 2 &&
          driftRows.Single(row => row.HorizonMs == 0 && row.Variant == "HeadCompass").TrainingUpdates == 2 &&
          driftRows.Single(row => row.HorizonMs == 0 && row.Variant == "RawDriftCompass").TrainingUpdates == 2,
        "all drift variants have the same eligible clicks and train only on earlier events");
    var pairedMetadata = driftMetadata with { Calibration = replayCalibration };
    var pairedRows = DriftReplay.Evaluate(pairedMetadata, "synthetic", driftSamples, driftSnapshots, driftClicks);
    var rawPaired = pairedRows.Single(row => row.HorizonMs == 0 && row.Variant == "RawGaze");
    var calibratedPaired = pairedRows.Single(row => row.HorizonMs == 0 && row.Variant == "SteadyStart");
    Check(rawPaired.Evaluated == 3 && rawPaired.Top1Hits == 0 &&
          calibratedPaired.Evaluated == 3 && calibratedPaired.Top1Hits == 3 &&
          calibratedPaired.Top1BothHits == 0 && calibratedPaired.Top1VariantOnly == 3 &&
          calibratedPaired.Top1RawOnly == 0,
        "raw and calibrated predictions use the same clicks and paired outcomes");
    var rawAdaptive = pairedRows.Single(row => row.HorizonMs == 0 && row.Variant == "RawGazeMap");
    var calibratedAdaptive = pairedRows.Single(row => row.HorizonMs == 0 && row.Variant == "GazeMap");
    Check(rawAdaptive.TrainingUpdates == 2 && rawAdaptive.Top1Hits == 2 &&
          rawAdaptive.Top1VariantOnly == 2 && calibratedAdaptive.Top1Hits == 3,
        "raw-based drift trains on raw fixations and only corrects later predictions");
    var otherClicks = driftClicks.Select(click => click with
    {
        Click = click.Click with { NodeId = "other", Cursor = [100, 100] }
    }).ToList();
    var rawWins = DriftReplay.Evaluate(pairedMetadata, "synthetic", driftSamples, driftSnapshots, otherClicks)
        .Single(row => row.HorizonMs == 0 && row.Variant == "SteadyStart");
    var bothWin = DriftReplay.Evaluate(driftMetadata, "synthetic", driftSamples, driftSnapshots, otherClicks)
        .Single(row => row.HorizonMs == 0 && row.Variant == "SteadyStart");
    Check(rawWins.Top1RawOnly == 3 && rawWins.Top1VariantOnly == 0 &&
          bothWin.Top1BothHits == 3 && bothWin.Top1RawOnly == 0 && bothWin.Top1VariantOnly == 0,
        "paired outcomes distinguish raw-only hits from hits shared by both predictions");
    var compressingCalibration = new CalibrationModel
    {
        ScreenDevice = "test", ScreenBounds = new Rectangle(0, 0, 1000, 1000),
        VirtualScreenBounds = new Rectangle(0, 0, 1000, 1000),
        OffsetX = [0, -500, 0, 0, 0, 0], OffsetY = [0, 0, 0, 0, 0, 0]
    };
    var unstableRaw = driftSamples.Take(3).Select((sample, index) => sample with
    {
        GazeX = index == 1 ? 200 : 100
    }).ToList();
    var missingRawRows = DriftReplay.Evaluate(driftMetadata with { Calibration = compressingCalibration },
        "synthetic", unstableRaw, driftSnapshots, [driftClicks[0]]);
    Check(missingRawRows.Where(row => row.HorizonMs == 0).All(row => row.Evaluated == 0 &&
          row.NoFixation == 0 && row.NoRawFixation == 1),
        "all variants exclude a click when only the calibrated fixation is available");
    var expandingCalibration = new CalibrationModel
    {
        ScreenDevice = "test", ScreenBounds = new Rectangle(0, 0, 1000, 1000),
        VirtualScreenBounds = new Rectangle(0, 0, 1000, 1000),
        OffsetX = [500, 500, 0, 0, 0, 0], OffsetY = [0, 0, 0, 0, 0, 0]
    };
    var unstableCalibrated = driftSamples.Take(3).Select((sample, index) => sample with
    {
        GazeX = 400 + index * 15
    }).ToList();
    var missingCalibratedRows = DriftReplay.Evaluate(driftMetadata with { Calibration = expandingCalibration },
        "synthetic", unstableCalibrated, driftSnapshots, [driftClicks[0]]);
    Check(missingCalibratedRows.Where(row => row.HorizonMs == 0).All(row => row.Evaluated == 0 &&
          row.NoFixation == 1 && row.NoRawFixation == 0),
        "all variants exclude a click when only the raw fixation is available");
    var unsafeClicks = new List<RecordedGameClick>
    {
        driftClicks[0] with { Click = driftClicks[0].Click with { IsDrag = null } },
        driftClicks[1] with { Click = driftClicks[1].Click with { IsDrag = true } },
        driftClicks[2]
    };
    var unsafeRows = DriftReplay.Evaluate(driftMetadata, "synthetic", driftSamples, driftSnapshots, unsafeClicks);
    Check(unsafeRows.Where(row => row.HorizonMs == 0).All(row =>
              row.Evaluated == 1 && row.UnknownGestures == 1 && row.DragGestures == 1) &&
          unsafeRows.Where(row => row.Variant != "SilentAlign").All(row => row.TrainingUpdates == 0),
        "drag and unknown gestures never train or score click-based models");
    var closeClicks = new List<RecordedGameClick>
    {
        driftClicks[0], driftClicks[1] with { LocalReceiptTicks = 200 }
    };
    Check(DriftReplay.Evaluate(driftMetadata, "synthetic", driftSamples, driftSnapshots, closeClicks)
        .Where(row => (row.Variant == "DriftCompass" || row.Variant == "RawDriftCompass") && row.HorizonMs == 150)
        .All(row => row.TrainingUpdates == 0),
        "clicks later than the prediction cutoff cannot train the model");
    var silentSamples = driftSamples.Select(sample => sample with
    {
        GazeX = sample.LocalReceiptTicks >= 200 && sample.LocalReceiptTicks < 400 ? 300 : 100
    }).ToList();
    var silentClicks = new List<RecordedGameClick>
    {
        driftClicks[0], driftClicks[1] with { LocalReceiptTicks = 250 },
        driftClicks[2] with { LocalReceiptTicks = 450 }
    };
    var silentRows = DriftReplay.Evaluate(driftMetadata, "synthetic", silentSamples, driftSnapshots, silentClicks);
    Check(silentRows.Single(row => row.Variant == "SilentAlign" && row.HorizonMs == 0).TrainingUpdates == 2 &&
          silentRows.Single(row => row.Variant == "RawSilentAlign" && row.HorizonMs == 0).TrainingUpdates == 2 &&
          DriftReplay.Evaluate(driftMetadata, "synthetic", silentSamples, driftSnapshots, [silentClicks[0]])
              .Single(row => row.Variant == "SilentAlign" && row.HorizonMs == 0).TrainingUpdates == 0,
        "silent alignment trains once per completed fixation and not on an ongoing fixation");
    var shiftedSilent = DriftReplay.Evaluate(pairedMetadata, "synthetic", silentSamples, driftSnapshots, silentClicks);
    Check(shiftedSilent.Single(row => row.Variant == "SilentAlign" && row.HorizonMs == 0).TrainingUpdates == 1 &&
          shiftedSilent.Single(row => row.Variant == "RawSilentAlign" && row.HorizonMs == 0).TrainingUpdates == 2,
        "raw silent alignment uses raw rather than calibrated completed fixations");
    var noHeadSamples = driftSamples.Select(sample => sample with
    {
        HeadPose = sample.HeadPose with { Confidence = "Low" }
    }).ToList();
    var noHeadRows = DriftReplay.Evaluate(driftMetadata, "synthetic", noHeadSamples, driftSnapshots, driftClicks);
    Check(noHeadRows.Single(row => row.Variant == "HeadCompass" && row.HorizonMs == 0).TrainingUpdates == 0 &&
          noHeadRows.Single(row => row.Variant == "RawHeadCompass" && row.HorizonMs == 0).TrainingUpdates == 0 &&
          noHeadRows.Where(row => row.HorizonMs == 0).All(row => row.Evaluated == 3 && row.MissingHead == 3),
        "missing head poses do not change the shared evaluation denominator");
    GazeRecorder driftRecorder = await GazeRecorder.StartAsync(recordingDirectory,
        driftMetadata with { SelectedDriftVariant = DriftVariant.GazeMap });
    foreach (var sample in driftSamples) driftRecorder.RecordSample(sample);
    foreach (var item in driftClicks) driftRecorder.RecordGameClick(item);
    foreach (var item in driftSnapshots) driftRecorder.RecordGameSnapshot(item);
    await driftRecorder.StopAsync();
    var fileDriftRows = ReplayEngine.EvaluateDrift(driftRecorder.CurrentPath!);
    Check(fileDriftRows.Count == 36 && fileDriftRows.All(row => row.SelectedVariant == "GazeMap") &&
          fileDriftRows.Single(row => row.Variant == "DriftCompass" && row.HorizonMs == 0).TrainingUpdates == 2,
        "drift replay reads recorded selection and gesture flags from sorted JSONL");
    using (var driftCsv = new StringWriter())
    {
        DriftReplay.WriteCsv(driftCsv, fileDriftRows);
        Check(driftCsv.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).Length == 37 &&
              driftCsv.ToString().Contains("training_updates,unknown_gestures,drag_gestures", StringComparison.Ordinal),
            "drift CSV includes variants and exclusions");
    }
    using (var csv = new StringWriter())
    {
        ReplayEngine.WriteCsv(csv, replayRows);
        string[] lines = csv.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Check(lines.Length == 7 && lines[0].StartsWith("session_id,input_file,horizon_ms,baseline,", StringComparison.Ordinal) &&
              lines[1].Contains(",300,raw,2,1,0,0,1,1,", StringComparison.Ordinal),
            "replay CSV reports per-horizon counts and rates");
    }
    string[] alteredLines = await File.ReadAllLinesAsync(replayRecorder.CurrentPath!);
    JsonObject alteredSummary = JsonNode.Parse(alteredLines[^1])!.AsObject();
    alteredSummary["droppedEntries"] = 1;
    alteredLines[^1] = alteredSummary.ToJsonString();
    string damagedSession = Path.Combine(directory, "dropped.jsonl");
    File.WriteAllLines(damagedSession, alteredLines);
    Expect<InvalidDataException>(() => ReplayEngine.Evaluate(damagedSession),
        "replay rejects sessions with recorder data loss");
    alteredSummary["droppedEntries"] = 0;
    alteredLines[^1] = alteredSummary.ToJsonString();
    JsonObject uncalibratedHeader = JsonNode.Parse(alteredLines[0])!.AsObject();
    uncalibratedHeader["calibration"] = null;
    alteredLines[0] = uncalibratedHeader.ToJsonString();
    string uncalibratedSession = Path.Combine(directory, "uncalibrated.jsonl");
    File.WriteAllLines(uncalibratedSession, alteredLines);
    IReadOnlyList<ReplayRow> uncalibratedRows = ReplayEngine.Evaluate(uncalibratedSession);
    Check(uncalibratedRows.Where(row => row.Baseline == "calibrated")
          .All(row => row.Evaluated == 0 && row.NoCalibration == 2),
        "replay reports missing calibration rather than treating raw gaze as calibrated");
    var noGameRecording = await GazeRecorder.StartAsync(recordingDirectory, recordingMetadata);
    await noGameRecording.StopAsync();
    Expect<InvalidDataException>(() => ReplayEngine.Evaluate(noGameRecording.CurrentPath!),
        "replay rejects recordings without game data");
    using (var bridge = new GameBridge(0))
    using (var sender = new UdpClient())
    {
        GazeRecorder bridgeRecorder = await GazeRecorder.StartAsync(recordingDirectory, recordingMetadata);
        bridge.SnapshotReceived += bridgeRecorder.RecordGameSnapshot;
        bridge.ClickReceived += bridgeRecorder.RecordGameClick;
        async Task Send(string json)
        {
            byte[] data = Encoding.UTF8.GetBytes(json);
            await sender.SendAsync(data, new IPEndPoint(IPAddress.Loopback, bridge.Port));
        }

        await Send("""{"k":"ui","screen":"combat","win":{"x":-1920,"y":0,"w":1920,"h":1080,"scale":1.0},"nodes":[{"id":"card_3","cls":"Card","rect":[-1280,720,180,260],"z":12,"enabled":true,"hovered":false,"flags":{"playable":true}}]}""");
        await WaitFor(() => bridge.State.Snapshots == 1);
        GameBridgeState received = bridge.State;
        Check(received.Snapshot?.Nodes[0].Id == "card_3" && received.Snapshot.Window.X == -1920 &&
              received.Snapshot.Nodes[0].Rect[0] == -1280 &&
              received.Snapshot.Nodes[0].Flags?.GetProperty("playable").GetBoolean() == true &&
              received.LastSnapshotTicks > 0,
            "game bridge receives screen-coordinate snapshot over localhost");
        await Send("""{"k":"click","screen":"combat","btn":"left","cursor":[-1215,801],"node_id":"card_3"}""");
        await WaitFor(() => bridge.State.Clicks == 1);
        Check(bridge.State.LastClick?.NodeId == "card_3" && bridge.State.LastClickTicks > 0 &&
              bridge.State.Snapshot == received.Snapshot,
            "game bridge retains snapshot when receiving click");
        await Send("""{"k":"ui","screen":"combat","win":{"x":0,"y":0,"w":1920,"h":1080,"scale":1},"nodes":[{"id":"bad","cls":"Card","rect":[1,2],"z":0,"enabled":true,"hovered":false}]}""");
        await WaitFor(() => bridge.State.InvalidMessages == 1);
        Check(bridge.State.Snapshot == received.Snapshot && bridge.State.Error != null,
            "invalid snapshot is reported without replacing the last valid snapshot");
        await Send("""{"k":"click","screen":"combat","btn":"left","cursor":[1,2]}""");
        await WaitFor(() => bridge.State.Clicks == 2);
        Check(bridge.State.LastClick?.NodeId == null && bridge.State.Error == null,
            "game bridge accepts an unlabelled click and recovers after invalid input");

        var modSnapshot = new BridgeSnapshot("ui", "NCombatRoom", new BridgeWindow(-1920, 0, 1920, 1080, 1),
            [new BridgeNode("42", "NCardHolderHitbox", [-1200, 700, 180, 260], 2, true, true)],
            new BridgeAim("play-1", "AnyEnemy",
                [new BridgeNode("enemy-1", "NCreatureTarget", [-1000, 100, 100, 200], 2, true, false)]));
        await Send(JsonSerializer.Serialize(modSnapshot));
        await WaitFor(() => bridge.State.Snapshots == 2);
        await Send(JsonSerializer.Serialize(new BridgeClick("click", "NCombatRoom", "left", [-1100, 800], "42")));
        await WaitFor(() => bridge.State.Clicks == 3);
        Check(bridge.State.Snapshot?.Nodes[0].Id == bridge.State.LastClick?.NodeId &&
              bridge.State.Snapshot?.Nodes[0].Class == "NCardHolderHitbox" &&
              bridge.State.Snapshot?.Aim is { Id: "play-1", TargetType: "AnyEnemy", Targets.Length: 1 } &&
              bridge.State.Snapshot.Aim.Targets[0].Id == "enemy-1",
            "mod snapshots carry card aiming targets and remain compatible with click events");
        await WaitFor(() => bridgeRecorder.GameSnapshotsWritten == 2 && bridgeRecorder.GameClicksWritten == 3);
        bridge.SnapshotReceived -= bridgeRecorder.RecordGameSnapshot;
        bridge.ClickReceived -= bridgeRecorder.RecordGameClick;
        await bridgeRecorder.StopAsync();
        string[] bridgeLines = await File.ReadAllLinesAsync(bridgeRecorder.CurrentPath!);
        using JsonDocument bridgeSummary = JsonDocument.Parse(bridgeLines[^1]);
        Check(bridgeRecorder.GameSnapshotsWritten == 2 && bridgeRecorder.GameClicksWritten == 3 &&
              bridgeSummary.RootElement.GetProperty("gameSnapshotsWritten").GetInt64() == 2 &&
              bridgeSummary.RootElement.GetProperty("gameClicksWritten").GetInt64() == 3,
            "received UDP game events are persisted with final counts");
    }
    Check(ManualGazeCorrection.Multiplier(0.5, 200, 200, 100) == 1 &&
          ManualGazeCorrection.Multiplier(0, 200, 200, 100) == 2 &&
          ManualGazeCorrection.Multiplier(1, 200, 200, 100) == 2,
        "manual gain is 1.0 at centre and reaches its endpoint multiplier");
    double innerExpoIncrease = ManualGazeCorrection.Multiplier(0.75, 200, 200, 100) -
                               ManualGazeCorrection.Multiplier(0.5, 200, 200, 100);
    double outerExpoIncrease = ManualGazeCorrection.Multiplier(0.9, 200, 200, 100) -
                               ManualGazeCorrection.Multiplier(0.75, 200, 200, 100);
    Check(outerExpoIncrease > innerExpoIncrease &&
          ManualGazeCorrection.Multiplier(0.75, 200, 200, 100) <
          ManualGazeCorrection.Multiplier(0.75, 200, 200, 0),
        "expo makes gain increase more sharply toward the edge");
    Check(Math.Abs(ManualGazeCorrection.MapPosition(0, 200, 200, 0) + 0.5) < 1e-10 &&
          Math.Abs(ManualGazeCorrection.MapPosition(1, 200, 200, 0) - 1.5) < 1e-10 &&
          ManualGazeCorrection.MapPosition(0.5, 200, 200, 100) == 0.5,
        "gain maps around the fixed centre and permits positions beyond 0–100%");
    var manualSettings = original with
    {
        ManualXLeftGainPercent = 200, ManualXRightGainPercent = 125, ManualXExpo = 0,
        ManualYLeftGainPercent = 125, ManualYRightGainPercent = 200, ManualYExpo = 100
    };
    var manualScreen = new Rectangle(-1000, 100, 1001, 801);
    PointF mapped = ManualGazeCorrection.Correct(new PointF(-750, 300), manualScreen, manualSettings);
    Check(Math.Abs(mapped.X - -875) < 0.01 && Math.Abs(mapped.Y - 296.875) < 0.01,
        "manual correction maps each axis independently with screen origin");
    Check(ManualGazeCorrection.Correct(new PointF(-1000, 900), manualScreen, manualSettings) ==
          new PointF(-1000, 900),
        "manual gain clamps amplified output to the active screen");
    Check(ManualGazeCorrection.Correct(new PointF(10, 500), manualScreen, manualSettings) == new PointF(10, 500),
        "manual correction leaves other screens unchanged");
    var window = new CalibrationSampleWindow();
    for (int i = 0; i < 4; i++) window.Add(1000 + i * 10, new PointF(i, i * 2));
    Check(!window.TryAverage(1040, out _), "calibration requires five recent samples");
    window.Add(1040, new PointF(4, 8));
    Check(window.TryAverage(1040, out PointF average) && average == new PointF(2, 4),
        "calibration averages five fresh samples");
    Check(!window.TryAverage(1131, out _), "calibration rejects expired samples");
    window.Clear();
    for (int i = 0; i < 5; i++) window.Add(2000 + i, new PointF(10, 20));
    Check(window.TryAverage(2100, out _), "sample exactly 100 ms old is accepted");
    window.Clear();
    Check(!window.TryAverage(2100, out _), "clearing gaze samples prevents reuse");
    Rectangle bounds = new(-300, 100, 1600, 900);
    Rectangle virtualBounds = new(-300, 0, 3200, 1200);
    var points = new List<CalibrationSample>();
    for (int row = 0; row < 5; row++)
    for (int column = 0; column < 5; column++)
    {
        float x = bounds.Left + 100 + column * 350;
        float y = bounds.Top + 100 + row * 170;
        float u = (x - bounds.Left) / bounds.Width;
        float v = (y - bounds.Top) / bounds.Height;
        points.Add(new CalibrationSample(new PointF(x, y),
            new PointF(x + 10 + 20 * u * u + 8 * u * v, y - 5 + 15 * v * v)));
    }
    var calibration = CalibrationModel.Fit(points, "test-screen", bounds, virtualBounds);
    Check(calibration.RootMeanSquareError < 0.001, "quadratic regression fits both offset axes");
    PointF probe = new(450, 480);
    float probeU = (probe.X - bounds.Left) / bounds.Width;
    float probeV = (probe.Y - bounds.Top) / bounds.Height;
    PointF corrected = calibration.Correct(probe);
    Check(Math.Abs(corrected.X - (probe.X + 10 + 20 * probeU * probeU + 8 * probeU * probeV)) < 0.001 &&
          Math.Abs(corrected.Y - (probe.Y - 5 + 15 * probeV * probeV)) < 0.001,
        "regression corrects unseen gaze coordinates");
    Check(calibration.Correct(probe, 0, 0) == probe, "zero strengths disable both correction axes");
    var mixedCorrection = calibration.Correct(probe, 25, 50);
    Check(Math.Abs(mixedCorrection.X - (probe.X + (corrected.X - probe.X) * 0.25)) < 0.001 &&
          Math.Abs(mixedCorrection.Y - (probe.Y + (corrected.Y - probe.Y) * 0.5)) < 0.001,
        "independent axis strengths scale the predicted offsets");
    PointF edgeGaze = new(bounds.Right - 450, bounds.Bottom - 1);
    var edgeCalibration = new CalibrationModel
    {
        ScreenDevice = "test-screen", ScreenBounds = bounds, VirtualScreenBounds = virtualBounds,
        OffsetX = [800, 0, 0, 0, 0, 0], OffsetY = [50, 0, 0, 0, 0, 0]
    };
    PointF edgeCorrected = edgeCalibration.Correct(edgeGaze, 50, 0);
    Check(edgeCorrected.X == edgeGaze.X + 400 && edgeCorrected.Y == edgeGaze.Y,
        "strength scales offsets before clamping and zero preserves the other axis");
    Expect<ArgumentOutOfRangeException>(() => calibration.Correct(probe, -1, 100), "invalid offset strength rejected");
    Check(calibration.Correct(new PointF(2000, 500)) == new PointF(2000, 500),
        "calibration does not change gaze outside its screen");
    var invalidOutput = new CalibrationModel
    {
        ScreenDevice = "test-screen", ScreenBounds = bounds, VirtualScreenBounds = virtualBounds,
        OffsetX = [double.MaxValue, double.MaxValue, 0, 0, 0, 0], OffsetY = new double[6]
    };
    Expect<InvalidDataException>(() => invalidOutput.Correct(new PointF(bounds.Right - 100, 500)),
        "non-finite calibrated coordinates are rejected");
    Expect<InvalidDataException>(() => CalibrationModel.Fit(
        Enumerable.Repeat(points[0], 25).ToArray(), "test-screen", bounds, virtualBounds),
        "degenerate gaze grid rejected");
    string calibrationPath = Path.Combine(directory, "calibration.json");
    CalibrationStore.Save(calibrationPath, calibration);
    var loadedCalibration = CalibrationStore.Load(calibrationPath);
    Check(loadedCalibration.MatchesScreen("TEST-SCREEN", bounds, virtualBounds) &&
          !loadedCalibration.MatchesScreen("test-screen", bounds, new Rectangle(0, 0, 100, 100)) &&
          loadedCalibration.Correct(probe) == corrected,
        "calibration round-trip and display matching");
    File.Delete(calibrationPath);
    var freshness = new TrackingFreshness(-1);
    Check(!freshness.IsFresh(1000, 500) && !freshness.Observe(-1, 1000), "tracking freshness starts empty");
    Check(freshness.Observe(10, 1000) && freshness.LastSampleAt == 1000 &&
          freshness.IsFresh(1500, 500) && !freshness.IsFresh(1501, 500), "tracking freshness timeout boundary");
    Check(!freshness.Observe(10, 2000) && !freshness.IsFresh(2000, 500), "repeated sample does not refresh tracking");
    freshness.Invalidate();
    Check(!freshness.Observe(10, 2001) && !freshness.IsFresh(2001, 500), "lost sample cannot restore tracking");
    Check(freshness.Observe(11, 2002) && freshness.IsFresh(2002, 500), "new sample restores tracking");
    freshness.Reset();
    Check(!freshness.IsFresh(2002, 500) && freshness.Observe(11, 2003), "reconnect resets tracking timestamps");
    freshness.Reset();
    Check(freshness.Inspect(-1, false, false, 3000, 500).Status == TrackingSampleStatus.NotReceiving &&
          freshness.Inspect(-1, false, true, 3000, 500).Status == TrackingSampleStatus.Lost,
        "tracking monitor distinguishes missing reception and lost gaze");
    TrackingSampleResult initialSample = freshness.Inspect(1, true, true, 3000, 500);
    Check(initialSample.Status == TrackingSampleStatus.New && !initialSample.WasFresh &&
          freshness.Inspect(1, true, true, 3500, 500).Status == TrackingSampleStatus.Unchanged &&
          freshness.Inspect(1, true, true, 3501, 500).Status == TrackingSampleStatus.Stale,
        "tracking monitor distinguishes fresh, unchanged and stale samples");
    Check(freshness.Inspect(1, true, true, 3502, 500).Status == TrackingSampleStatus.Stale &&
          freshness.Inspect(2, true, true, 3503, 500) is { Status: TrackingSampleStatus.New, WasFresh: false } &&
          freshness.Inspect(3, true, true, 3504, 500) is { Status: TrackingSampleStatus.New, WasFresh: true },
        "tracking monitor requires a new sample after loss");
    int filterResets = 0, releaseAttempts = 0;
    bool releaseSucceeds = true;
    long recoveryNow = 1000;
    var cursorControl = new CursorControlState(() => filterResets++, () => { releaseAttempts++; return releaseSucceeds; }, () => recoveryNow);
    Check(!cursorControl.Enabled && !cursorControl.WaitingForResume, "cursor control starts paused");
    Check(cursorControl.TryEnable(false, false, false, false, false, true) == CursorEnableResult.Blocked &&
          cursorControl.TryEnable(true, true, false, false, false, true) == CursorEnableResult.Blocked &&
          cursorControl.TryEnable(true, false, true, false, false, true) == CursorEnableResult.Blocked &&
          cursorControl.TryEnable(true, false, false, true, false, true) == CursorEnableResult.Blocked &&
          cursorControl.TryEnable(true, false, false, false, true, true) == CursorEnableResult.Blocked &&
          cursorControl.TryEnable(true, false, false, false, false, false) == CursorEnableResult.NoFreshGaze &&
          !cursorControl.Enabled && filterResets == 0, "cursor safety gates reject unsafe activation");
    cursorControl.TryEnable(true, false, false, false, false, true);
    Check(cursorControl.Enabled && filterResets == 1, "enabling cursor control resets its filter");
    Check(cursorControl.StartRecovery() && !cursorControl.Enabled && cursorControl.WaitingForResume &&
          releaseAttempts == 1, "tracking loss pauses cursor and releases click before recovery");
    Check(cursorControl.TryEnable(true, false, false, false, false, true) == CursorEnableResult.Blocked,
        "cursor cannot be manually enabled while automatic recovery is waiting");
    Check(cursorControl.Resume(6000, 5000) && cursorControl.Enabled && !cursorControl.WaitingForResume,
        "fresh tracking resumes cursor within recovery window");
    recoveryNow = 7000;
    cursorControl.StartRecovery();
    Check(cursorControl.RecoveryExpired(12001, 5000) && !cursorControl.Resume(12001, 5000) &&
          !cursorControl.Enabled && !cursorControl.WaitingForResume, "expired recovery stays paused");
    cursorControl.TryEnable(true, false, false, false, false, true);
    releaseSucceeds = false;
    recoveryNow = 13000;
    Check(!cursorControl.StartRecovery() && !cursorControl.Enabled && !cursorControl.WaitingForResume,
        "failed mouse release prevents automatic recovery");
    releaseSucceeds = true;
    Check(cursorControl.Pause() && !cursorControl.Enabled, "pausing retries a failed mouse release");
    var recovery = new TrackingRecovery();
    Check(!recovery.Waiting && !recovery.CanResume(100, 5000), "recovery starts paused");
    recovery.Start(1000);
    recovery.Start(2000);
    Check(recovery.CanResume(6000, 5000), "recovery within window");
    Check(recovery.Expired(6001, 5000) && !recovery.CanResume(6001, 5000), "recovery expires without extending window");
    recovery.Cancel();
    Check(!recovery.Waiting && !recovery.CanResume(2000, 5000), "manual pause cancels recovery");
    bool clickAllowed = true;
    var events = new List<bool>();
    var errors = new List<string>();
    using (var click = new KeyboardClick(() => clickAllowed, errors.Add, down => { events.Add(down); return true; }))
    {
        Check(click.ProcessKey(true, false, false) && click.ProcessKey(true, false, false),
            "click key down and repeat intercepted");
        Check(events.SequenceEqual(new[] { true }), "held key sends only one mouse down");
        Check(click.ProcessKey(false, true, false) && events.SequenceEqual(new[] { true, false }),
            "key release sends mouse up");
        click.ProcessKey(true, false, false);
        Check(click.Release() && events.SequenceEqual(new[] { true, false, true, false }),
            "tracking loss releases drag");
        clickAllowed = false;
        Check(click.ProcessKey(false, true, false), "release after interrupted drag remains intercepted");
        Check(!click.ProcessKey(true, false, false) && !click.ProcessKey(false, true, false),
            "paused click key passes through");
        clickAllowed = true;
        Check(!click.ProcessKey(true, false, true) && !click.ProcessKey(false, true, true),
            "modified shortcut does not click");
        Check(events.Count == 4 && errors.Count == 0, "no unexpected mouse events");
    }
    bool mouseUpSucceeds = false;
    using (var click = new KeyboardClick(() => true, errors.Add, down => down || mouseUpSucceeds))
    {
        click.ProcessKey(true, false, false);
        Check(!click.Release(), "mouse release failure is reported");
        mouseUpSucceeds = true;
        Check(click.Release(), "failed mouse release remains retryable");
    }
    var targetClickEvents = new System.Collections.Concurrent.ConcurrentQueue<(bool Right, bool Down, long Ticks)>();
    using (var released = new ManualResetEventSlim())
    using (var click = new TimedMouseClick((right, down) =>
    {
        targetClickEvents.Enqueue((right, down, Stopwatch.GetTimestamp()));
        if (!down) released.Set();
        return true;
    }, errors.Add))
    {
        Check(click.TryStart(false, out _) && click.IsPressed &&
              !click.TryStart(true, out _), "target click holds the button and rejects overlapping clicks");
        Check(released.Wait(TimeSpan.FromSeconds(5)), "target mouse button is automatically released");
        var sent = targetClickEvents.ToArray();
        Check(sent.Length == 2 && !sent[0].Right && sent[0].Down && !sent[1].Right && !sent[1].Down &&
              (sent[1].Ticks - sent[0].Ticks) * 1000.0 / Stopwatch.Frequency >= TimedMouseClick.HoldMilliseconds,
            "target click holds left mouse down for at least 100 ms");
        targetClickEvents.Clear();
        Check(click.TryStart(true, out _) && click.Release(out _) && !click.IsPressed,
            "disabling clicks releases an in-progress right click");
        sent = targetClickEvents.ToArray();
        Check(sent.Length == 2 && sent[0].Right && sent[0].Down && sent[1].Right && !sent[1].Down,
            "early release uses the same button");
    }
    using (var click = new TimedMouseClick((_, down) => !down, errors.Add))
        Check(!click.TryStart(false, out string pressError) && !click.IsPressed &&
              pressError.Contains("press", StringComparison.Ordinal), "failed target press is reported");
    int releases = 0;
    using (var click = new TimedMouseClick((_, down) => down || ++releases == 2, errors.Add))
    {
        Check(click.TryStart(false, out _) && !click.Release(out string releaseError) &&
              releaseError.Contains("retry", StringComparison.Ordinal) && releases == 2 && !click.IsPressed,
            "failed target release is retried and reported");
    }
    bool canRelease = false;
    using (var click = new TimedMouseClick((_, down) => down || canRelease, errors.Add))
    {
        Check(click.TryStart(false, out _) && !click.Release(out string releaseError) && click.IsPressed &&
              releaseError.Contains("physical mouse", StringComparison.Ordinal),
            "an unreleased button remains tracked and reports the failure");
        canRelease = true;
        Check(click.Release(out _) && !click.IsPressed, "a failed target release can be retried");
    }
    targetClickEvents.Clear();
    var disposingClick = new TimedMouseClick((right, down) =>
    {
        targetClickEvents.Enqueue((right, down, Stopwatch.GetTimestamp()));
        return true;
    }, errors.Add);
    Check(disposingClick.TryStart(false, out _), "target press starts before disposal");
    disposingClick.Dispose();
    Check(targetClickEvents.Select(e => e.Down).SequenceEqual(new[] { true, false }),
        "disposing an active target click releases the mouse button");
    using (var click = new KeyboardClick(() => false, errors.Add))
    {
        click.Configure(true, Keys.F6);
        Check(click.IsInstalled, "Windows keyboard hook installs");
        click.Configure(false, Keys.F6);
        Check(!click.IsInstalled, "Windows keyboard hook uninstalls");
    }
    File.WriteAllText(profile, "{}");
    Expect<JsonException>(() => SettingsStore.Load(profile), "missing required fields");
    File.WriteAllText(profile, "{not json");
    Expect<JsonException>(() => SettingsStore.Load(profile), "malformed JSON");
    AppSettings? registered = null;
    foreach (Keys key in new[] { Keys.F6, Keys.F7, Keys.F8, Keys.F10, Keys.F11, Keys.F12 })
    {
        var candidate = original with { PauseKey = key };
        if (WindowsInput.RegisterPauseHotkey(IntPtr.Zero, 101, candidate))
        {
            registered = candidate;
            break;
        }
    }
    Check(registered != null, "register a shortcut");
    try
    {
        bool conflictRegistered = WindowsInput.RegisterPauseHotkey(IntPtr.Zero, 102, registered!);
        if (conflictRegistered) WindowsInput.UnregisterPauseHotkey(IntPtr.Zero, 102);
        Check(!conflictRegistered, "conflicting shortcut rejected");
    }
    finally
    {
        Check(WindowsInput.UnregisterPauseHotkey(IntPtr.Zero, 101), "release shortcut");
    }
    Exception? uiError = null;
    var uiThread = new Thread(() =>
    {
        try
        {
            TrackingUpdateTimerTests.Run();
            GameSelectionHotkeyWindowTests.Run();
            GameBridgeRuntimeTests.Run();
            using var form = new SettingsForm(AppSettings.CreateDefault(), _ => null);
            Check(form.BackColor == Color.FromArgb(30, 30, 30), "settings starts dark");
            Check(FindControl(form, "Theme") != null && FindControl(form, "Apply") != null &&
                  FindControl(form, "Save As...") != null && FindControl(form, "Load...") != null,
                "settings controls available");
            var kalman = (CheckBox)FindControl(form, "Enable Kalman filter")!;
            var adaptive = (CheckBox)FindControl(form, "Adjust Kalman noise to tracking confidence")!;
            var deadZone = (CheckBox)FindControl(form, "Enable velocity dead-zone")!;
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            NumericUpDown Field(string name) => (NumericUpDown)typeof(SettingsForm).GetField(name, flags)!.GetValue(form)!;
            Check(!Field("kalmanProcessNoise").Enabled && Field("adaptiveProcessHigh").Enabled,
                "adaptive settings select the active noise parameters");
            adaptive.Checked = false;
            Check(Field("kalmanProcessNoise").Enabled && !Field("adaptiveProcessHigh").Enabled,
                "fixed Kalman noise enabled when adaptive is off");
            kalman.Checked = false;
            deadZone.Checked = false;
            Check(Field("smoothing").Enabled && !adaptive.Enabled && !Field("deadZoneThreshold").Enabled,
                "disabled filters expose only applicable controls");
            Field("kalmanProcessNoise").Value = 0.22m;
            Field("deadZoneThreshold").Value = 0.75m;
            Field("overlayOpacity").Value = 65;
            Field("overlayBorder").Value = 6;
            Field("overlayRadius").Value = 20;
            var values = (AppSettings)typeof(SettingsForm).GetMethod("GetValues", flags)!.Invoke(form, null)!;
            Check(!values.UseKalman && !values.UseAdaptiveSmoothing && !values.UseVelocityDeadZone &&
                  values.KalmanProcessNoise == 0.22m && values.DeadZoneThreshold == 0.75m,
                "filter controls produce selected settings");
            Check(values.SelectionOpacityPercent == 65 && values.SelectionBorderWidth == 6 &&
                  values.SelectionCornerRadius == 20,
                "overlay settings controls produce selected appearance");
            var applyButton = (Button)FindControl(form, "Apply")!;
            form.Show();
            Application.DoEvents();
            var scrollLayout = form.Controls.OfType<FlowLayoutPanel>().Single(panel => panel.AutoScroll);
            Check(scrollLayout.VerticalScroll.Visible && applyButton.Parent != scrollLayout &&
                  applyButton.Parent!.Bottom <= form.ClientSize.Height,
                "filter settings scroll while apply remains visible");
            Check(applyButton.FlatStyle == FlatStyle.Flat &&
                  applyButton.FlatAppearance.BorderColor == Color.FromArgb(80, 80, 80),
                "dark button border");
            var themePicker = FindControlOfType<ComboBox>(form)!;
            Check(themePicker.DrawMode == DrawMode.OwnerDrawFixed && themePicker.FlatStyle == FlatStyle.Flat,
                "dark dropdown styling");
            IntPtr handle = form.Handle;
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 18985))
            {
                int titleBar = 0;
                Check(Dwm.GetWindowAttribute(handle, 20, out titleBar, sizeof(int)) == 0 && titleBar == 1,
                    "dark native title bar");
            }
            ThemeManager.Apply(form, AppTheme.Light);
            Check(form.BackColor == SystemColors.Control, "light theme applied");
            Check(themePicker.DrawMode == DrawMode.Normal && themePicker.FlatStyle == FlatStyle.Standard,
                "light dropdown styling restored");
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 18985))
            {
                int titleBar = 1;
                Check(Dwm.GetWindowAttribute(handle, 20, out titleBar, sizeof(int)) == 0 && titleBar == 0,
                    "light native title bar");
            }
            ThemeManager.Apply(form, AppTheme.Dark);
            Check(form.BackColor == Color.FromArgb(30, 30, 30), "dark theme applied");

            using (var bridgeController = GameBridgeController.CreateWindows(() => new GameBridge(0)))
            using (var hotkeyWindow = new GameSelectionHotkeyWindow(bridgeController.Selection))
            using (var runtime = new GameBridgeRuntime(bridgeController, hotkeyWindow, new WindowsGameBridgeOverlayFactory()))
            using (var selectionView = new GameBridgeView(bridgeController, runtime, hotkeyWindow))
            {
                var toggleListener = typeof(GameBridgeView).GetMethod("ToggleListener", flags)!;
                toggleListener.Invoke(selectionView, null);
                Check(bridgeController.ActiveBridge != null && selectionView.ListenerText == "Stop listening",
                    "WinForms listener action starts the shared controller");
                var selectionController = (GameBridgeSelectionController)typeof(GameBridgeView).GetField("selection", flags)!.GetValue(selectionView)!;
                var clickButton = (Button)typeof(GameBridgeView).GetField("clickToggle", flags)!.GetValue(selectionView)!;
                selectionController.ToggleClicks(IntPtr.Zero);
                Check(!selectionController.ClicksRequested && !clickButton.Enabled, "target clicks are opt-in");
                typeof(GameBridgeView).GetMethod("ToggleSelection", flags)!.Invoke(selectionView, null);
                typeof(GameBridgeView).GetMethod("ToggleClicks", flags)!.Invoke(selectionView, null);
                bridgeController.SetRecording(true);
                toggleListener.Invoke(selectionView, null);
                Check(!selectionController.ClicksRequested && !clickButton.Enabled,
                    "starting a passive recording disables target clicks");
                Check(bridgeController.ActiveBridge != null, "WinForms listener remains running during recording");
                Check(!selectionView.ClickAvailable, "target clicks cannot be enabled during a passive recording");
                bridgeController.SetRecording(false);
                Check(!selectionController.ClicksRequested && clickButton.Enabled,
                    "ending recording requires explicit re-enabling of target clicks");
                typeof(GameBridgeView).GetMethod("ToggleClicks", flags)!.Invoke(selectionView, null);
                typeof(GameBridgeView).GetMethod("ToggleSelection", flags)!.Invoke(selectionView, null);
                Check(!selectionController.ClicksRequested && !selectionController.SelectionRequested,
                    "stopping selection also disables target clicks");
                toggleListener.Invoke(selectionView, null);
                Check(bridgeController.ActiveBridge == null && selectionView.ListenerText == "Start listening",
                    "WinForms listener action stops the shared controller");
            }

            using (var bridgeController = GameBridgeController.CreateWindows(() => new GameBridge(0)))
            using (var hotkeyWindow = new GameSelectionHotkeyWindow(bridgeController.Selection))
            using (var runtime = new GameBridgeRuntime(bridgeController, hotkeyWindow, new WindowsGameBridgeOverlayFactory()))
            using (var gameView = new GameBridgeView(bridgeController, runtime, hotkeyWindow))
            using (var sender = new UdpClient())
            {
                bridgeController.Start();
                Check(gameView.ListenerText == "Stop listening" && gameView.OverlayAvailable &&
                      gameView.SelectionAvailable,
                    "game view responds to listener startup outside the control");
                bridgeController.ToggleOverlay();
                Check(gameView.OverlayText == "Hide test overlay",
                    "game view responds to overlay changes outside the control");
                var testBridge = bridgeController.ActiveBridge!;
                byte[] packet = Encoding.UTF8.GetBytes("""{"k":"ui","screen":"combat","win":{"x":0,"y":0,"w":1920,"h":1080,"scale":1},"nodes":[{"id":"card_3","cls":"Card","rect":[640,720,180,260],"z":12,"enabled":true,"hovered":false,"flags":{"playable":true}}]}""");
                sender.Send(packet, packet.Length, new IPEndPoint(IPAddress.Loopback, testBridge.Port));
                Check(SpinWait.SpinUntil(() => testBridge.State.Snapshots == 1, 3000),
                    "game bridge UI receives test snapshot");
                typeof(GameBridgeView).GetMethod("RefreshState", flags)!.Invoke(gameView, null);
                var list = FindControlOfType<ListView>(gameView)!;
                Check(!bridgeController.DiagnosticsVisible && list.Items.Count == 0,
                    "game bridge element list starts hidden and is not populated");
                bridgeController.SetDiagnosticsVisible(true);
                Check(list.Items.Count == 1 && list.Items[0].Text == "card_3" &&
                      list.Items[0].SubItems[6].Text.Contains("playable", StringComparison.Ordinal),
                    "game bridge UI displays received element and flags");
                var existingRow = list.Items[0];
                byte[] changed = Encoding.UTF8.GetBytes("""{"k":"ui","screen":"combat","win":{"x":0,"y":0,"w":1920,"h":1080,"scale":1},"nodes":[{"id":"card_3","cls":"Card","rect":[650,720,180,260],"z":12,"enabled":true,"hovered":false,"flags":{"playable":false}}]}""");
                sender.Send(changed, changed.Length, new IPEndPoint(IPAddress.Loopback, testBridge.Port));
                Check(SpinWait.SpinUntil(() => testBridge.State.Snapshots == 2, 3000),
                    "game bridge UI receives updated snapshot");
                typeof(GameBridgeController).GetField("nextDiagnosticsUpdate", flags)!.SetValue(bridgeController, 0L);
                typeof(GameBridgeView).GetMethod("RefreshState", flags)!.Invoke(gameView, null);
                Check(ReferenceEquals(existingRow, list.Items[0]) &&
                      list.Items[0].SubItems[2].Text.StartsWith("650", StringComparison.Ordinal) &&
                      list.Items[0].SubItems[6].Text.Contains("false", StringComparison.Ordinal),
                    "game bridge updates rows in place without rebuilding the list");
                int diagnosticChanges = 0;
                bridgeController.DiagnosticsChanged += (_, _) => diagnosticChanges++;
                bridgeController.Stop();
                Check(gameView.ListenerText == "Start listening" && !gameView.OverlayAvailable &&
                      !gameView.SelectionAvailable && !gameView.ClickAvailable &&
                      bridgeController.DiagnosticsSnapshot == null && list.Items.Count == 0 && diagnosticChanges == 1,
                    "external listener stop clears game controls and diagnostics");
                bridgeController.SetDiagnosticsVisible(false);
                Check(!bridgeController.DiagnosticsVisible && list.Items.Count == 0,
                    "game bridge element list can be hidden");
            }

            using (var bridgeController = GameBridgeController.CreateWindows(() => new GameBridge(0)))
            using (var hotkeyWindow = new GameSelectionHotkeyWindow(bridgeController.Selection))
            using (var runtime = new GameBridgeRuntime(bridgeController, hotkeyWindow, new WindowsGameBridgeOverlayFactory()))
            {
                bridgeController.Start();
                bridgeController.ToggleOverlay();
                GameBridge bridge = bridgeController.ActiveBridge!;
                int port = bridge.Port;
                var firstView = new GameBridgeView(bridgeController, runtime, hotkeyWindow);
                var gameSettings = AppSettings.CreateDefault() with { GameRotateLeftKey = Keys.F10 };
                firstView.SetSettings(gameSettings);
                int disposedViewChanges = 0;
                firstView.UiChanged += (_, _) => disposedViewChanges++;
                bridgeController.Selection.ToggleSelection(IntPtr.Zero);
                bridgeController.Selection.ToggleClicks(IntPtr.Zero);
                firstView.Dispose();
                int changesAfterDispose = disposedViewChanges;
                Check(ReferenceEquals(bridgeController.ActiveBridge, bridge) &&
                      !bridgeController.Selection.SelectionRequested && !bridgeController.Selection.ClicksRequested,
                    "disposing the game view stops selection without disposing the listener");
                bridgeController.SetRecording(true);
                Check(disposedViewChanges == changesAfterDispose,
                    "disposed game view no longer observes recording changes");
                using (var secondView = new GameBridgeView(bridgeController, runtime, hotkeyWindow))
                {
                    Check(secondView.ListenerText == "Stop listening" && !secondView.ListenerAvailable &&
                          secondView.OverlayText == "Hide test overlay" && secondView.OverlayAvailable &&
                          !secondView.ClickAvailable && ReferenceEquals(bridgeController.Settings, gameSettings),
                        "reattached game view retains settings, listener, overlay and recording lock");
                    bridgeController.SetRecording(false);
                    Check(secondView.ListenerAvailable && !secondView.ClickAvailable,
                        "reattached game view updates after recording without enabling clicks");
                }
                Check(ReferenceEquals(bridgeController.ActiveBridge, bridge),
                    "reattached game view does not own the listener");
                runtime.Dispose();
                bridgeController.Dispose();
                using var rebound = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));
                Check(bridgeController.ActiveBridge == null, "controller disposal releases the listener port");
            }

            RectangleF overlayRect = GameBridgeOverlay.ToOverlayRectangle([-1750.5, 120.25, 100, 50], new Point(-1920, 0));
            Check(overlayRect == new RectangleF(169.5f, 120.25f, 100, 50),
                "bridge overlay translates screen pixels without applying scale twice");
            using (var gameOverlay = new GameBridgeOverlay())
            {
                var overlayParams = (CreateParams)typeof(GameBridgeOverlay).GetProperty("CreateParams", flags)!.GetValue(gameOverlay)!;
                Check((overlayParams.ExStyle & 0x20) != 0 && (overlayParams.ExStyle & 0x08000000) != 0,
                    "bridge overlay is configured click-through and non-activating");
                Rectangle desktop = SystemInformation.VirtualScreen;
                var testNode = new GameNode("42", "Button",
                    [desktop.Left + 20, desktop.Top + 30, 80, 60], 0, true, false, null);
                var snapshot = new GameSnapshot("test", new GameWindow(desktop.Left, desktop.Top, 200, 200, 1),
                    [testNode]);
                gameOverlay.UpdateSnapshot(snapshot, new GameClick("test", "left", [25, 35], "42"));
                using var image = new Bitmap(140, 120);
                using var graphics = Graphics.FromImage(image);
                typeof(GameBridgeOverlay).GetMethod("OnPaint", flags)!.Invoke(gameOverlay,
                    [new PaintEventArgs(graphics, new Rectangle(0, 0, image.Width, image.Height))]);
                Check(image.GetPixel(20, 70).ToArgb() == Color.Cyan.ToArgb(),
                    "bridge overlay highlights the clicked node at the translated screen position");
                gameOverlay.UpdateSnapshot(snapshot, new GameClick("other", "left", [25, 35], "42"));
                using var otherImage = new Bitmap(140, 120);
                using var otherGraphics = Graphics.FromImage(otherImage);
                typeof(GameBridgeOverlay).GetMethod("OnPaint", flags)!.Invoke(gameOverlay,
                    [new PaintEventArgs(otherGraphics, new Rectangle(0, 0, otherImage.Width, otherImage.Height))]);
                Check(otherImage.GetPixel(20, 70).ToArgb() == Color.Lime.ToArgb(),
                    "click from a different game screen does not highlight a node");
                gameOverlay.UpdateSnapshot(snapshot, null, new SelectedCandidate(testNode, 1, 1, false));
                using var selectionImage = new Bitmap(140, 120);
                using var selectionGraphics = Graphics.FromImage(selectionImage);
                typeof(GameBridgeOverlay).GetMethod("OnPaint", flags)!.Invoke(gameOverlay,
                    [new PaintEventArgs(selectionGraphics, new Rectangle(0, 0, selectionImage.Width, selectionImage.Height))]);
                Check(selectionImage.GetPixel(20, 70).ToArgb() == Color.OrangeRed.ToArgb(),
                    "selection adds a distinct highlight to the bridge overlay");
            }

            using (var selectionOverlay = new SelectionOverlay())
            {
                var parameters = (CreateParams)typeof(SelectionOverlay).GetProperty("CreateParams", flags)!.GetValue(selectionOverlay)!;
                Check((parameters.ExStyle & 0x80000) != 0 && (parameters.ExStyle & 0x20) != 0 &&
                      (parameters.ExStyle & 0x08000000) != 0,
                    "selection overlay is layered, click-through and non-activating");
                var appearance = AppSettings.CreateDefault() with
                {
                    SelectionGradientStartRgb = 0xFF0000, SelectionGradientEndRgb = 0x0000FF,
                    SelectionOpacityPercent = 50, SelectionBorderWidth = 6, SelectionCornerRadius = 16
                };
                using var image = new Bitmap(100, 80, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (Graphics graphics = Graphics.FromImage(image))
                    SelectionOverlay.DrawFrame(graphics, new RectangleF(10, 10, 80, 60), appearance);
                Color upper = image.GetPixel(50, 10);
                Color lower = image.GetPixel(50, 70);
                Check(image.GetPixel(10, 10).A == 0 && upper.A is >= 120 and <= 130 &&
                      upper.R > lower.R && upper.B < lower.B,
                    "selection frame has rounded transparent corners, gradient and configured opacity");
                Rectangle desktop = SystemInformation.VirtualScreen;
                var targetNode = new GameNode("target", "Button",
                    [desktop.Left + 20, desktop.Top + 30, 80, 60], 0, true, false, null);
                selectionOverlay.UpdateSelection(new SelectedCandidate(targetNode, 1, 1, false),
                    new GameWindow(desktop.Left, desktop.Top, 200, 200, 1), appearance);
                Check(selectionOverlay.Visible, "per-pixel selection overlay is presented by Windows");
            }

            var screen = Screen.PrimaryScreen ?? throw new Exception("No screen available for calibration UI test.");
            using var calibrationForm = new CalibrationForm(screen, SystemInformation.VirtualScreen);
            _ = calibrationForm.Handle;
            var positionMethod = typeof(CalibrationForm).GetMethod("PointPosition", flags)!;
            var clickMethod = typeof(CalibrationForm).GetMethod("OnPointClick", flags)!;
            var completedField = typeof(CalibrationForm).GetField("completed", flags)!;
            void Click(Point position) => clickMethod.Invoke(calibrationForm,
                [null, new MouseEventArgs(MouseButtons.Left, 1, position.X, position.Y, 0)]);
            Point firstPosition = (Point)positionMethod.Invoke(calibrationForm, [0])!;
            Point firstGaze = calibrationForm.PointToScreen(firstPosition);
            for (int i = 0; i < 4; i++) calibrationForm.AddSample(Environment.TickCount64, firstGaze);
            Click(firstPosition);
            Check(!((bool[])completedField.GetValue(calibrationForm)!)[0] &&
                  ((string)typeof(CalibrationForm).GetField("message", flags)!.GetValue(calibrationForm)!).Contains("Fewer than 5"),
                "calibration UI rejects a click with insufficient samples");
            for (int index = 0; index < 25; index++)
            {
                Point position = (Point)positionMethod.Invoke(calibrationForm, [index])!;
                Point gaze = calibrationForm.PointToScreen(position);
                for (int i = 0; i < 5; i++) calibrationForm.AddSample(Environment.TickCount64, gaze);
                Click(position);
            }
            Check(calibrationForm.DialogResult == DialogResult.OK && calibrationForm.Result != null &&
                  calibrationForm.Result.RootMeanSquareError < 0.001,
                "calibration UI collects all 25 clicks and fits the model");
            using var curveView = new GazeCorrectionView { Manual = true };
            curveView.Size = new Size(430, 280);
            _ = curveView.Handle;
            var down = typeof(GazeCorrectionView).GetMethod("OnMouseDown", flags)!;
            var move = typeof(GazeCorrectionView).GetMethod("OnMouseMove", flags)!;
            var up = typeof(GazeCorrectionView).GetMethod("OnMouseUp", flags)!;
            Rectangle plot = (Rectangle)typeof(GazeCorrectionView).GetProperty("Plot", flags)!.GetValue(curveView)!;
            int handleY = plot.Bottom - (int)Math.Round((1.0 - 1.0) * plot.Height / (2.0 - 1.0));
            int targetY = plot.Bottom - (int)Math.Round((1.25 - 1.0) * plot.Height / (2.0 - 1.0));
            down.Invoke(curveView, [new MouseEventArgs(MouseButtons.Left, 1, plot.Left, handleY, 0)]);
            move.Invoke(curveView, [new MouseEventArgs(MouseButtons.Left, 0, plot.Left, targetY, 0)]);
            up.Invoke(curveView, [new MouseEventArgs(MouseButtons.Left, 1, plot.Left, targetY, 0)]);
            Check(curveView.LeftGainPercent >= 124 && curveView.LeftGainPercent <= 126 &&
                  curveView.RightGainPercent == 100,
                "dragging a manual gain endpoint updates its multiplier");
            curveView.SetCurve(200, 200, 100);
            using var curveImage = new Bitmap(curveView.Width, curveView.Height);
            curveView.DrawToBitmap(curveImage, curveView.ClientRectangle);
            Check(curveImage.GetPixel(plot.Left, plot.Top).ToArgb() == Color.OrangeRed.ToArgb(),
                "gain chart renders the full 2.0x scale");

            using var overlay = new GazeCalibrationOverlayForm(screen);
            _ = overlay.Handle;
            Point rawPosition = new(200, 220);
            Point correctedPosition = new(340, 220);
            Point rawScreen = overlay.PointToScreen(rawPosition);
            Point correctedScreen = overlay.PointToScreen(correctedPosition);
            overlay.UpdateGaze(rawScreen, correctedScreen);
            using (var bitmap = new Bitmap(overlay.ClientSize.Width, overlay.ClientSize.Height))
            {
                overlay.DrawToBitmap(bitmap, overlay.ClientRectangle);
                Check(bitmap.GetPixel(rawPosition.X, rawPosition.Y).ToArgb() == Color.OrangeRed.ToArgb() &&
                      bitmap.GetPixel(correctedPosition.X + 20, correctedPosition.Y).ToArgb() == Color.ForestGreen.ToArgb(),
                    "overlay displays raw and corrected gaze at their screen positions");
            }
            Point gridPoint = CalibrationGrid.PointPosition(overlay.ClientSize, 12);
            typeof(GazeCalibrationOverlayForm).GetMethod("OnPointClick", flags)!.Invoke(overlay,
                [null, new MouseEventArgs(MouseButtons.Left, 1, gridPoint.X, gridPoint.Y, 0)]);
            Check((int)typeof(GazeCalibrationOverlayForm).GetField("selectedPoint", flags)!.GetValue(overlay)! == 12 &&
                  gridPoint == (Point)positionMethod.Invoke(calibrationForm, [12])!,
                "overlay shares the calibration grid and highlights a clicked point");
            overlay.ClearGaze("Gaze tracking lost.");
            Check(typeof(GazeCalibrationOverlayForm).GetField("rawGaze", flags)!.GetValue(overlay) == null &&
                  typeof(GazeCalibrationOverlayForm).GetField("correctedGaze", flags)!.GetValue(overlay) == null &&
                  (string)typeof(GazeCalibrationOverlayForm).GetField("trackingMessage", flags)!.GetValue(overlay)! == "Gaze tracking lost.",
                "overlay clears both gaze markers when tracking is lost");
        }
        catch (Exception ex) { uiError = ex; }
    });
    uiThread.SetApartmentState(ApartmentState.STA);
    uiThread.Start();
    uiThread.Join();
    if (uiError != null) throw new Exception("UI test failed", uiError);
    Console.WriteLine("All settings tests passed.");
}
finally
{
    if (File.Exists(profile)) File.Delete(profile);
    Directory.Delete(directory, recursive: true);
}

static void Check(bool condition, string name)
{
    if (!condition) throw new Exception($"Failed: {name}");
    Console.WriteLine($"PASS: {name}");
}

static async Task WaitFor(Func<bool> condition)
{
    long deadline = Stopwatch.GetTimestamp() + 3 * Stopwatch.Frequency;
    while (!condition() && Stopwatch.GetTimestamp() < deadline) await Task.Delay(10);
    if (!condition()) throw new TimeoutException("Timed out waiting for game bridge data.");
}

static void Expect<T>(Action action, string name) where T : Exception
{
    try { action(); }
    catch (T) { Console.WriteLine($"PASS: {name}"); return; }
    throw new Exception($"Expected {typeof(T).Name}: {name}");
}

static Control? FindControl(Control parent, string text)
{
    foreach (Control child in parent.Controls)
    {
        if (child.Text == text) return child;
        Control? nested = FindControl(child, text);
        if (nested != null) return nested;
    }

    return null;
}

static T? FindControlOfType<T>(Control parent) where T : Control
{
    foreach (Control child in parent.Controls)
    {
        if (child is T match) return match;
        T? nested = FindControlOfType<T>(child);
        if (nested != null) return nested;
    }
    return null;
}

internal static class Dwm
{
    [System.Runtime.InteropServices.DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
    public static extern int GetWindowAttribute(IntPtr window, int attribute, out int value, int size);
}
