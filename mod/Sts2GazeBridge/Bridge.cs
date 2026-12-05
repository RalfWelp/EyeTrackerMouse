using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Channels;
using Godot;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;

namespace Sts2GazeBridge;

internal sealed class Bridge
{
    private const int Port = 47321;
    private const int MaxDatagramBytes = 65507;
    private readonly SceneTree tree;
    private readonly Channel<object> messages = Channel.CreateBounded<object>(new BoundedChannelOptions(256)
    {
        FullMode = BoundedChannelFullMode.Wait, SingleReader = true, SingleWriter = true
    });
    private readonly Task sender;
    private long nextSnapshot;
    private long nextErrorReport;
    private long nextSenderErrorReport;
    private long dropped;

    public Bridge(SceneTree tree)
    {
        this.tree = tree;
        sender = Task.Run(SendAsync);
        _ = sender.ContinueWith(task =>
            Console.Error.WriteLine($"Gaze Bridge sender stopped: {task.Exception}"),
            CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    public void OnProcessFrame()
    {
        long now = Stopwatch.GetTimestamp();
        if (now < nextSnapshot) return;
        nextSnapshot = now + Stopwatch.Frequency / 10;
        try
        {
            Window window = tree.Root;
            Vector2I position = DisplayServer.WindowGetPosition(window.GetWindowId());
            Vector2I size = DisplayServer.WindowGetSize(window.GetWindowId());
            float scale = window.GetFinalTransform().Scale.X;
            if (size.X <= 0 || size.Y <= 0 || !float.IsFinite(scale) || scale <= 0)
                throw new InvalidOperationException("The game window has no valid size or scale.");

            var elements = new List<BridgeNode>();
            var pending = new Stack<Node>();
            pending.Push(window);
            while (pending.TryPop(out Node? node))
            {
                if (node is NClickableControl control && control.IsVisibleInTree() &&
                    control.GetViewport() == window && control.Size.X > 0 && control.Size.Y > 0)
                {
                    if (elements.Count == 1000)
                        throw new InvalidOperationException("The snapshot exceeds the receiver's 1000-element limit.");
                    double[] rect = GetScreenRect(control, position);
                    Control? hovered = window.GuiGetHoveredControl();
                    elements.Add(new BridgeNode(Id(control), control.GetType().Name, rect,
                        control.ZIndex, control.IsEnabled,
                        hovered == control || (hovered != null && control.IsAncestorOf(hovered))));
                }
                foreach (Node child in node.GetChildren()) pending.Push(child);
            }

            Enqueue(new BridgeSnapshot("ui", ScreenName(),
                new BridgeWindow(position.X, position.Y, size.X, size.Y, scale), elements));
        }
        catch (Exception ex)
        {
            ReportCallbackError("snapshot", ex);
        }
    }

    public void RecordClick(NClickableControl control, InputEvent inputEvent)
    {
        try
        {
            if (inputEvent is not InputEventMouseButton mouse || mouse.ButtonIndex != MouseButton.Left ||
                mouse.Pressed || mouse.Canceled || !control.IsEnabled ||
                !control.IsInsideTree() || !control.IsVisibleInTree())
                return;
            Vector2I position = DisplayServer.MouseGetPosition();
            Enqueue(new BridgeClick("click", ScreenName(), "left",
                [position.X, position.Y], Id(control)));
        }
        catch (Exception ex)
        {
            ReportCallbackError("click", ex);
        }
    }

    private string ScreenName() =>
        ActiveScreenContext.Instance?.GetCurrentScreen()?.GetType().Name ??
        tree.CurrentScene?.Name.ToString() ?? "unknown";

    private static string Id(Node node) => node.GetInstanceId().ToString();

    private static double[] GetScreenRect(Control control, Vector2I windowPosition)
    {
        Transform2D transform = control.GetViewport().GetScreenTransform() * control.GetGlobalTransformWithCanvas();
        Vector2 a = transform * Vector2.Zero;
        Vector2 b = transform * new Vector2(control.Size.X, 0);
        Vector2 c = transform * new Vector2(0, control.Size.Y);
        Vector2 d = transform * control.Size;
        float left = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X));
        float right = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X));
        float top = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
        float bottom = Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y));
        return [windowPosition.X + left, windowPosition.Y + top, right - left, bottom - top];
    }

    private void Enqueue(object message)
    {
        if (messages.Writer.TryWrite(message)) return;
        dropped++;
        if ((dropped & (dropped - 1)) == 0)
            GD.PushWarning($"Gaze Bridge: {dropped} messages dropped because the sender queue is full or closed.");
    }

    private async Task SendAsync()
    {
        using var udp = new UdpClient();
        var endpoint = new IPEndPoint(IPAddress.Loopback, Port);
        await foreach (object message in messages.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            try
            {
                byte[] data = JsonSerializer.SerializeToUtf8Bytes(message);
                if (data.Length > MaxDatagramBytes)
                {
                    ReportSenderError($"message exceeds UDP limit ({data.Length} bytes); not sent.");
                    continue;
                }
                await udp.SendAsync(data, endpoint).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is SocketException or IOException or JsonException or NotSupportedException)
            {
                ReportSenderError($"failed to send message: {ex.Message}");
            }
        }
    }

    private void ReportSenderError(string message)
    {
        long now = Stopwatch.GetTimestamp();
        if (now < nextSenderErrorReport) return;
        nextSenderErrorReport = now + Stopwatch.Frequency * 5;
        Console.Error.WriteLine($"Gaze Bridge: {message}");
    }

    private void ReportCallbackError(string operation, Exception ex)
    {
        long now = Stopwatch.GetTimestamp();
        if (now < nextErrorReport) return;
        nextErrorReport = now + Stopwatch.Frequency * 5;
        GD.PushError($"Gaze Bridge {operation} failed: {ex}");
    }

    public void Stop()
    {
        tree.ProcessFrame -= OnProcessFrame;
        messages.Writer.TryComplete();
    }
}
