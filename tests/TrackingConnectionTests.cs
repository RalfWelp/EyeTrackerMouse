using System.Drawing;
using EyeTrackerMouse;

internal static class TrackingConnectionTests
{
    public static void Run()
    {
        var clients = new List<FakeClient>();
        bool fail = false;
        using var connection = new TrackingConnection<FakeClient>(bounds =>
        {
            if (fail) throw new InvalidOperationException("Connection failed");
            var client = new FakeClient(bounds);
            clients.Add(client);
            return client;
        });
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }

        var firstBounds = new Rectangle(-1920, 0, 3840, 1080);
        connection.Connect(firstBounds);
        FakeClient first = clients.Single();
        Check(ReferenceEquals(connection.Current, first) && connection.Bounds == firstBounds &&
              first.Bounds == firstBounds, "Tracking connection did not retain the client and bounds");
        try { connection.Connect(firstBounds); throw new Exception("Duplicate connection was accepted"); }
        catch (InvalidOperationException ex) when (ex.Message.Contains("already connected")) { }
        Check(ReferenceEquals(connection.Detach(), first) && connection.Current == null && first.DisposeCount == 0,
            "Detaching tracking must transfer ownership without stopping the client");

        fail = true;
        try { connection.Connect(firstBounds); throw new Exception("Failed connection was accepted"); }
        catch (InvalidOperationException ex) when (ex.Message == "Connection failed") { }
        Check(connection.Current == null, "A failed tracking connection left a client attached");
        fail = false;
        var nextBounds = new Rectangle(0, 0, 1920, 1080);
        connection.Connect(nextBounds);
        FakeClient second = clients[1];
        first.Dispose();
        Check(first.DisposeCount == 1 && second.DisposeCount == 0 && connection.Bounds == nextBounds,
            "Disposing a detached client affected the replacement connection");
        connection.Disconnect();
        connection.Disconnect();
        Check(second.DisposeCount == 1 && connection.Current == null,
            "Disconnect did not release the active tracking client exactly once");
        connection.Connect(nextBounds);
        FakeClient third = clients[2];
        connection.Dispose();
        connection.Dispose();
        Check(third.DisposeCount == 1 && connection.Current == null,
            "Disposing tracking connection did not release its client");
        try { connection.Connect(nextBounds); throw new Exception("Disposed connection accepted a client"); }
        catch (ObjectDisposedException) { }
        Console.WriteLine("PASS: tracking connection lifecycle, failure and ownership transfer");
    }

    private sealed class FakeClient(Rectangle bounds) : IDisposable
    {
        public Rectangle Bounds { get; } = bounds;
        public int DisposeCount { get; private set; }
        public void Dispose() => DisposeCount++;
    }
}
