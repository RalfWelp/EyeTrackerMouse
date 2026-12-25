using System.Text.Json;
using System.Text.Json.Serialization;
using EyeTrackerMouse.Targeting;

namespace EyeTrackerMouse;

// Messages of mod/DrgGazeBridge (docs/ROADMAP.md, section 3.5). Screen values are
// pixels in virtual-screen coordinates, angles are degrees, distances Unreal units (cm).

internal sealed record DrgCamera(
    [property: JsonPropertyName("pos"), JsonRequired] double[] Position,
    [property: JsonPropertyName("rot"), JsonRequired] double[] Rotation,
    [property: JsonPropertyName("fov"), JsonRequired] double Fov);

internal sealed record DrgSession(
    [property: JsonPropertyName("mode"), JsonRequired] string Mode,
    [property: JsonPropertyName("in_mission"), JsonRequired] bool InMission,
    [property: JsonPropertyName("private")] bool? Private = null,
    [property: JsonPropertyName("map")] string? Map = null);

internal sealed record DrgEnemy(
    [property: JsonPropertyName("id"), JsonRequired] string Id,
    [property: JsonPropertyName("cls"), JsonRequired] string Class,
    [property: JsonPropertyName("alive"), JsonRequired] bool Alive,
    [property: JsonPropertyName("los"), JsonRequired] bool LineOfSight,
    [property: JsonPropertyName("dist"), JsonRequired] double Distance,
    [property: JsonPropertyName("aim"), JsonRequired] double[] Aim,
    [property: JsonPropertyName("rect"), JsonRequired] double[] Rect,
    [property: JsonPropertyName("los_ue")] bool? EngineLineOfSight = null,
    [property: JsonPropertyName("vis")] double? Visibility = null,
    [property: JsonPropertyName("rays")] double[][]? Rays = null,
    [property: JsonPropertyName("block")] string? Blocker = null,
    [property: JsonPropertyName("block_m")] double? BlockerMeters = null);

internal sealed record DrgFrame(
    [property: JsonPropertyName("seq"), JsonRequired] long Seq,
    [property: JsonPropertyName("win"), JsonRequired] GameWindow Window,
    [property: JsonPropertyName("cam"), JsonRequired] DrgCamera Camera,
    [property: JsonPropertyName("session"), JsonRequired] DrgSession Session,
    [property: JsonPropertyName("enemies"), JsonRequired] DrgEnemy[] Enemies,
    [property: JsonPropertyName("vp")] int[]? Viewport = null,
    [property: JsonPropertyName("pawns")] int? Pawns = null,
    [property: JsonPropertyName("t_us")] long? ModTimeUs = null,
    [property: JsonPropertyName("ray_us")] long? RayTimeUs = null);

internal sealed record DrgEvent(
    [property: JsonPropertyName("seq"), JsonRequired] long Seq,
    [property: JsonPropertyName("type"), JsonRequired] string Type,
    [property: JsonPropertyName("target_id")] string? TargetId = null,
    [property: JsonPropertyName("amount")] double? Amount = null,
    [property: JsonPropertyName("health")] double? Health = null,
    [property: JsonPropertyName("map")] string? Map = null,
    [property: JsonPropertyName("t_us")] long? ModTimeUs = null,
    [property: JsonPropertyName("weapon")] string? Weapon = null,
    [property: JsonPropertyName("used")] int? AmmoUsed = null,
    [property: JsonPropertyName("clip")] int? Clip = null,
    [property: JsonPropertyName("ammo")] int? Ammo = null);

internal sealed record DrgHeartbeat(
    [property: JsonPropertyName("seq"), JsonRequired] long Seq,
    [property: JsonPropertyName("mod"), JsonRequired] string Mod,
    [property: JsonPropertyName("unreal"), JsonRequired] bool Unreal,
    [property: JsonPropertyName("pc")] bool? PlayerController = null);

/// <summary>
/// Aim lock status from the mod (stage D3): <c>active</c>, <c>turning</c>, <c>holding</c> or
/// <c>released</c> (with a reason such as <c>user_mouse</c>, <c>target_lost</c>,
/// <c>heartbeat_timeout</c> or <c>refused_public_lobby</c>) for lock generation <see cref="Lock"/>.
/// </summary>
internal sealed record DrgLockStatus(
    [property: JsonPropertyName("seq"), JsonRequired] long Seq,
    [property: JsonPropertyName("lock"), JsonRequired] long Lock,
    [property: JsonPropertyName("state"), JsonRequired] string State,
    [property: JsonPropertyName("target_id")] string? TargetId = null,
    [property: JsonPropertyName("reason")] string? Reason = null,
    [property: JsonPropertyName("err_deg")] double? ErrorDeg = null,
    [property: JsonPropertyName("ext_deg")] double? ExternalDeg = null,
    [property: JsonPropertyName("t_us")] long? ModTimeUs = null);

