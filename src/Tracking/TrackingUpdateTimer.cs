using System.Windows.Threading;

namespace EyeTrackerMouse;

internal sealed class TrackingUpdateTimer : IDisposable
{
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(20) };
    private bool disposed;

    public TrackingUpdateTimer() => timer.Tick += OnTick;

    public event EventHandler? Tick;

    public int Interval
    {
        get => (int)timer.Interval.TotalMilliseconds;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (value <= 0) throw new ArgumentOutOfRangeException(nameof(value));
            timer.Interval = TimeSpan.FromMilliseconds(value);
        }
    }

    public void Start()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        timer.Start();
    }

    public void Stop() => timer.Stop();

    private void OnTick(object? sender, EventArgs e) => Tick?.Invoke(this, e);

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        timer.Stop();
        timer.Tick -= OnTick;
        Tick = null;
    }
}
