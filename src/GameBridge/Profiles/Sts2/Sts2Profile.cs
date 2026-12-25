using System.Text.Json;
using System.Text.Json.Serialization;

namespace EyeTrackerMouse;

internal sealed record GameWindow(
    [property: JsonPropertyName("x"), JsonRequired] int X,
    [property: JsonPropertyName("y"), JsonRequired] int Y,
    [property: JsonPropertyName("w"), JsonRequired] int Width,
    [property: JsonPropertyName("h"), JsonRequired] int Height,
    [property: JsonPropertyName("scale"), JsonRequired] double Scale);

internal sealed record GameNode(
    [property: JsonPropertyName("id"), JsonRequired] string Id,
    [property: JsonPropertyName("cls"), JsonRequired] string Class,
    [property: JsonPropertyName("rect"), JsonRequired] double[] Rect,
    [property: JsonPropertyName("z"), JsonRequired] int Z,
    [property: JsonPropertyName("enabled"), JsonRequired] bool Enabled,
    [property: JsonPropertyName("hovered"), JsonRequired] bool Hovered,
    [property: JsonPropertyName("flags")] JsonElement? Flags);

internal sealed record GameSnapshot(
    [property: JsonPropertyName("screen"), JsonRequired] string Screen,
    [property: JsonPropertyName("win"), JsonRequired] GameWindow Window,
    [property: JsonPropertyName("nodes"), JsonRequired] GameNode[] Nodes,
    [property: JsonPropertyName("aim")] GameAim? Aim = null,
    // Set by 3D game profiles (DRG): candidates are ranked by view angle, not pixels.
    [property: JsonIgnore] EyeTrackerMouse.Targeting.AngularTargets? Angular = null);

internal sealed record GameAim(
    [property: JsonPropertyName("id"), JsonRequired] string Id,
    [property: JsonPropertyName("target_type"), JsonRequired] string TargetType,
    [property: JsonPropertyName("targets"), JsonRequired] GameNode[] Targets)
{
    [JsonIgnore]
    public bool IsSupported => Sts2Profile.IsSupportedAimTarget(TargetType);
}

internal sealed record GameClick(
    [property: JsonPropertyName("screen"), JsonRequired] string Screen,
    [property: JsonPropertyName("btn"), JsonRequired] string Button,
    [property: JsonPropertyName("cursor"), JsonRequired] double[] Cursor,
    [property: JsonPropertyName("node_id")] string? NodeId,
    [property: JsonPropertyName("is_drag")] bool? IsDrag = null);

/// <summary>Slay the Spire 2: UI snapshots and clicks from mod/Sts2GazeBridge.</summary>
internal sealed class Sts2Profile : IGameProfile
{
    public const string ProfileId = "sts2";
    public const int DefaultPort = 47321;

    public string Id => ProfileId;
    public string DisplayName => "Slay the Spire 2";
    public string ProcessName => "SlayTheSpire2";
    public int Port => DefaultPort;
    public int? ReturnPort => null;
    public GameInteractionMode Interaction => GameInteractionMode.UiClickSelection;
    public bool ListenerAvailable => true;
    public string Description =>
        "The Slay the Spire 2 mod sends screens and UI targets over localhost UDP. " +
        "Gaze selection highlights a target, and a hotkey clicks it.";

    /// <summary>Card target types the selection can act on.</summary>
    public static bool IsSupportedAimTarget(string targetType) =>
        targetType is "AnyEnemy" or "None" or "Self" or "AllEnemies" or "RandomEnemy" or "AllAllies";

    public object ParseMessage(string kind, JsonElement root)
    {
        switch (kind)
        {
            case "ui":
                GameSnapshot snapshot = root.Deserialize<GameSnapshot>() ?? throw new JsonException("Missing snapshot.");
                Validate(snapshot);
                return snapshot;
            case "click":
                GameClick click = root.Deserialize<GameClick>() ?? throw new JsonException("Missing click.");
                Validate(click);
                return click;
            default:
                throw new JsonException("Unknown message kind.");
        }
    }

    internal static void Validate(GameSnapshot snapshot)
    {
        if (string.IsNullOrWhiteSpace(snapshot.Screen) || snapshot.Window is null ||
            snapshot.Window.Width <= 0 || snapshot.Window.Height <= 0 ||
            !double.IsFinite(snapshot.Window.Scale) || snapshot.Window.Scale <= 0 ||
            snapshot.Nodes is null || snapshot.Nodes.Length > 1000)
            throw new JsonException("Invalid snapshot, window or node count.");
        if (snapshot.Aim is GameAim aim &&
            (string.IsNullOrWhiteSpace(aim.Id) || string.IsNullOrWhiteSpace(aim.TargetType) ||
             aim.Targets is null || aim.Targets.Length > 1000))
            throw new JsonException("Invalid aiming state or target count.");
        foreach (GameNode? node in snapshot.Nodes.Concat(snapshot.Aim?.Targets ?? []))
        {
            if (node is null || string.IsNullOrWhiteSpace(node.Id) || string.IsNullOrWhiteSpace(node.Class) ||
                node.Rect is not { Length: 4 } || node.Rect.Any(value => !double.IsFinite(value)) ||
                node.Rect[2] <= 0 || node.Rect[3] <= 0 ||
                (node.Flags is JsonElement flags && flags.ValueKind != JsonValueKind.Object))
                throw new JsonException("Invalid node or rectangle.");
        }
    }

    internal static void Validate(GameClick click)
    {
        if (string.IsNullOrWhiteSpace(click.Screen) || string.IsNullOrWhiteSpace(click.Button) ||
            click.Cursor is not { Length: 2 } || click.Cursor.Any(value => !double.IsFinite(value)))
            throw new JsonException("Invalid click.");
    }
}