/// <summary>Spike messages (drg_rot, drg_spike) the bridge accepts but does not use.</summary>
internal sealed record DrgDiagnostic(string Kind);

internal sealed record RecordedDrgFrame(string Kind, long LocalReceiptTicks, DrgFrame Frame);
internal sealed record RecordedDrgEvent(string Kind, long LocalReceiptTicks, DrgEvent Event);

internal static class DrgProtocol
{
    public const int MaxEnemies = 1000;
    public const int MaxRays = 16;
    /// <summary>Largest angle between gaze and aim point for a candidate (3.6: start 3–5°, tuned in D2).</summary>
    public const double SelectionRadiusDeg = 5;
    /// <summary>Enemies whose visibility rays the debug overlay draws, nearest first.</summary>
    public const int OverlayRayEnemies = 3;
    public static readonly string[] SessionModes = ["solo", "host", "client"];
    public static readonly string[] EventTypes = ["damage", "death", "mission_start", "mission_end", "shot", "hit", "kill"];
    public static readonly string[] LockStates = ["active", "turning", "holding", "released"];

    public static object Parse(string kind, JsonElement root)
    {
        switch (kind)
        {
            case "drg_frame":
                DrgFrame frame = root.Deserialize<DrgFrame>() ?? throw new JsonException("Missing frame.");
                Validate(frame);
                return frame;
            case "drg_event":
                DrgEvent drgEvent = root.Deserialize<DrgEvent>() ?? throw new JsonException("Missing event.");
                Validate(drgEvent);
                return drgEvent;
            case "drg_heartbeat":
                DrgHeartbeat heartbeat = root.Deserialize<DrgHeartbeat>() ?? throw new JsonException("Missing heartbeat.");
                if (string.IsNullOrWhiteSpace(heartbeat.Mod)) throw new JsonException("Invalid heartbeat.");
                return heartbeat;
            case "drg_lock":
                DrgLockStatus lockStatus = root.Deserialize<DrgLockStatus>() ?? throw new JsonException("Missing lock status.");
                if (!LockStates.Contains(lockStatus.State) || lockStatus.Lock < 0)
                    throw new JsonException("Invalid lock status.");
                return lockStatus;
            case "drg_rot":
            case "drg_spike":
                return new DrgDiagnostic(kind);
            default:
                throw new JsonException("Unknown message kind.");
        }
    }

    private static bool Finite(double[]? values, int length) =>
        values is not null && values.Length == length && values.All(double.IsFinite);

    internal static void Validate(DrgFrame frame)
    {
        if (frame.Window is null || frame.Window.Width <= 0 || frame.Window.Height <= 0 ||
            !double.IsFinite(frame.Window.Scale) || frame.Window.Scale <= 0)
            throw new JsonException("Invalid frame window.");
        if (frame.Camera is null || !Finite(frame.Camera.Position, 3) || !Finite(frame.Camera.Rotation, 3) ||
            !double.IsFinite(frame.Camera.Fov) || frame.Camera.Fov < 0 || frame.Camera.Fov > 180)
            throw new JsonException("Invalid frame camera.");
        if (frame.Session is null || !SessionModes.Contains(frame.Session.Mode))
            throw new JsonException("Invalid frame session.");
        if (frame.Viewport is not null && (frame.Viewport.Length != 2 || frame.Viewport.Any(value => value < 0)))
            throw new JsonException("Invalid frame viewport.");
        if (frame.Enemies is null || frame.Enemies.Length > MaxEnemies)
            throw new JsonException("Invalid enemy count.");
        foreach (DrgEnemy? enemy in frame.Enemies)
        {
            if (enemy is null || string.IsNullOrWhiteSpace(enemy.Id) || string.IsNullOrWhiteSpace(enemy.Class) ||
                !double.IsFinite(enemy.Distance) || enemy.Distance < 0 ||
                !Finite(enemy.Aim, 2) || !Finite(enemy.Rect, 4) || enemy.Rect[2] <= 0 || enemy.Rect[3] <= 0 ||
                (enemy.Visibility is double visibility && (!double.IsFinite(visibility) || visibility < 0 || visibility > 1)) ||
                (enemy.Rays is not null && (enemy.Rays.Length > MaxRays ||
                    enemy.Rays.Any(ray => !Finite(ray, 3) || (ray[2] != 0 && ray[2] != 1)))) ||
                (enemy.BlockerMeters is double meters && (!double.IsFinite(meters) || meters < 0)))
                throw new JsonException("Invalid enemy.");
        }
    }

