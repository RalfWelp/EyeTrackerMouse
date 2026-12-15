using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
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
    [property: JsonPropertyName("aim")] GameAim? Aim = null);

internal sealed record GameAim(
    [property: JsonPropertyName("id"), JsonRequired] string Id,
    [property: JsonPropertyName("target_type"), JsonRequired] string TargetType,
    [property: JsonPropertyName("targets"), JsonRequired] GameNode[] Targets)
{
    [JsonIgnore]
    public bool IsSupported => TargetType is "AnyEnemy" or "None" or "Self" or
        "AllEnemies" or "RandomEnemy" or "AllAllies";
}

internal sealed record GameClick(
    [property: JsonPropertyName("screen"), JsonRequired] string Screen,
    [property: JsonPropertyName("btn"), JsonRequired] string Button,
    [property: JsonPropertyName("cursor"), JsonRequired] double[] Cursor,
    [property: JsonPropertyName("node_id")] string? NodeId,
    [property: JsonPropertyName("is_drag")] bool? IsDrag = null);

internal sealed record RecordedGameSnapshot(string Kind, long LocalReceiptTicks, GameSnapshot Snapshot);
internal sealed record RecordedGameClick(string Kind, long LocalReceiptTicks, GameClick Click);

internal interface IGameRecordingSource
{
    event Action<RecordedGameSnapshot>? SnapshotReceived;
    event Action<RecordedGameClick>? ClickReceived;
}

internal sealed record GameBridgeState(
    GameSnapshot? Snapshot,
    GameClick? LastClick,
    long LastSnapshotTicks,
    long LastMessageTicks,
    long LastClickTicks,
    long Snapshots,
    long Clicks,
    long InvalidMessages,
    string? Error);

internal sealed class GameBridge : IDisposable, IGameRecordingSource
{
    public const int DefaultPort = 47321;
    private readonly UdpClient client;
    private readonly CancellationTokenSource cancellation = new();
    private readonly Task receiveTask;
    private readonly object gate = new();
    private GameBridgeState state = new(null, null, 0, 0, 0, 0, 0, 0, null);

    public GameBridge(int port = DefaultPort)
    {
        client = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));
        Port = ((IPEndPoint)client.Client.LocalEndPoint!).Port;
        receiveTask = ReceiveAsync();
    }

    public int Port { get; }
    public GameBridgeState State { get { lock (gate) return state; } }
    public event Action<RecordedGameSnapshot>? SnapshotReceived;
    public event Action<RecordedGameClick>? ClickReceived;

    private async Task ReceiveAsync()
    {
        try
        {
            while (true)
            {
                UdpReceiveResult packet = await client.ReceiveAsync(cancellation.Token).ConfigureAwait(false);
                long now = Stopwatch.GetTimestamp();
                try
                {
                    using JsonDocument document = JsonDocument.Parse(packet.Buffer);
                    JsonElement root = document.RootElement;
                    if (root.ValueKind != JsonValueKind.Object ||
                        !root.TryGetProperty("k", out JsonElement kind) || kind.ValueKind != JsonValueKind.String)
                        throw new JsonException("Missing message kind.");
                    switch (kind.GetString())
                    {
                        case "ui":
                            GameSnapshot snapshot = root.Deserialize<GameSnapshot>() ?? throw new JsonException("Missing snapshot.");
                            Validate(snapshot);
                            lock (gate) state = state with
                            {
                                Snapshot = snapshot, LastSnapshotTicks = now, LastMessageTicks = now,
                                Snapshots = state.Snapshots + 1, Error = null
                            };
                            SnapshotReceived?.Invoke(new RecordedGameSnapshot("gameSnapshot", now, snapshot));
                            break;
                        case "click":
                            GameClick click = root.Deserialize<GameClick>() ?? throw new JsonException("Missing click.");
                            Validate(click);
                            lock (gate) state = state with
                            {
                                LastClick = click, LastClickTicks = now, LastMessageTicks = now,
                                Clicks = state.Clicks + 1, Error = null
                            };
                            ClickReceived?.Invoke(new RecordedGameClick("gameClick", now, click));
                            break;
                        default:
                            throw new JsonException("Unknown message kind.");
                    }
                }
                catch (Exception ex) when (ex is JsonException or NotSupportedException)
                {
                    lock (gate) state = state with { InvalidMessages = state.InvalidMessages + 1, Error = ex.Message };
                }
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (ObjectDisposedException) when (cancellation.IsCancellationRequested) { }
        catch (SocketException ex)
        {
            lock (gate) state = state with { Error = $"UDP receiver stopped: {ex.Message}" };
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

    public void Dispose()
    {
        cancellation.Cancel();
        client.Dispose();
        receiveTask.GetAwaiter().GetResult();
        cancellation.Dispose();
    }
}
