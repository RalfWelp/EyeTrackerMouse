namespace EyeTrackerMouse;

internal enum TrackingConnectionStatus { Disconnected, Connected, Faulted }

internal sealed class TrackingConnectionDisplayState
{
    private TrackingConnectionStatus status;

    public event EventHandler? Changed;

    public TrackingConnectionStatus Status => status;

    public bool Connected => status == TrackingConnectionStatus.Connected;
    public bool Faulted => status == TrackingConnectionStatus.Faulted;

    public void SetDisconnected() => Set(TrackingConnectionStatus.Disconnected);
    public void SetConnected() => Set(TrackingConnectionStatus.Connected);
    public void SetFaulted() => Set(TrackingConnectionStatus.Faulted);

    private void Set(TrackingConnectionStatus value)
    {
        if (status == value) return;
        status = value;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