    internal static void Validate(DrgEvent drgEvent)
    {
        if (!EventTypes.Contains(drgEvent.Type) ||
            (drgEvent.Amount is double amount && !double.IsFinite(amount)) ||
            (drgEvent.Health is double health && !double.IsFinite(health)) ||
            (drgEvent.Type == "shot" && (string.IsNullOrWhiteSpace(drgEvent.Weapon) || drgEvent.AmmoUsed is not > 0)))
            throw new JsonException("Invalid event.");
    }

    /// <summary>
    /// Visibility rays of the nearest enemies for the debug overlay: each ray's target point
    /// (free or blocked) and a label with the visible share, the nearest blocker and the
    /// engine's own line-of-sight result.
    /// </summary>
    public static OverlayProbe[] ToOverlayProbes(DrgFrame frame,
        IReadOnlyDictionary<string, HeldVisibility>? held = null) =>
        frame.Enemies.Where(enemy => enemy.Rays is { Length: > 0 })
            .OrderBy(enemy => enemy.Distance)
            .Take(OverlayRayEnemies)
            .Select(enemy => new OverlayProbe(enemy.Rect,
                enemy.Rays!.Select(ray => new OverlayProbePoint(ray[0], ray[1], ray[2] == 1)).ToArray(),
                ProbeLabel(enemy, held != null && held.TryGetValue(enemy.Id, out HeldVisibility visibility) ? visibility : null)))
            .ToArray();

    internal static string ProbeLabel(DrgEnemy enemy, HeldVisibility? held = null)
    {
        var label = new System.Text.StringBuilder();
        label.Append(System.Globalization.CultureInfo.InvariantCulture, $"vis {enemy.Visibility ?? 0:0.0}");
        if (enemy.Blocker is string blocker)
            label.Append(System.Globalization.CultureInfo.InvariantCulture,
                $" | blocked: {blocker} {enemy.BlockerMeters ?? 0:0.0} m");
        if (enemy.EngineLineOfSight is bool engine)
            label.Append(engine ? " | UE: yes" : " | UE: no");
        if (held is { Held: true } hold)
            label.Append(System.Globalization.CultureInfo.InvariantCulture, $" | held {hold.SinceSeenMs:0} ms");
        return label.ToString();
    }

    /// <summary>
    /// The frame as a UI snapshot, so the generic debug overlay and element list can show
    /// the enemies: enabled means line of sight, after the hold when one is given.
    /// </summary>
    public static GameSnapshot ToDebugSnapshot(DrgFrame frame,
        IReadOnlyDictionary<string, HeldVisibility>? held = null) =>
        new($"drg:{frame.Session.Map ?? "unknown"}", frame.Window,
            frame.Enemies.Select(enemy => new GameNode(enemy.Id, enemy.Class, enemy.Rect, 0,
                held != null && held.TryGetValue(enemy.Id, out HeldVisibility visibility) ? visibility.Visible : enemy.LineOfSight,
                false, null)).ToArray(),
            Angular: ToAngularTargets(frame));

    /// <summary>
    /// Candidate ranking by view angle (3.6): the projection from the client area's position,
    /// the viewport size and the camera's horizontal field of view, and each enemy's aim
    /// point (the box centre the mod projects). Null if the frame has no usable view.
    /// </summary>
    public static AngularTargets? ToAngularTargets(DrgFrame frame)
    {
        int[]? vp = frame.Viewport;
        double width = vp is [> 0, > 0] ? vp[0] : frame.Window.Width;
        double height = vp is [> 0, > 0] ? vp[1] : frame.Window.Height;
        if (ViewProjection.Create(frame.Window.X, frame.Window.Y, width, height, frame.Camera.Fov) is not ViewProjection view)
            return null;
        var aim = new Dictionary<string, double[]>(StringComparer.Ordinal);
        foreach (DrgEnemy enemy in frame.Enemies) aim.TryAdd(enemy.Id, enemy.Aim);
        return new AngularTargets(view, aim, SelectionRadiusDeg);
    }

    /// <summary>Each enemy's direct line of sight, as input for <see cref="VisibilityHold"/>.</summary>
    public static IEnumerable<(string Id, bool Visible)> LineOfSight(DrgFrame frame) =>
        frame.Enemies.Select(enemy => (enemy.Id, enemy.LineOfSight));
}
