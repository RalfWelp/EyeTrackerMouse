using System.Diagnostics;
using System.Drawing;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using EyeTrackerMouse;
using EyeTrackerMouse.Targeting;

internal static class GameProfileTests
{
    public static async Task Run(string directory)
    {
        void Check(bool condition, string name)
        {
            if (!condition) throw new Exception($"Failed: {name}");
            Console.WriteLine($"PASS: {name}");
        }
        void Expect<T>(Action action, string name) where T : Exception
        {
            try { action(); }
            catch (T) { Console.WriteLine($"PASS: {name}"); return; }
            throw new Exception($"Expected {typeof(T).Name}: {name}");
        }

        // Registry.
        Check(GameProfileRegistry.Default.Id == Sts2Profile.ProfileId &&
              GameProfileRegistry.All.Select(profile => profile.Id).SequenceEqual(new[] { "sts2", "drg" }),
            "profile registry lists Slay the Spire 2 first and Deep Rock Galactic second");
        Check(GameProfileRegistry.All.Select(profile => profile.Id).Distinct().Count() == GameProfileRegistry.All.Count &&
              GameProfileRegistry.All.Select(profile => profile.Port).Distinct().Count() == GameProfileRegistry.All.Count,
            "profile ids and receive ports are unique");
        Expect<ArgumentException>(() => GameProfileRegistry.Get("unknown"), "unknown profile ids are rejected");
        IGameProfile sts2 = GameProfileRegistry.Get("sts2");
        Check(sts2.ProcessName == "SlayTheSpire2" && sts2.Port == 47321 && sts2.ReturnPort == null &&
              sts2.Interaction == GameInteractionMode.UiClickSelection && sts2.ListenerAvailable,
            "Slay the Spire 2 profile keeps process name, port 47321 and UI click selection");
        IGameProfile drg = GameProfileRegistry.Get("drg");
        Check(drg.ProcessName == "FSD-Win64-Shipping" && drg.Port == 47322 && drg.ReturnPort == 47323 &&
              drg.Interaction == GameInteractionMode.AimLock && drg.ListenerAvailable,
            "Deep Rock Galactic profile listens on port 47322 for aim lock");
        Check(new GameAim("a", "AnyEnemy", []).IsSupported && !new GameAim("a", "SomethingNew", []).IsSupported,
            "aim target support is decided by the Slay the Spire 2 profile");

        // Settings: active profile, legacy files and validation.
        string settingsPath = Path.Combine(directory, "profile-settings.json");
        AppSettings drgSettings = AppSettings.CreateDefault() with { GameProfile = DrgProfile.ProfileId };
        SettingsStore.Save(settingsPath, drgSettings);
        Check(SettingsStore.Load(settingsPath) == drgSettings, "active game profile survives a settings round-trip");
        JsonObject legacy = JsonNode.Parse(File.ReadAllText(settingsPath))!.AsObject();
        Check(legacy.Remove("GameProfile"), "settings file stores the active game profile");
        File.WriteAllText(settingsPath, legacy.ToJsonString());
        Check(SettingsStore.Load(settingsPath).GameProfile == Sts2Profile.ProfileId,
            "settings files without a game profile load as Slay the Spire 2");
        Expect<InvalidDataException>(() => (AppSettings.CreateDefault() with { GameProfile = "unknown" }).Validate(),
            "unknown game profile ids fail settings validation");

        // Controller: the profile follows the settings and gates the listener.
        var hotkeys = new GameSelectionHotkeys((_, _, _, _) => (true, 0), (_, _) => (true, 0));
        var created = new List<IGameProfile>();
        using (var controller = new GameBridgeController(profile => { created.Add(profile); return new GameBridge(profile, 0); },
                   hotkeys, new FakeEnvironment(), Stopwatch.GetTimestamp, Stopwatch.Frequency, (_, _) => true,
                   id => id == NoListenerProfile.Instance.Id ? NoListenerProfile.Instance : GameProfileRegistry.Get(id)))
        {
            Check(controller.Profile.Id == "sts2" && controller.CurrentProfile.Id == "sts2",
                "controller starts with the Slay the Spire 2 profile");
            controller.SetSettings(AppSettings.CreateDefault() with { GameProfile = "drg" }, IntPtr.Zero);
            Check(controller.Profile.Id == "drg" && controller.CurrentProfile.Id == "drg" && !controller.SupportsSelection,
                "controller follows the profile in the settings; aim lock has no click selection");
            controller.SetSettings(AppSettings.CreateDefault() with { GameProfile = NoListenerProfile.Instance.Id }, IntPtr.Zero);
            try
            {
                controller.Start();
                throw new Exception("Failed: starting a profile without listener was not rejected");
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("no game listener"))
            {
                Console.WriteLine("PASS: starting a profile without listener is rejected");
            }
            Check(controller.ActiveBridge == null && created.Count == 0, "rejected start creates no bridge");
            controller.SetSettings(AppSettings.CreateDefault(), IntPtr.Zero);
            controller.Start();
            Check(created.Single().Id == "sts2" && controller.ActiveBridge?.Profile.Id == "sts2" && controller.SupportsSelection,
                "controller passes the selected profile to the new bridge");
            controller.SetSettings(AppSettings.CreateDefault() with { GameProfile = "drg" }, IntPtr.Zero);
            Check(controller.Profile.Id == "drg" && controller.CurrentProfile.Id == "sts2",
                "a running bridge keeps its profile until it is stopped");
            controller.Stop();
            Check(controller.CurrentProfile.Id == "drg", "after stopping, the selected profile is current");
            controller.Start();
            Check(controller.ActiveBridge?.Profile.Id == "drg", "the Deep Rock Galactic listener starts");
            Expect<InvalidOperationException>(controller.ToggleSelection, "aim lock profiles reject gaze click selection");
            Check(controller.GetStatus(true)?.SelectionReady == false, "aim lock profiles never report selection ready");
            controller.Stop();
        }

        // Bridge: profile and optional protocol version.
        Expect<InvalidOperationException>(() => new GameBridge(NoListenerProfile.Instance, 0).Dispose(),
            "a bridge cannot be created for a profile without listener");
        using (var bridge = new GameBridge(GameProfileRegistry.Sts2, 0))
        using (var sender = new UdpClient())
        {
            async Task Send(string json)
            {
                byte[] data = Encoding.UTF8.GetBytes(json);
                await sender.SendAsync(data, new IPEndPoint(IPAddress.Loopback, bridge.Port));
            }
            async Task WaitFor(Func<bool> condition)
            {
                long deadline = Stopwatch.GetTimestamp() + 3 * Stopwatch.Frequency;
                while (!condition() && Stopwatch.GetTimestamp() < deadline) await Task.Delay(10);
                if (!condition()) throw new TimeoutException("Timed out waiting for game bridge data.");
            }

            Check(bridge.Profile.Id == "sts2" && bridge.Port != 0, "bridge reports its profile and bound port");
            await Send("""{"k":"click","v":1,"screen":"combat","btn":"left","cursor":[1,2]}""");
            await WaitFor(() => bridge.State.Clicks == 1);
            Check(bridge.State.InvalidMessages == 0, "messages with protocol version 1 are accepted");
            await Send("""{"k":"click","v":2,"screen":"combat","btn":"left","cursor":[1,2]}""");
            await WaitFor(() => bridge.State.InvalidMessages == 1);
            Check(bridge.State.Clicks == 1 && bridge.State.Error == "Unsupported protocol version.",
                "messages with an unknown protocol version are counted as invalid");
            await Send("""{"k":"click","v":"1","screen":"combat","btn":"left","cursor":[1,2]}""");
            await WaitFor(() => bridge.State.InvalidMessages == 2);
            Check(bridge.State.Clicks == 1, "a non-numeric protocol version is invalid");
            await Send("""{"k":"click","screen":"combat","btn":"left","cursor":[1,2]}""");
            await WaitFor(() => bridge.State.Clicks == 2);
            Check(bridge.State.Error == null, "messages without protocol version stay valid");
        }

        // Deep Rock Galactic: parser.
        const string Frame = """{"k":"drg_frame","v":1,"seq":7,"t_us":1000,"win":{"x":-1920,"y":0,"w":1920,"h":1080,"scale":1.0},"vp":[1920,1080],"cam":{"pos":[1,2,3],"rot":[-5,90,0],"fov":90},"session":{"mode":"solo","in_mission":true,"private":false,"map":"Cave_01"},"pawns":12,"enemies":[{"id":"e_1a","cls":"ENE_Spider_Grunt_C","alive":true,"los":true,"dist":812.5,"aim":[-1000,500],"rect":[-1040,450,80,100]},{"id":"e_2b","cls":"ENE_Spider_Swarmer_C","alive":true,"los":false,"dist":2000,"aim":[-500,520],"rect":[-520,500,40,40]}]}""";
        object ParseDrg(string json)
        {
            using JsonDocument document = JsonDocument.Parse(json);
            return GameProfileRegistry.Drg.ParseMessage(document.RootElement.GetProperty("k").GetString()!, document.RootElement);
        }
        var parsed = (DrgFrame)ParseDrg(Frame);
        Check(parsed.Seq == 7 && parsed.Session is { Mode: "solo", InMission: true, Map: "Cave_01" } &&
              parsed.Camera.Fov == 90 && parsed.Enemies.Length == 2 && parsed.Enemies[0].LineOfSight &&
              parsed.Enemies[0].Rect[0] == -1040 && parsed.Viewport![0] == 1920 && parsed.Pawns == 12,
            "Deep Rock Galactic frames parse camera, session and enemies");
        GameSnapshot debug = DrgProtocol.ToDebugSnapshot(parsed);
        Check(debug.Screen == "drg:Cave_01" && debug.Window == parsed.Window && debug.Nodes.Length == 2 &&
              debug.Nodes[0] is { Id: "e_1a", Class: "ENE_Spider_Grunt_C", Enabled: true, Hovered: false } &&
              !debug.Nodes[1].Enabled && debug.Nodes[1].Rect == parsed.Enemies[1].Rect,
            "the debug snapshot shows enemies as nodes, enabled when in line of sight");
        Check(ParseDrg("""{"k":"drg_event","v":1,"seq":8,"type":"damage","target_id":"e_1a","amount":12.5,"health":30}""")
                  is DrgEvent { Type: "damage", TargetId: "e_1a", Amount: 12.5, Health: 30 } &&
              ParseDrg("""{"k":"drg_event","seq":9,"type":"mission_start","map":"Cave_01"}""") is DrgEvent { Map: "Cave_01" } &&
              ParseDrg("""{"k":"drg_event","v":1,"seq":10,"t_us":5,"type":"shot","weapon":"WPN_Pistol_A_C","used":1,"clip":11,"ammo":96}""")
                  is DrgEvent { Type: "shot", Weapon: "WPN_Pistol_A_C", AmmoUsed: 1, Clip: 11, Ammo: 96 } &&
              ParseDrg("""{"k":"drg_heartbeat","v":1,"seq":1,"mod":"0.3.0","unreal":true,"pc":true}""")
                  is DrgHeartbeat { Mod: "0.3.0", Unreal: true, PlayerController: true } &&
              ParseDrg("""{"k":"drg_rot","seq":2,"pitch":1,"yaw":2}""") is DrgDiagnostic { Kind: "drg_rot" } &&
              ParseDrg("""{"k":"drg_spike","seq":3,"event":"step"}""") is DrgDiagnostic,
            "Deep Rock Galactic events, heartbeats and spike messages parse");
        foreach ((string name, string json) in new[]
        {
            ("unknown kind", """{"k":"ui","screen":"x"}"""),
            ("bad session mode", Frame.Replace("\"solo\"", "\"spectator\"")),
            ("missing camera", Frame.Replace("\"cam\":{\"pos\":[1,2,3],\"rot\":[-5,90,0],\"fov\":90},", "")),
            ("short camera position", Frame.Replace("[1,2,3]", "[1,2]")),
            ("short enemy rect", Frame.Replace("[-520,500,40,40]", "[-520,500,40]")),
            ("empty enemy size", Frame.Replace("[-520,500,40,40]", "[-520,500,0,40]")),
            ("missing enemy id", Frame.Replace("\"id\":\"e_2b\",", "")),
            ("empty window", Frame.Replace("\"w\":1920", "\"w\":0")),
            ("unknown event", """{"k":"drg_event","seq":1,"type":"explode"}"""),
            ("shot without weapon", """{"k":"drg_event","seq":1,"type":"shot","used":1}"""),
            ("shot without ammo used", """{"k":"drg_event","seq":1,"type":"shot","weapon":"WPN_Pistol_A_C","used":0}"""),
            ("heartbeat without mod", """{"k":"drg_heartbeat","seq":1,"mod":" ","unreal":true}"""),
        })
            Expect<JsonException>(() => ParseDrg(json), $"Deep Rock Galactic parser rejects {name}");
        string manyEnemies = Frame.Replace(
            """[{"id":"e_1a""",
            "[" + string.Concat(Enumerable.Repeat("""{"id":"x","cls":"c","alive":true,"los":true,"dist":1,"aim":[0,0],"rect":[0,0,1,1]},""",
                DrgProtocol.MaxEnemies)) + """{"id":"e_1a""");
        Expect<JsonException>(() => ParseDrg(manyEnemies), "Deep Rock Galactic parser limits the enemy count");

        // Deep Rock Galactic: visibility rays (mod 0.5.0) and their overlay probes.
        const string RayFields = ""","los_ue":false,"vis":0.6,"rays":[[-1000,500,1],[-1000,460,1],[-1000,540,0],[-1030,500,1],[-970,500,0]],"block":"BP_Rock_C:Mesh","block_m":3.27""";
        string rayFrame = Frame.Replace("\"rect\":[-1040,450,80,100]", "\"rect\":[-1040,450,80,100]" + RayFields)
            .Replace("\"t_us\":1000,", "\"t_us\":1000,\"ray_us\":180,");
        var rayed = (DrgFrame)ParseDrg(rayFrame);
        Check(rayed.RayTimeUs == 180 && rayed.Enemies[0] is { EngineLineOfSight: false, Visibility: 0.6, Blocker: "BP_Rock_C:Mesh", BlockerMeters: 3.27 } &&
              rayed.Enemies[0].Rays!.Length == 5 && rayed.Enemies[1].Rays == null && rayed.Enemies[1].Visibility == null,
            "Deep Rock Galactic frames parse visibility rays, blocker and engine line of sight");
        OverlayProbe[] probes = DrgProtocol.ToOverlayProbes(rayed);
        Check(probes.Length == 1 && probes[0].Rect == rayed.Enemies[0].Rect && probes[0].Points.Length == 5 &&
              probes[0].Points.Count(point => point.Free) == 3 && probes[0].Points[2] is { X: -1000, Y: 540, Free: false } &&
              probes[0].Label == "vis 0.6 | blocked: BP_Rock_C:Mesh 3.3 m | UE: no",
            "overlay probes show each ray's point, free or blocked, and a label with share, blocker and engine result");
        Check(DrgProtocol.ToOverlayProbes(parsed).Length == 0, "frames without rays give no overlay probes");
        string manyRayed = Frame.Replace(
            """[{"id":"e_1a""",
            "[" + string.Concat(Enumerable.Range(0, 5).Select(i =>
                $$"""{"id":"r{{i}}","cls":"c","alive":true,"los":true,"dist":{{50 - i}},"aim":[0,0],"rect":[0,0,1,1],"vis":1,"rays":[[0,0,1]]},""")) +
            """{"id":"e_1a""");
        OverlayProbe[] nearest = DrgProtocol.ToOverlayProbes((DrgFrame)ParseDrg(manyRayed));
        Check(nearest.Length == DrgProtocol.OverlayRayEnemies && nearest[0].Label == "vis 1.0",
            "the overlay draws rays only for the nearest few enemies");
        foreach ((string name, string json) in new[]
        {
            ("visibility above one", rayFrame.Replace("\"vis\":0.6", "\"vis\":1.5")),
            ("negative visibility", rayFrame.Replace("\"vis\":0.6", "\"vis\":-0.1")),
            ("short ray", rayFrame.Replace("[-1000,540,0]", "[-1000,540]")),
            ("ray flag not 0 or 1", rayFrame.Replace("[-1000,540,0]", "[-1000,540,2]")),
            ("negative blocker distance", rayFrame.Replace("\"block_m\":3.27", "\"block_m\":-1")),
            ("too many rays", rayFrame.Replace("\"rays\":[", "\"rays\":[" + string.Concat(Enumerable.Repeat("[0,0,1],", DrgProtocol.MaxRays)))),
        })
            Expect<JsonException>(() => ParseDrg(json), $"Deep Rock Galactic parser rejects {name}");

        // Deep Rock Galactic: bridge state and recording.
        var metadata = new GazeRecordingMetadata("session", 1, "drg-session", DateTimeOffset.UtcNow, Stopwatch.Frequency,
            Stopwatch.GetTimestamp(), "ReceivingTrackingData", new Rectangle(0, 0, 1920, 1080),
            AppSettings.CreateDefault(), null, GameProfile: DrgProfile.ProfileId);
        using (var bridge = new GameBridge(GameProfileRegistry.Drg, 0))
        using (var sender = new UdpClient())
        {
            async Task Send(string json)
            {
                byte[] data = Encoding.UTF8.GetBytes(json);
                await sender.SendAsync(data, new IPEndPoint(IPAddress.Loopback, bridge.Port));
            }
            async Task WaitFor(Func<bool> condition)
            {
                long deadline = Stopwatch.GetTimestamp() + 3 * Stopwatch.Frequency;
                while (!condition() && Stopwatch.GetTimestamp() < deadline) await Task.Delay(10);
                if (!condition()) throw new TimeoutException("Timed out waiting for game bridge data.");
            }
            var session = new RecordingSession();
            await session.StartAsync(Path.Combine(directory, "drg-recording"), metadata, new NullGazeSource(), bridge, () => true);
            GazeRecorder recorder = session.Active!;

            await Send("""{"k":"drg_heartbeat","v":1,"seq":1,"mod":"0.3.0","unreal":true,"pc":true}""");
            await WaitFor(() => bridge.State.Heartbeat != null);
            Check(bridge.State.Heartbeat?.Mod == "0.3.0" && bridge.State.Snapshot == null && bridge.State.LastMessageTicks > 0,
                "the bridge keeps the last Deep Rock Galactic heartbeat");
            await Send(Frame);
            await WaitFor(() => bridge.State.Snapshots == 1);
            GameBridgeState state = bridge.State;
            Check(state.DrgFrame?.Seq == 7 && state.Snapshot?.Nodes.Length == 2 && state.LastSnapshotTicks > 0 &&
                  state.Snapshot.Screen == "drg:Cave_01",
                "a Deep Rock Galactic frame updates the frame and the debug snapshot");
            await Send("""{"k":"drg_event","v":1,"seq":8,"type":"death","target_id":"e_1a"}""");
            await Send("""{"k":"drg_rot","v":1,"seq":9,"pitch":1,"yaw":2}""");
            await Send("""{"k":"drg_frame","v":1,"seq":10}""");
            await WaitFor(() => bridge.State.DrgEvents == 1 && bridge.State.InvalidMessages == 1);
            Check(bridge.State.LastDrgEvent?.Type == "death" && bridge.State.DrgFrame?.Seq == 7 && bridge.State.Snapshots == 1,
                "events are kept and an invalid frame keeps the last valid one");
            await WaitFor(() => recorder.DrgFramesWritten == 1 && recorder.DrgEventsWritten == 1);
            await session.StopAsync();
            string[] lines = await File.ReadAllLinesAsync(recorder.CurrentPath!);
            using JsonDocument header = JsonDocument.Parse(lines[0]);
            using JsonDocument summary = JsonDocument.Parse(lines[^1]);
            Check(header.RootElement.GetProperty("gameProfile").GetString() == "drg" &&
                  lines.Count(line => line.Contains("\"kind\":\"drgFrame\"")) == 1 &&
                  lines.Count(line => line.Contains("\"kind\":\"drgEvent\"")) == 1 &&
                  !lines.Any(line => line.Contains("\"kind\":\"gameSnapshot\"")) &&
                  summary.RootElement.GetProperty("drgFramesWritten").GetInt64() == 1 &&
                  summary.RootElement.GetProperty("drgEventsWritten").GetInt64() == 1,
                "recordings store Deep Rock Galactic frames and events with receipt time, not debug snapshots");
            using (JsonDocument frameLine = JsonDocument.Parse(lines.First(line => line.Contains("\"kind\":\"drgFrame\""))))
                Check(frameLine.RootElement.GetProperty("localReceiptTicks").GetInt64() > 0 &&
                      frameLine.RootElement.GetProperty("frame").GetProperty("enemies").GetArrayLength() == 2,
                    "recorded frames keep the enemies and the local receipt time");

            // e_1a loses its sight line in the next frame: the bridge holds it visible.
            await Send(Frame.Replace("\"seq\":7", "\"seq\":11"));
            await Send(Frame.Replace("\"seq\":7", "\"seq\":12").Replace("\"los\":true", "\"los\":false"));
            await WaitFor(() => bridge.State.DrgFrame?.Seq == 12);
            GameBridgeState heldState = bridge.State;
            Check(heldState.Snapshot!.Nodes[0] is { Id: "e_1a", Enabled: true } && !heldState.DrgFrame!.Enemies[0].LineOfSight &&
                  heldState.DrgVisibility!["e_1a"].Held && !heldState.Snapshot.Nodes[1].Enabled &&
                  !heldState.DrgVisibility["e_2b"].Visible,
                "the bridge holds a target visible right after its sight line breaks, but not one never seen");
        }

        // Visibility hold on a synthetic timeline (1000 ticks per second).
        var hold = new VisibilityHold(TimeSpan.FromMilliseconds(200), 1000);
        HeldVisibility At(long ms, string id, bool visible) => hold.Update([(id, visible)], ms)[id];
        Check(At(0, "a", true) is { Visible: true, Held: false } &&
              At(50, "a", false) is { Visible: true, Held: true, SinceSeenMs: 50 } &&
              At(200, "a", false) is { Visible: true, Held: true, SinceSeenMs: 200 } &&
              At(201, "a", false) is { Visible: false, Held: false },
            "a target stays visible for the hold time after its sight line breaks, then counts as hidden");
        Check(At(300, "b", false) is { Visible: false } && At(310, "b", true) is { Visible: true, Held: false },
            "a target never seen is hidden, and becomes visible at once");
        Check(At(400, "b", false).Held && At(450, "b", true) is { Held: false } && At(640, "b", false) is { Visible: true, SinceSeenMs: 190 },
            "every sighting restarts the hold, so flickering sight lines stay visible");
        hold.Update([("c", true)], 1000);
        Check(hold.Update([], 1100).Count == 0 && hold.Update([("c", false)], 1150)["c"].Held,
            "a target missing from a frame keeps its last sighting until the hold runs out");
        hold.Update([], 2000);
        Check(hold.Tracked == 0, "targets whose hold ran out are forgotten");
        Expect<ArgumentOutOfRangeException>(() => new VisibilityHold(TimeSpan.FromMilliseconds(-1), 1000),
            "the hold time cannot be negative");
        string heldLabel = DrgProtocol.ProbeLabel(rayed.Enemies[0], new HeldVisibility(true, true, 120.4));
        Check(heldLabel.EndsWith(" | held 120 ms", StringComparison.Ordinal) &&
              !DrgProtocol.ProbeLabel(rayed.Enemies[0], new HeldVisibility(true, false, 0)).Contains("held"),
            "the overlay label shows how long a held target has been out of sight");
        GameSnapshot heldDebug = DrgProtocol.ToDebugSnapshot(parsed,
            new Dictionary<string, HeldVisibility> { ["e_2b"] = new(true, true, 80) });
        Check(heldDebug.Nodes[1].Enabled && heldDebug.Nodes[0].Enabled,
            "the debug snapshot uses the held visibility, and the raw line of sight for enemies without one");

        // Overlay timing summary per second (1000 ticks per second).
        var timing = new OverlayTiming(1000);
        timing.Add(0, -20, 2);
        timing.Add(500, 480, 4);
        Check(timing.Last == null, "the overlay timing has no summary before a full second");
        timing.Add(1000, 990, 1);
        Check(timing.Last is { Paints: 2, AgeMeanMs: 20, AgeMaxMs: 20, PaintMeanMs: 3, PaintMaxMs: 4 } &&
              timing.Last.Value.Label() == "overlay 2/s | data age 20 ms (max 20) | paint 3.0 ms (max 4.0)",
            "the overlay timing summarises paints, data age and paint time per second");
        timing.Add(3000, 2990, 1);
        Check(timing.Last is { Paints: 1, AgeMeanMs: 10 }, "each summary covers only its own window");
    }

