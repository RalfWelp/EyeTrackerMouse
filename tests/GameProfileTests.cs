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
            Check(controller.Profile.Id == "drg" && controller.CurrentProfile.Id == "drg" &&
                  controller.SupportsSelection && !controller.SupportsClicks,
                "controller follows the profile in the settings; aim lock previews the selection without target clicks");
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
            controller.ToggleSelection();
            Expect<InvalidOperationException>(controller.ToggleClicks, "aim lock profiles reject target clicks");
            Check(controller.Selection.SelectionRequested && !controller.Selection.ClicksRequested,
                "aim lock profiles start the selection preview without target clicks");
            controller.ToggleSelection();
            Check(controller.GetStatus(true)?.SelectionReady == false, "turning the selection preview off clears selection ready");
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
              ParseDrg("""{"k":"drg_spike","seq":3,"event":"step"}""") is DrgDiagnostic &&
              ParseDrg("""{"k":"drg_lock","v":1,"seq":4,"t_us":9,"lock":12,"state":"released","target_id":"e_1a","err_deg":0.00,"ext_deg":2.40,"reason":"user_mouse"}""")
                  is DrgLockStatus { Lock: 12, State: "released", TargetId: "e_1a", Reason: "user_mouse", ExternalDeg: 2.4 },
            "Deep Rock Galactic events, heartbeats, lock status and spike messages parse");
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
            ("unknown lock state", """{"k":"drg_lock","seq":1,"lock":1,"state":"spinning"}"""),
            ("lock status without generation", """{"k":"drg_lock","seq":1,"state":"active"}"""),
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

        // View angles (3.6): 2000 px wide viewport at x 100, 90° horizontal field of view.
        ViewProjection view = ViewProjection.Create(100, 0, 2000, 1000, 90)!;
        bool Near(double actual, double expected) => Math.Abs(actual - expected) < 1e-9;
        Check(Near(view.AngleDeg(1100, 500, 1100, 500), 0) &&
              Near(view.AngleDeg(1100, 500, 2100, 500), 45) &&
              Near(view.AngleDeg(1100, 500, 1100, 1500), 45) &&
              Near(view.AngleDeg(1100, 500, 1600, 500), Math.Atan(0.5) * 180 / Math.PI),
            "a screen point maps to its view angle through the horizontal field of view, on both axes");
        Check(Near(view.AngleDeg(100, 500, 2100, 500), 90) &&
              view.AngleDeg(1100, 500, 1200, 500) > view.AngleDeg(2000, 500, 2100, 500),
            "angles between off-centre points are measured in 3D, so a pixel spans less angle at the edge");
        Check(Near(view.AngleDeg(1100, 500, 1100.001, 500), Math.Atan(0.001 / 1000) * 180 / Math.PI),
            "small angles stay precise");
        Check(ViewProjection.Create(0, 0, 0, 1000, 90) == null && ViewProjection.Create(0, 0, 1000, 1000, 180) == null &&
              ViewProjection.Create(double.NaN, 0, 1000, 1000, 90) == null && ViewProjection.Create(0, 0, 1000, -1, 90) == null,
            "an unusable viewport or field of view gives no projection");

        // Angle ranking: a box beside the gaze loses to a nearer aim point, targets beyond the
        // radius are no candidates at all, and a near target counts while the gaze is on its body.
        var wide = new GameNode("wide", "c", [1300, 300, 400, 400], 0, true, false, null);
        var small = new GameNode("small", "c", [1150, 480, 20, 20], 0, true, false, null);
        var far = new GameNode("far", "c", [1900, 480, 20, 20], 0, true, false, null);
        var aimless = new GameNode("aimless", "c", [1100, 500, 20, 20], 0, true, false, null);
        var near = new GameNode("near", "c", [800, 300, 1200, 400], 0, true, false, null);
        var angular = new AngularTargets(view, new Dictionary<string, double[]>
        {
            ["wide"] = [1500, 500], ["small"] = [1160, 490], ["far"] = [1910, 490], ["aimless"] = [double.NaN, 0],
            ["near"] = [1400, 500]
        }, 5);
        Check(CandidateRanking.Rank([wide, small, far, aimless], 1100, 500)[0].Id == "aimless" &&
              CandidateRanking.Rank([wide, small, far, aimless], 1100, 500, angular).Select(node => node.Id)
                  .SequenceEqual(["small"]),
            "3D ranking uses the angular distance within the radius instead of the pixel distance to the box");
        // near: centre 16.7° away, left edge 33.4° from the centre, half of it counts: distance 0.
        Check(Near(angular.Distance(near, 1100, 500)!.Value, 0) &&
              CandidateRanking.Rank([wide, small, near], 1100, 500, angular).Select(node => node.Id)
                  .SequenceEqual(["near", "small"]) &&
              Near((angular with { BoxShare = 0 }).Distance(near, 1100, 500)!.Value, Math.Atan(0.3) * 180 / Math.PI),
            "a near target stays a candidate while the gaze is on its body away from the centre");
        // wide: centre 21.8° away, left edge 10.5° from the centre: distance 21.8 - 5.25.
        Check(Near(angular.Distance(wide, 1100, 500)!.Value,
                  Math.Atan(0.4) * 180 / Math.PI - 0.5 * (Math.Atan(0.4) - Math.Atan(0.2)) * 180 / Math.PI) &&
              Near(angular.Distance(wide, 1500, 500)!.Value, 0),
            "the box's angular radius towards the gaze is subtracted, scaled by the box share");
        Check(angular.Angle("wide", 1100, 500) is double wideAngle && Near(wideAngle, Math.Atan(0.4) * 180 / Math.PI) &&
              angular.Angle("missing", 1100, 500) == null && angular.Angle("small", double.NaN, 500) == null &&
              angular.Distance(aimless, 1100, 500) == null,
            "a target without an aim point or a gaze without a position has no angle");
        var angularSelector = new CandidateSelection();
        var angularSnapshot = new GameSnapshot("drg:test", new GameWindow(100, 0, 2000, 1000, 1), [wide, small, far], Angular: angular);
        angularSelector.Update(angularSnapshot, new Fixation(0, 100, 1100, 500, 0, 6));
        Check(angularSelector.Current is { Node.Id: "small", Count: 3 },
            "selection picks the target nearest in angle, and rotation still covers all targets");
        angularSelector.Update(angularSnapshot, new Fixation(200, 300, 600, 900, 0, 6));
        Check(angularSelector.Current == null, "a gaze far from every aim point selects nothing");

        // Gaze binding (1000 ticks per second, an observation every 10 ms).
        var dwell = new GazeDwell(TimeSpan.FromMilliseconds(150), 0.6, TimeSpan.FromMilliseconds(300), 1000);
        string? Observe(long from, long to, string? id)
        {
            string? bound = null;
            for (long t = from; t <= to; t += 10) bound = dwell.Update(t, id, key => key != "gone");
            return bound;
        }
        Check(Observe(0, 80, "a") == null && Observe(90, 90, "a") == "a",
            "a target binds once it was nearest for most of the window, without a fixation");
        Check(Observe(100, 180, "b") == "a" && Observe(190, 190, "b") == "b",
            "switching needs the same majority, so the bound target holds against a newcomer for a while");
        Check(Observe(200, 240, "a") == "b" && Observe(250, 290, "b") == "b",
            "a short glance at another target does not switch");
        Check(Observe(300, 590, null) == "b" && Observe(600, 600, null) == null,
            "the bound target is released after the release time without being nearest");
        Observe(610, 760, "gone");
        Check(dwell.Bound == null, "a target that is gone never binds");
        Observe(770, 930, "c");
        Check(dwell.Bound == "c" && dwell.Update(940, "c", key => key != "c") == null,
            "a bound target that disappears is released at once");
        Expect<ArgumentOutOfRangeException>(() => new GazeDwell(TimeSpan.FromMilliseconds(150), 0.5, TimeSpan.Zero, 1000),
            "the binding share must be a majority");

        // Game selection binds by gaze on 3D views: the gaze follows "small" without a fixation.
        var gameSelection = new GameGazeSelection(1000);
        for (long t = 0; t <= 200; t += 10)
        {
            gameSelection.AddGaze(new PointF(1100 + t / 10f, 500), FixationConfidence.High, t);
            gameSelection.Update(angularSnapshot, t);
        }
        Check(gameSelection.Current is { Node.Id: "small", Manual: false },
            "game selection binds the gazed target on a 3D view while the gaze moves");
        for (long t = 210; t <= 600; t += 10)
        {
            gameSelection.AddGaze(new PointF(600, 900), FixationConfidence.High, t);
            gameSelection.Update(angularSnapshot, t);
        }
        Check(gameSelection.Current == null, "game selection releases the target when the gaze stays away");
        var offsetSelection = new GameGazeSelection(1000) { GazeOffset = (200, -100) };
        for (long t = 0; t <= 200; t += 10)
        {
            offsetSelection.AddGaze(new PointF(1300, 400), FixationConfidence.High, t);
            offsetSelection.Update(angularSnapshot, t);
        }
        Check(offsetSelection.Current is { Node.Id: "small" }, "game selection subtracts the gaze offset before ranking");

        // Hit offset (1000 ticks per second): gaze minus aim point at own hits, median of the last hits.
        var hits = new HitOffset(1000, hits: 3, minHits: 2);
        void GazeAt(long from, long to, double x, double y) { for (long t = from; t <= to; t += 10) hits.AddGaze(t, x, y); }
        GazeAt(0, 100, 110, 95);
        Check(!hits.Damage(100, 100, 100), "damage without an own shot is not a hit");
        hits.Shot(50);
        Check(hits.Damage(100, 100, 100) && hits.Offset == null && hits.Count == 1, "one hit is not yet enough for an offset");
        Check(!hits.Damage(351, 100, 100), "damage more than 300 ms after the shot is not a hit");
        hits.Shot(300);
        Check(!hits.Damage(400, 100, 100), "a hit without gaze in the last 40 ms does not count");
        GazeAt(400, 450, 130, 85);
        Check(hits.Damage(450, 100, 100) && hits.Offset == (20, -10), "the offset is the median of the hits");
        GazeAt(460, 500, 150, 75);
        hits.Shot(480);
        Check(hits.Damage(500, 100, 100) && hits.Damage(500, 100, 100) && hits.Count == 3 && hits.Offset == (50, -25),
            "only the last hits count, so the offset follows a wandering tracker");
        hits.Reset();
        Check(hits.Count == 0 && hits.Offset == null && !hits.Damage(500, 100, 100), "reset forgets hits, shots and gaze");
        Expect<ArgumentOutOfRangeException>(() => new HitOffset(1000, hits: 2, minHits: 3),
            "the minimum hits cannot exceed the hits kept");

        // Aim lock state machine.
        var present = new HashSet<string> { "a", "b" };
        double clock = 0;
        AimLockCommand Step(AimLock aim, AimLockMode mode, bool key, string? favourite, bool allowed = true,
            DrgLockStatus? feedback = null) =>
            aim.Update(new AimLockInput(mode, allowed, key, favourite, present.Contains, feedback, clock += 0.01));
        var holdLock = new AimLock();
        long start = holdLock.Generation;
        Check(Step(holdLock, AimLockMode.Hold, false, "a").Lock == null, "holdLock does not lock without the key");
        Check(Step(holdLock, AimLockMode.Hold, true, null).Lock == null && Step(holdLock, AimLockMode.Hold, true, "a") is { Lock: "a" } held &&
              held.Generation == start + 1,
            "holdLock locks the favourite as soon as there is one while the key is down");
        Check(Step(holdLock, AimLockMode.Hold, true, "b").Lock == "a", "holdLock keeps its target while the key stays down");
        Check(Step(holdLock, AimLockMode.Hold, false, "b") is { Lock: null, Release: "key_up" }, "releasing the key releases the lock");
        Step(holdLock, AimLockMode.Hold, true, "a");
        var userMouse = new DrgLockStatus(1, holdLock.Generation, "released", "a", "user_mouse");
        Check(Step(holdLock, AimLockMode.Hold, true, "a", feedback: userMouse) is { Lock: null, Release: null } &&
              holdLock.LastRelease == "user_mouse" && Step(holdLock, AimLockMode.Hold, true, "a", feedback: userMouse).Lock == null,
            "a release by the mod holds while the key stays down, so the lock does not fight the player");
        Step(holdLock, AimLockMode.Hold, false, "a");
        Check(Step(holdLock, AimLockMode.Hold, true, "a").Lock == "a", "pressing the key again locks again");
        Check(Step(holdLock, AimLockMode.Hold, true, "a", allowed: false) is { Lock: null, Release: "blocked" },
            "a blocked lock (focus, stale data, recording) is released");
        present.Remove("a");
        Step(holdLock, AimLockMode.Hold, true, "b", allowed: true);
        Check(holdLock.Target == "b", "after a block, a held key locks the current favourite again");
        present.Add("a");

        var tapLock = new AimLock();
        Check(Step(tapLock, AimLockMode.Tap, true, "a").Lock == "a" && Step(tapLock, AimLockMode.Tap, false, "a").Lock == "a",
            "a tapLock locks the favourite and the lock outlasts the key");
        Check(Step(tapLock, AimLockMode.Tap, true, "a") is { Lock: null, Release: "key" }, "the next tapLock releases");
        Step(tapLock, AimLockMode.Tap, false, "a");
        Step(tapLock, AimLockMode.Tap, true, "a");
        Check(Step(tapLock, AimLockMode.Tap, false, "b") is { Lock: null, Release: "gaze_left" },
            "a tapLock lock ends when the gaze binds another enemy");
        Step(tapLock, AimLockMode.Tap, true, "a");
        present.Remove("a");
        Check(Step(tapLock, AimLockMode.Tap, false, "a") is { Release: "target_lost" }, "a lost target releases the lock");
        present.Add("a");

        var autoLock = new AimLock();
        Check(Step(autoLock, AimLockMode.Auto, false, "a").Lock == "a", "autoLock locks the bound favourite without a key");
        long first = autoLock.Generation;
        Check(Step(autoLock, AimLockMode.Auto, false, "b") is { Lock: "b", Release: null } switched && switched.Generation == first + 1,
            "autoLock follows a new favourite with a new lock generation");
        Check(Step(autoLock, AimLockMode.Auto, false, null) is { Lock: null, Release: "gaze_left" }, "autoLock releases without a favourite");
        Step(autoLock, AimLockMode.Auto, false, "a");
        var refused = new DrgLockStatus(2, autoLock.Generation, "released", "a", "refused_public_lobby");
        Check(Step(autoLock, AimLockMode.Auto, false, "a", feedback: refused).Lock == null &&
              Step(autoLock, AimLockMode.Auto, false, "a").Lock == null && Step(autoLock, AimLockMode.Auto, false, "b").Lock == "b",
            "after a release by the mod, auto pauses unless the favourite changes");
        Step(autoLock, AimLockMode.Auto, false, "a");
        var moved = new DrgLockStatus(3, autoLock.Generation, "released", "a", "user_mouse");
        Step(autoLock, AimLockMode.Auto, false, "a", feedback: moved);
        clock += AimLock.AutoRelockSeconds - 0.05;
        Check(Step(autoLock, AimLockMode.Auto, false, "a").Lock == null, "auto does not relock the same enemy during the pause");
        clock += 0.05;
        Check(Step(autoLock, AimLockMode.Auto, false, "a").Lock == "a", "auto relocks the same enemy after the short pause");
        Check(Step(autoLock, AimLockMode.Hold, false, "b") is { Lock: null, Release: "mode_change" }, "changing the mode releases the lock");
        Check(Step(autoLock, AimLockMode.Off, true, "b").Lock == null, "mode off never locks");
        Check(AimLock.LockMessage("e_1", 7) == """{"k":"lock","v":1,"lock":7,"target_id":"e_1","max_deg_s":360,"ease_deg":6,"tol_deg":0.3,"override_deg":5,"follow":true}""" &&
              AimLock.ReleaseMessage(7, "key_up") == """{"k":"release","v":1,"lock":7,"reason":"key_up"}""",
            "lock and release messages match the mod protocol");
        Check(new AimLock().Generation > DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - 60_000,
            "lock generations start at the current time, above those of an earlier Heimdall run");

        // The DRG debug snapshot carries the view: 90° over 1920 px, viewport centre (-960, 540).
        AngularTargets drgAngles = DrgProtocol.ToDebugSnapshot(parsed).Angular!;
        Check(drgAngles.RadiusDeg == DrgProtocol.SelectionRadiusDeg &&
              Near(drgAngles.Angle("e_1a", -960, 540)!.Value,
                  Math.Atan(Math.Sqrt(2) * 40 / 960) * 180 / Math.PI) &&
              drgAngles.Angle("e_2b", -960, 540) > 25,
            "the DRG snapshot ranks enemies by the angle between gaze and aim point");
        Check(DrgProtocol.ToAngularTargets(parsed with { Camera = parsed.Camera with { Fov = 0 } }) == null,
            "a frame without a usable field of view has no angle ranking");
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
