using Eyeware.BeamEyeTracker;
using System.Diagnostics;
using BeamPoint = Eyeware.BeamEyeTracker.Point;

namespace EyeTrackerMouse;

internal sealed class BeamTrackingClient : IDisposable, IGazeRecordingSource, ITrackingPollSource<UserState>
{
    private readonly API api;
    private readonly BeamTrackingListener listener;
    private readonly object stateGate = new();
    private readonly object callbackGate = new();
    private UserState latestState = UserState.Create();
    private int receptionStatus;
    private long sequence;
    private Exception? callbackFailure;

    public event Action<GazeSample>? SampleReceived;
    public event Action<GazeStatusSample>? StatusChanged;

    public BeamTrackingClient(Rectangle bounds)
    {
        var viewport = new ViewportGeometry(
            new BeamPoint(bounds.Left, bounds.Top),
            new BeamPoint(bounds.Right - 1, bounds.Bottom - 1));
        api = new API("Gaze mouse prototype", viewport);
        listener = new BeamTrackingListener(this);
        try
        {
            api.StartReceivingTrackingDataOnListener(listener);
        }
        catch
        {
            listener.Dispose();
            api.Dispose();
            throw;
        }
    }

    public TrackingDataReceptionStatus ReceptionStatus =>
        (TrackingDataReceptionStatus)Volatile.Read(ref receptionStatus);

    public UserState GetLatestUserState()
    {
        lock (stateGate) return latestState;
    }

    public Exception? CallbackFailure => Volatile.Read(ref callbackFailure);

    public TrackingObservation<UserState> ReadTrackingSample()
    {
        UserState state = GetLatestUserState();
        if (CallbackFailure is Exception failure)
            throw new InvalidOperationException($"Beam listener failed: {failure.Message}", failure);
        bool valid = state.TimestampInSeconds != Constants.NullDataTimestamp &&
            state.UnifiedScreenGaze.Confidence != TrackingConfidence.LostTracking;
        bool receiving = valid || ReceptionStatus == TrackingDataReceptionStatus.ReceivingTrackingData;
        return new(state, state.TimestampInSeconds, valid, receiving);
    }

    public void Dispose()
    {
        listener.Dispose();
        api.Dispose();
    }

    private void OnReceptionStatusChanged(TrackingDataReceptionStatus status)
    {
        lock (callbackGate)
        {
            int previous = Interlocked.Exchange(ref receptionStatus, (int)status);
            if (previous == (int)status) return;
            var sample = new GazeStatusSample(
                "status", Interlocked.Increment(ref sequence), Stopwatch.GetTimestamp(), status.ToString());
            var handlers = StatusChanged;
            if (handlers == null) return;
            foreach (Action<GazeStatusSample> handler in handlers.GetInvocationList())
            {
                try { handler(sample); }
                catch (Exception ex) { Volatile.Write(ref callbackFailure, ex); }
            }
        }
    }

    private void OnTrackingStateSetUpdate(TrackingStateSet stateSet, double sdkTimestamp)
    {
        lock (callbackGate)
        {
            try
            {
                UserState state = stateSet.UserState;
                var gaze = state.UnifiedScreenGaze;
                var head = state.HeadPose;
                float[]? rotation = head.RotationFromHcsToWcs is { Length: 9 } matrix
                    ? (float[])matrix.Clone()
                    : null;
                var sample = new GazeSample(
                    "sample",
                    Interlocked.Increment(ref sequence),
                    Stopwatch.GetTimestamp(),
                    sdkTimestamp,
                    state.TimestampInSeconds,
                    gaze.PointOfRegard.X,
                    gaze.PointOfRegard.Y,
                    gaze.UnboundedPointOfRegard.X,
                    gaze.UnboundedPointOfRegard.Y,
                    gaze.Confidence.ToString(),
                    new GazeHeadPoseSample(
                        head.Confidence.ToString(),
                        head.TrackSessionUid,
                        head.TranslationFromHcsToWcs.X,
                        head.TranslationFromHcsToWcs.Y,
                        head.TranslationFromHcsToWcs.Z,
                        rotation));

                lock (stateGate) latestState = state;
                var handlers = SampleReceived;
                if (handlers == null) return;
                foreach (Action<GazeSample> handler in handlers.GetInvocationList())
                {
                    try { handler(sample); }
                    catch (Exception ex) { Volatile.Write(ref callbackFailure, ex); }
                }
            }
            catch (Exception ex)
            {
                Volatile.Write(ref callbackFailure, ex);
            }
        }
    }

    private sealed class BeamTrackingListener(BeamTrackingClient owner) : TrackingListener
    {
        public override void OnTrackingDataReceptionStatusChanged(TrackingDataReceptionStatus status)
        {
            try { owner.OnReceptionStatusChanged(status); }
            catch (Exception ex) { Volatile.Write(ref owner.callbackFailure, ex); }
        }

        public override void OnTrackingStateSetUpdate(TrackingStateSet trackingStateSet, double timestamp) =>
            owner.OnTrackingStateSetUpdate(trackingStateSet, timestamp);
    }
}