    private sealed class NoListenerProfile : IGameProfile
    {
        public static readonly NoListenerProfile Instance = new();
        public string Id => "no-listener";
        public string DisplayName => "No listener";
        public string ProcessName => "none";
        public int Port => 0;
        public int? ReturnPort => null;
        public GameInteractionMode Interaction => GameInteractionMode.UiClickSelection;
        public bool ListenerAvailable => false;
        public string Description => "";
        public object ParseMessage(string kind, JsonElement root) => throw new JsonException("No messages.");
    }

    private sealed class NullGazeSource : IGazeRecordingSource
    {
        public event Action<GazeSample>? SampleReceived { add { } remove { } }
        public event Action<GazeStatusSample>? StatusChanged { add { } remove { } }
    }

    private sealed class FakeEnvironment : IGameTargetEnvironment
    {
        public IEnumerable<Rectangle> Screens => [new Rectangle(0, 0, 500, 500)];
        public IntPtr ForegroundWindow => new(2);
        public bool TryGetWindowBounds(IntPtr window, out GameWindowBounds bounds, out int error)
        {
            bounds = default;
            error = 0;
            return true;
        }
        public bool TrySetCursorPosition(Point point, out int error) { error = 0; return true; }
        public bool TryGetCursorPosition(out Point point, out int error) { point = default; error = 0; return true; }
    }
}
