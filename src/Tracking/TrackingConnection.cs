namespace EyeTrackerMouse;

internal sealed class TrackingConnection<TClient>(Func<Rectangle, TClient> createClient) : IDisposable
    where TClient : class, IDisposable
{
    private bool disposed;

    public TClient? Current { get; private set; }
    public Rectangle Bounds { get; private set; }

    public void Connect(Rectangle bounds)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (Current != null) throw new InvalidOperationException("The tracking client is already connected.");
        Bounds = bounds;
        Current = createClient(bounds);
    }

    public TClient? Detach()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        TClient? client = Current;
        Current = null;
        return client;
    }

    public void Disconnect() => Detach()?.Dispose();

    public void Dispose()
    {
        if (disposed) return;
        Disconnect();
        disposed = true;
    }
}
