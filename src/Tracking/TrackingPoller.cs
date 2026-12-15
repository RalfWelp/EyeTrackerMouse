namespace EyeTrackerMouse;

internal readonly record struct TrackingObservation<TState>(
    TState State, double Timestamp, bool Valid, bool Receiving);

internal interface ITrackingPollSource<TState>
{
    TrackingObservation<TState> ReadTrackingSample();
}

internal readonly record struct TrackingPollResult<TState>(TState State, TrackingSampleResult Sample);

internal sealed class TrackingPoller<TState>(TrackingFreshness freshness, Func<long> timestamp)
{
    public TrackingPollResult<TState> Poll(ITrackingPollSource<TState> source, int timeoutMs)
    {
        TrackingObservation<TState> observation = source.ReadTrackingSample();
        TrackingSampleResult sample = freshness.Inspect(observation.Timestamp, observation.Valid,
            observation.Receiving, timestamp(), timeoutMs);
        return new(observation.State, sample);
    }
}
