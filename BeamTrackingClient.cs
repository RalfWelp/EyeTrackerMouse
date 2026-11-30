using Eyeware.BeamEyeTracker;
using BeamPoint = Eyeware.BeamEyeTracker.Point;

namespace EyeTrackerMouse;

internal sealed class BeamTrackingClient : IDisposable
{
    private readonly API api;

    public BeamTrackingClient(Rectangle bounds)
    {
        var viewport = new ViewportGeometry(
            new BeamPoint(bounds.Left, bounds.Top),
            new BeamPoint(bounds.Right - 1, bounds.Bottom - 1));
        api = new API("Gaze mouse prototype", viewport);
    }

    public TrackingDataReceptionStatus ReceptionStatus => api.GetTrackingDataReceptionStatus();

    public UserState GetLatestUserState() => api.GetLatestTrackingStateSet().UserState;

    public void Dispose() => api.Dispose();
}
