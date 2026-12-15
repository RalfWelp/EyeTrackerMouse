using EyeTrackerMouse;

internal static class TrackingPollerTests
{
    public static void Run()
    {
        long now = 1000;
        var freshness = new TrackingFreshness(-1);
        var poller = new TrackingPoller<string>(freshness, () => now);
        var source = new FakeSource { OnRead = () => now = 1001 };
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }

        source.Observation = new("first", 10, true, true);
        TrackingPollResult<string> first = poller.Poll(source, 500);
        Check(first.State == "first" && first.Sample.Status == TrackingSampleStatus.New &&
              freshness.LastSampleAt == 1001, "Polling did not return the source state or timestamp after reading");
        source.OnRead = null;
        source.Observation = new("lost", -1, false, true);
        Check(poller.Poll(source, 500) is { State: "lost", Sample.Status: TrackingSampleStatus.Lost } &&
              !freshness.IsFresh(now, 500), "Polling did not propagate tracking loss");
        source.Observation = new("disconnected", -1, false, false);
        Check(poller.Poll(source, 500).Sample.Status == TrackingSampleStatus.NotReceiving,
            "Polling did not propagate a missing tracking stream");
        source.Observation = new("recovered", 11, true, true);
        Check(poller.Poll(source, 500).Sample is { Status: TrackingSampleStatus.New, WasFresh: false },
            "Polling did not preserve recovery after tracking loss");
        now += 501;
        Check(poller.Poll(source, 500).Sample.Status == TrackingSampleStatus.Stale,
            "Polling did not detect a stale sample");

        source.Failure = new InvalidOperationException("Source failed");
        try { poller.Poll(source, 500); throw new Exception("Tracking source failure was ignored"); }
        catch (InvalidOperationException ex) when (ReferenceEquals(ex, source.Failure)) { }
        Console.WriteLine("PASS: tracking polling forwards samples, freshness and source failures");
    }

    private sealed class FakeSource : ITrackingPollSource<string>
    {
        public TrackingObservation<string> Observation { get; set; }
        public Action? OnRead { get; set; }
        public Exception? Failure { get; set; }
        public TrackingObservation<string> ReadTrackingSample()
        {
            if (Failure != null) throw Failure;
            OnRead?.Invoke();
            return Observation;
        }
    }
}
