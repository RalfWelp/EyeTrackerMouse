using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using EyeTrackerMouse;
using Sts2GazeBridge;

string directory = Path.Combine(Path.GetTempPath(), $"eyetracker-settings-test-{Guid.NewGuid():N}");
string profile = Path.Combine(directory, "profile.json");
Directory.CreateDirectory(directory);
try
{
    AppSettings original = AppSettings.CreateDefault() with
    {
        PauseKey = Keys.F7, Control = true, Shift = true,
        DefaultMode = MovementMode.HoldF9, Smoothing = 0.12m, TrackingTimeoutMs = 1200, Theme = AppTheme.Light,
        AutoResume = false, ResumeWindowMs = 8000, KeyboardClickEnabled = true, ClickKey = Keys.F5,
        UseKalman = false, UseAdaptiveSmoothing = false, UseVelocityDeadZone = false,
        KalmanProcessNoise = 0.21m, KalmanMeasurementNoise = 7m,
        AdaptiveProcessNoiseLow = 0.31m, AdaptiveProcessNoiseMedium = 0.16m, AdaptiveProcessNoiseHigh = 0.09m,
        AdaptiveMeasurementNoiseLow = 9m, AdaptiveMeasurementNoiseMedium = 6m, AdaptiveMeasurementNoiseHigh = 3m,
        DeadZoneThreshold = 0.7m, DeadZoneFreezeStrength = 0.8m,
        GazeOffsetStrengthX = 25, GazeOffsetStrengthY = 75, CorrectionMode = GazeCorrectionMode.Manual,
        ManualXLeftGainPercent = 125, ManualXRightGainPercent = 140, ManualXExpo = 50,
        ManualYLeftGainPercent = 110, ManualYRightGainPercent = 200, ManualYExpo = 25
    };
    SettingsStore.Save(profile, original);
    Check(SettingsStore.Load(profile) == original, "profile round-trip");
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
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { PauseKey = Keys.F9 }), "reserved F9");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { Smoothing = 0 }), "smoothing bounds");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { TrackingTimeoutMs = 99 }), "timeout bounds");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { Version = 2 }), "version");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { Theme = (AppTheme)99 }), "theme");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { ResumeWindowMs = 999 }), "resume window bounds");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { ClickKey = Keys.F9 }), "reserved click key");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { ClickKey = original.PauseKey }), "conflicting click and pause key");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { KalmanProcessNoise = 0 }), "Kalman noise bounds");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { AdaptiveMeasurementNoiseLow = 101 }), "adaptive noise bounds");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { DeadZoneThreshold = 0 }), "dead-zone threshold bounds");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { DeadZoneFreezeStrength = 1.01m }), "dead-zone strength bounds");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { GazeOffsetStrengthX = -1 }), "X offset strength lower bound");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { GazeOffsetStrengthY = 101 }), "Y offset strength upper bound");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { ManualXLeftGainPercent = 99 }), "manual gain lower bound");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { ManualYRightGainPercent = 201 }), "manual gain upper bound");
    Expect<InvalidDataException>(() => SettingsStore.Save(profile, original with { ManualYExpo = -101 }), "manual expo bounds");
    Check(SettingsStore.Load(profile) == AppSettings.CreateDefault(), "invalid save leaves existing file intact");
    string oldProfile = File.ReadAllText(profile);
    using (JsonDocument document = JsonDocument.Parse(oldProfile))
    {
        var oldSettings = new Dictionary<string, JsonElement>();
        foreach (JsonProperty property in document.RootElement.EnumerateObject())
            if (property.Name != "Theme" && property.Name != "AutoResume" && property.Name != "ResumeWindowMs" &&
                property.Name != "KeyboardClickEnabled" && property.Name != "ClickKey" &&
                property.Name != "UseKalman" && property.Name != "UseAdaptiveSmoothing" && property.Name != "UseVelocityDeadZone" &&
                property.Name != "GazeOffsetStrengthX" && property.Name != "GazeOffsetStrengthY" &&
                property.Name != "CorrectionMode" && !property.Name.StartsWith("Manual") &&
                !property.Name.StartsWith("Kalman") && !property.Name.StartsWith("Adaptive") &&
                !property.Name.StartsWith("DeadZone")) oldSettings[property.Name] = property.Value.Clone();
        File.WriteAllText(profile, JsonSerializer.Serialize(oldSettings));
    }
    Check(SettingsStore.Load(profile).Theme == AppTheme.Dark, "older profile defaults to dark");
    AppSettings old = SettingsStore.Load(profile);
    Check(old.AutoResume && old.ResumeWindowMs == 5000 && !old.KeyboardClickEnabled && old.ClickKey == Keys.F6,
        "older profiles use safe click defaults and automatic recovery");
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
    Check(FilenameFormats.Timestamp(new DateTime(2025, 2, 3, 4, 5, 6)) == "2025_02_03_04_05_06",
        "timestamp filenames use the requested invariant format");
    string recordingDirectory = Path.Combine(directory, "recordings");
    var recordingMetadata = new GazeRecordingMetadata(
        "session", 1, "test-session", DateTimeOffset.UtcNow, Stopwatch.Frequency,
        Stopwatch.GetTimestamp(), "ReceivingTrackingData", new Rectangle(0, 0, 1920, 1080),
        AppSettings.CreateDefault(), null);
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
    using (var bridge = new GameBridge(0))
    using (var sender = new UdpClient())
    {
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
        Check(bridge.State.LastClick?.NodeId == "card_3" && bridge.State.Snapshot == received.Snapshot,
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
            [new BridgeNode("42", "NCardHolderHitbox", [-1200, 700, 180, 260], 2, true, true)]);
        await Send(JsonSerializer.Serialize(modSnapshot));
        await WaitFor(() => bridge.State.Snapshots == 2);
        await Send(JsonSerializer.Serialize(new BridgeClick("click", "NCombatRoom", "left", [-1100, 800], "42")));
        await WaitFor(() => bridge.State.Clicks == 3);
        Check(bridge.State.Snapshot?.Nodes[0].Id == bridge.State.LastClick?.NodeId &&
              bridge.State.Snapshot?.Nodes[0].Class == "NCardHolderHitbox",
            "mod snapshot and click wire format is compatible with game bridge receiver");
    }
    Check(GazeCorrectionView.Multiplier(0.5, 200, 200, 100) == 1 &&
          GazeCorrectionView.Multiplier(0, 200, 200, 100) == 2 &&
          GazeCorrectionView.Multiplier(1, 200, 200, 100) == 2,
        "manual gain is 1.0 at centre and reaches its endpoint multiplier");
    double innerExpoIncrease = GazeCorrectionView.Multiplier(0.75, 200, 200, 100) -
                               GazeCorrectionView.Multiplier(0.5, 200, 200, 100);
    double outerExpoIncrease = GazeCorrectionView.Multiplier(0.9, 200, 200, 100) -
                               GazeCorrectionView.Multiplier(0.75, 200, 200, 100);
    Check(outerExpoIncrease > innerExpoIncrease &&
          GazeCorrectionView.Multiplier(0.75, 200, 200, 100) <
          GazeCorrectionView.Multiplier(0.75, 200, 200, 0),
        "expo makes gain increase more sharply toward the edge");
    Check(Math.Abs(GazeCorrectionView.MapPosition(0, 200, 200, 0) + 0.5) < 1e-10 &&
          Math.Abs(GazeCorrectionView.MapPosition(1, 200, 200, 0) - 1.5) < 1e-10 &&
          GazeCorrectionView.MapPosition(0.5, 200, 200, 100) == 0.5,
        "gain maps around the fixed centre and permits positions beyond 0–100%");
    var manualSettings = original with
    {
        ManualXLeftGainPercent = 200, ManualXRightGainPercent = 125, ManualXExpo = 0,
        ManualYLeftGainPercent = 125, ManualYRightGainPercent = 200, ManualYExpo = 100
    };
    var manualScreen = new Rectangle(-1000, 100, 1001, 801);
    PointF mapped = GazeCorrectionView.CorrectManual(new PointF(-750, 300), manualScreen, manualSettings);
    Check(Math.Abs(mapped.X - -875) < 0.01 && Math.Abs(mapped.Y - 296.875) < 0.01,
        "manual correction maps each axis independently with screen origin");
    Check(GazeCorrectionView.CorrectManual(new PointF(-1000, 900), manualScreen, manualSettings) ==
          new PointF(-1000, 900),
        "manual gain clamps amplified output to the active screen");
    Check(GazeCorrectionView.CorrectManual(new PointF(10, 500), manualScreen, manualSettings) == new PointF(10, 500),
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
            var values = (AppSettings)typeof(SettingsForm).GetMethod("GetValues", flags)!.Invoke(form, null)!;
            Check(!values.UseKalman && !values.UseAdaptiveSmoothing && !values.UseVelocityDeadZone &&
                  values.KalmanProcessNoise == 0.22m && values.DeadZoneThreshold == 0.75m,
                "filter controls produce selected settings");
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

            using (var gameView = new GameBridgeView())
            using (var sender = new UdpClient())
            {
                var testBridge = new GameBridge(0);
                typeof(GameBridgeView).GetField("bridge", flags)!.SetValue(gameView, testBridge);
                byte[] packet = Encoding.UTF8.GetBytes("""{"k":"ui","screen":"combat","win":{"x":0,"y":0,"w":1920,"h":1080,"scale":1},"nodes":[{"id":"card_3","cls":"Card","rect":[640,720,180,260],"z":12,"enabled":true,"hovered":false,"flags":{"playable":true}}]}""");
                sender.Send(packet, packet.Length, new IPEndPoint(IPAddress.Loopback, testBridge.Port));
                Check(SpinWait.SpinUntil(() => testBridge.State.Snapshots == 1, 3000),
                    "game bridge UI receives test snapshot");
                typeof(GameBridgeView).GetMethod("RefreshState", flags)!.Invoke(gameView, null);
                var list = FindControlOfType<ListView>(gameView)!;
                Check(list.Items.Count == 1 && list.Items[0].Text == "card_3" &&
                      list.Items[0].SubItems[6].Text.Contains("playable", StringComparison.Ordinal),
                    "game bridge UI displays received element and flags");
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
