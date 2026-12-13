using System.Diagnostics;
using System.Runtime.InteropServices;

namespace EyeTrackerMouse;

internal sealed class TimedMouseClick : IDisposable
{
    internal const int HoldMilliseconds = 100;
    private readonly object sync = new();
    private readonly Func<bool, bool, bool> send;
    private readonly Action<string> reportError;
    private readonly System.Threading.Timer timer;
    private bool pressed;
    private bool rightButton;
    private bool disposed;
    private long releaseAt;

    public TimedMouseClick(Func<bool, bool, bool> send, Action<string> reportError)
    {
        this.send = send;
        this.reportError = reportError;
        timer = new System.Threading.Timer(ReleaseWhenDue, null, Timeout.Infinite, Timeout.Infinite);
    }

    public bool IsPressed
    {
        get { lock (sync) return pressed; }
    }

    public bool TryStart(bool right, out string error)
    {
        lock (sync)
        {
            if (disposed || pressed)
            {
                error = "A target click is already in progress or unavailable.";
                return false;
            }
            if (!send(right, true))
            {
                error = $"Windows could not press the mouse button (error {Marshal.GetLastWin32Error()}).";
                return false;
            }
            pressed = true;
            rightButton = right;
            releaseAt = Stopwatch.GetTimestamp() + Stopwatch.Frequency * HoldMilliseconds / 1000;
            timer.Change(HoldMilliseconds, Timeout.Infinite);
            error = "";
            return true;
        }
    }

    public bool Release(out string error)
    {
        lock (sync)
        {
            if (disposed)
            {
                error = "";
                return true;
            }
            timer.Change(Timeout.Infinite, Timeout.Infinite);
            return ReleaseLocked(out error);
        }
    }

    private bool ReleaseLocked(out string error)
    {
        error = "";
        if (!pressed) return true;
        if (send(rightButton, false))
        {
            pressed = false;
            return true;
        }
        int releaseError = Marshal.GetLastWin32Error();
        bool released = send(rightButton, false);
        if (released) pressed = false;
        error = released
            ? $"Windows could not initially release the mouse button (error {releaseError}); it was released on retry."
            : $"Windows could not release the mouse button (error {releaseError}). Use a physical mouse to release it.";
        return false;
    }

    private void ReleaseWhenDue(object? state)
    {
        string error;
        lock (sync)
        {
            if (disposed || !pressed) return;
            long remaining = releaseAt - Stopwatch.GetTimestamp();
            if (remaining > 0)
            {
                timer.Change((int)Math.Ceiling(remaining * 1000.0 / Stopwatch.Frequency), Timeout.Infinite);
                return;
            }
            if (ReleaseLocked(out error)) return;
        }
        reportError(error);
    }

    public void Dispose()
    {
        string error;
        lock (sync)
        {
            if (disposed) return;
            disposed = true;
            timer.Dispose();
            if (ReleaseLocked(out error)) return;
        }
        reportError(error);
    }
}
