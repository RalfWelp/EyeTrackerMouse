using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using EyeTrackerMouse.Targeting;

namespace EyeTrackerMouse;

internal sealed record RecordedGameSnapshot(string Kind, long LocalReceiptTicks, GameSnapshot Snapshot);
internal sealed record RecordedGameClick(string Kind, long LocalReceiptTicks, GameClick Click);

internal interface IGameRecordingSource
{
    event Action<RecordedGameSnapshot>? SnapshotReceived;
    event Action<RecordedGameClick>? ClickReceived;
    event Action<RecordedDrgFrame>? DrgFrameReceived;
    event Action<RecordedDrgEvent>? DrgEventReceived;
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
    string? Error,
    DrgFrame? DrgFrame = null,
    DrgEvent? LastDrgEvent = null,
    long DrgEvents = 0,
    DrgHeartbeat? Heartbeat = null,
    IReadOnlyDictionary<string, HeldVisibility>? DrgVisibility = null,
    DrgLockStatus? DrgLock = null);

internal sealed class GameBridge : IDisposable, IGameRecordingSource
{
    public const int DefaultPort = Sts2Profile.DefaultPort;
    public const int ProtocolVersion = 1;
    private readonly UdpClient client;
    private readonly CancellationTokenSource cancellation = new();
    private readonly Task receiveTask;
    private readonly object gate = new();
    private GameBridgeState state = new(null, null, 0, 0, 0, 0, 0, 0, null);
    // Used only by the receive loop.
    private readonly VisibilityHold drgVisibility = new(VisibilityHold.DefaultHold, Stopwatch.Frequency);

    /// <summary>Slay the Spire 2 receiver, as before profiles existed.</summary>
    public GameBridge(int port = DefaultPort) : this(GameProfileRegistry.Sts2, port) { }

    /// <param name="port">Overrides the profile port; 0 picks a free port (tests).</param>
    public GameBridge(IGameProfile profile, int? port = null)
    {
        if (!profile.ListenerAvailable)
            throw new InvalidOperationException($"The {profile.DisplayName} profile has no game listener yet.");
        Profile = profile;
        client = new UdpClient(new IPEndPoint(IPAddress.Loopback, port ?? profile.Port));
        Port = ((IPEndPoint)client.Client.LocalEndPoint!).Port;
        receiveTask = ReceiveAsync();
    }

    public IGameProfile Profile { get; }

    /// <summary>
    /// Sends a command to the game on the profile's return port (DRG: lock, release).
    /// False if the profile has none or the send failed; UDP gives no delivery guarantee.
    /// </summary>
    public bool SendToGame(string json)
    {
        if (Profile.ReturnPort is not int port) return false;
        try
        {
            byte[] data = System.Text.Encoding.UTF8.GetBytes(json);
            return client.Send(data, data.Length, new IPEndPoint(IPAddress.Loopback, ReturnPortOverride ?? port)) == data.Length;
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
        {
            return false;
        }
    }

    /// <summary>Redirects <see cref="SendToGame"/> (tests).</summary>
    internal int? ReturnPortOverride { get; set; }
    public int Port { get; }
    public GameBridgeState State { get { lock (gate) return state; } }
    public event Action<RecordedGameSnapshot>? SnapshotReceived;
    public event Action<RecordedGameClick>? ClickReceived;
    public event Action<RecordedDrgFrame>? DrgFrameReceived;
    public event Action<RecordedDrgEvent>? DrgEventReceived;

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
                    CheckProtocolVersion(root);
                    switch (Profile.ParseMessage(kind.GetString()!, root))
                    {
                        case GameSnapshot snapshot:
                            lock (gate) state = state with
                            {
                                Snapshot = snapshot, LastSnapshotTicks = now, LastMessageTicks = now,
                                Snapshots = state.Snapshots + 1, Error = null
                            };
                            SnapshotReceived?.Invoke(new RecordedGameSnapshot("gameSnapshot", now, snapshot));
                            break;
                        case GameClick click:
                            lock (gate) state = state with
                            {
                                LastClick = click, LastClickTicks = now, LastMessageTicks = now,
                                Clicks = state.Clicks + 1, Error = null
                            };
                            ClickReceived?.Invoke(new RecordedGameClick("gameClick", now, click));
                            break;
                        case DrgFrame frame:
                            // Short sight-line gaps are bridged; recordings keep the raw frame.
                            IReadOnlyDictionary<string, HeldVisibility> visibility =
                                drgVisibility.Update(DrgProtocol.LineOfSight(frame), now);
                            // The debug snapshot drives the generic overlay, status and element list.
                            GameSnapshot debug = DrgProtocol.ToDebugSnapshot(frame, visibility);
                            lock (gate) state = state with
                            {
                                Snapshot = debug, DrgFrame = frame, DrgVisibility = visibility,
                                LastSnapshotTicks = now, LastMessageTicks = now,
                                Snapshots = state.Snapshots + 1, Error = null
                            };
                            DrgFrameReceived?.Invoke(new RecordedDrgFrame("drgFrame", now, frame));
                            break;
                        case DrgEvent drgEvent:
                            lock (gate) state = state with
                            {
                                LastDrgEvent = drgEvent, LastMessageTicks = now, DrgEvents = state.DrgEvents + 1, Error = null
                            };
                            DrgEventReceived?.Invoke(new RecordedDrgEvent("drgEvent", now, drgEvent));
                            break;
                        case DrgHeartbeat heartbeat:
                            lock (gate) state = state with { Heartbeat = heartbeat, LastMessageTicks = now };
                            break;
                        case DrgLockStatus lockStatus:
                            lock (gate) state = state with { DrgLock = lockStatus, LastMessageTicks = now };
                            break;
                        case DrgDiagnostic:
                            lock (gate) state = state with { LastMessageTicks = now };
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

    /// <summary>
    /// The optional protocol field "v" must be 1 when present. Messages without it (older
    /// Slay the Spire 2 mods) stay valid.
    /// </summary>
    internal static void CheckProtocolVersion(JsonElement root)
    {
        if (root.TryGetProperty("v", out JsonElement version) &&
            (version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int value) || value != ProtocolVersion))
            throw new JsonException("Unsupported protocol version.");
    }

    public void Dispose()
    {
        cancellation.Cancel();
        client.Dispose();
        receiveTask.GetAwaiter().GetResult();
        cancellation.Dispose();
    }
}
