namespace EyeTrackerMouse;

internal enum TrackingConnectionStatus { Disconnected, Connected, Faulted }

internal sealed class TrackingConnectionDisplayState
{
    public TrackingConnectionStatus Status { get; private set; }

    public bool Connected => Status == TrackingConnectionStatus.Connected;
    public bool Faulted => Status == TrackingConnectionStatus.Faulted;

    public void SetDisconnected() => Status = TrackingConnectionStatus.Disconnected;
    public void SetConnected() => Status = TrackingConnectionStatus.Connected;
    public void SetFaulted() => Status = TrackingConnectionStatus.Faulted;
}
