using System.Diagnostics;
using EyeTrackerMouse;

internal static class RecordingSessionTests
{
    public static async Task Run(string directory, GazeRecordingMetadata metadata)
    {
        if (RecordingStartGuard.Check(false, false, false, false, 0, 1000, 100) != null ||
            !RecordingStartGuard.Check(true, false, false, false, 0, 1000, 100)!.Contains("Start listening") ||
            !RecordingStartGuard.Check(true, true, false, false, 0, 1000, 100)!.Contains("Calibrate") ||
            !RecordingStartGuard.Check(true, true, true, false, 0, 1000, 100)!.Contains("fresh gaze") ||
            !RecordingStartGuard.Check(true, true, true, true, 0, 1000, 100)!.Contains("snapshots") ||
            !RecordingStartGuard.Check(true, true, true, true, 799, 1000, 100)!.Contains("snapshots") ||
            RecordingStartGuard.Check(true, true, true, true, 800, 1000, 100) != null)
            throw new Exception("Passive game recording readiness checks failed");

        var source = new FakeGazeSource();
        var game = new FakeGameSource();
        var session = new RecordingSession();
        await session.StartAsync(directory, metadata, source, game, () => true);
        GazeRecorder recorder = session.Active ?? throw new Exception("Recording was not started");
        if (!ReferenceEquals(session.GameSource, game) || !source.HasSubscribers || !game.HasSubscribers)
            throw new Exception("Recording session did not subscribe to both sources");

        source.Sample(new GazeSample("sample", 1, Stopwatch.GetTimestamp(), 1, 1, 10, 20, 10, 20,
            "High", new GazeHeadPoseSample("Medium", 1, 0, 0, 0, null)));
        source.Status(new GazeStatusSample("status", 2, Stopwatch.GetTimestamp(), "ReceivingTrackingData"));
        game.Snapshot(new RecordedGameSnapshot("gameSnapshot", Stopwatch.GetTimestamp(),
            new GameSnapshot("test", new GameWindow(0, 0, 100, 100, 1), [])));
        game.Click(new RecordedGameClick("gameClick", Stopwatch.GetTimestamp(),
            new GameClick("test", "left", [10, 20], null)));

        try
        {
            await session.StartAsync(directory, metadata, source, game, () => true);
            throw new Exception("Starting a second active recording succeeded");
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("already")) { }

        Task stopped = session.StopAsync();
        if (session.Active != null || session.GameSource != null || source.HasSubscribers || game.HasSubscribers)
            throw new Exception("Stopping did not detach the recording sources immediately");
        await stopped;
        await session.StopAsync();
        if (!recorder.IsFinalized || recorder.SamplesWritten != 1 || recorder.StatusChangesWritten != 1 ||
            recorder.GameSnapshotsWritten != 1 || recorder.GameClicksWritten != 1)
            throw new Exception("Recording session did not drain its subscribed events");

        try
        {
            await session.StartAsync(directory, metadata, source, game, () => false);
            throw new Exception("Recording accepted a replaced gaze source");
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("connection changed")) { }
        if (session.Active != null || source.HasSubscribers || game.HasSubscribers)
            throw new Exception("Failed startup retained active recording sources");

        await session.StartAsync(directory, metadata, source, null, () => true);
        if (session.GameSource != null || !source.HasSubscribers || game.HasSubscribers)
            throw new Exception("Gaze-only recording subscribed to a game source");
        await session.StopAsync();

        string invalidDirectory = Path.Combine(directory, "not-a-directory");
        await File.WriteAllTextAsync(invalidDirectory, "test");
        try
        {
            await session.StartAsync(invalidDirectory, metadata, source, game, () => true);
            throw new Exception("Recording accepted a file as its output directory");
        }
        catch (IOException) { }
        if (session.Active != null || source.HasSubscribers || game.HasSubscribers)
            throw new Exception("File error left recording sources subscribed");

        var state = new RecorderState(directory);
        var passiveStates = new List<bool>();
        var controller = new RecordingController(state, passiveStates.Add);
        var transitions = new List<(bool Starting, bool Stopping)>();
        controller.Changed += (_, _) => transitions.Add((controller.Starting, controller.Stopping));
        try
        {
            await controller.StartAsync(metadata, source, null, () => true);
            throw new Exception("Game recording started without its game source");
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("game recording source")) { }
        if (!state.OptionsEnabled || passiveStates.Count != 0)
            throw new Exception("Rejected game recording changed its safety state");
        await controller.StartAsync(metadata, source, game, () => true);
        if (controller.Active == null || state.OptionsEnabled || !passiveStates.SequenceEqual(new[] { true }) ||
            !transitions.Contains((true, false)))
            throw new Exception("Recording controller failed to lock the passive recording");
        source.Status(new GazeStatusSample("status", 3, Stopwatch.GetTimestamp(), "ReceivingTrackingData"));
        Task? reentrantStop = null;
        controller.Changed += (_, _) =>
        {
            if (controller.Stopping && reentrantStop == null) reentrantStop = controller.StopAsync();
        };
        Task controllerStop = controller.StopAsync();
        if (!ReferenceEquals(reentrantStop, controllerStop))
            throw new Exception("A repeated stop did not wait for the pending recording finalization");
        await controllerStop;
        if (controller.Active != null || !state.OptionsEnabled || controller.Stopping ||
            !state.Status.Contains("Recording saved") ||
            !passiveStates.SequenceEqual(new[] { true, false }) || !transitions.Contains((false, true)))
            throw new Exception("Recording controller did not finalize and unlock the session");

        passiveStates.Clear();
        try
        {
            await controller.StartAsync(metadata, source, game, () => false);
            throw new Exception("Recording controller accepted a replaced source");
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("connection changed")) { }
        if (controller.Starting || controller.Active != null || !state.OptionsEnabled ||
            !passiveStates.SequenceEqual(new[] { true, false }))
            throw new Exception("Failed controller start did not restore passive recording state");

        var failingState = new RecorderState(directory);
        var lockTransitions = new List<bool>();
        var failingController = new RecordingController(failingState, active =>
        {
            lockTransitions.Add(active);
            if (active) throw new InvalidOperationException("Passive lock failed");
        });
        try
        {
            await failingController.StartAsync(metadata, source, game, () => true);
            throw new Exception("Recording accepted a failed passive lock");
        }
        catch (InvalidOperationException ex) when (ex.Message == "Passive lock failed") { }
        if (failingController.Starting || failingController.Active != null || !failingState.OptionsEnabled ||
            !lockTransitions.SequenceEqual(new[] { true, false }))
            throw new Exception("Passive-lock failure did not restore controller state");

        var observerState = new RecorderState(directory);
        var observerController = new RecordingController(observerState, _ => { });
        await observerController.StartAsync(metadata, source, game, () => true);
        GazeRecorder observerRecorder = observerController.Active!;
        observerController.Changed += (_, _) =>
        {
            if (observerController.Stopping) throw new InvalidOperationException("Observer failed");
        };
        try
        {
            await observerController.StopAsync();
            throw new Exception("Stop hid an observer error");
        }
        catch (InvalidOperationException ex) when (ex.Message == "Observer failed") { }
        if (!observerRecorder.IsFinalized || observerController.Stopping || !observerState.OptionsEnabled ||
            !observerState.Status.Contains("Recording saved, but a status update failed"))
            throw new Exception("Observer failure interrupted recording finalization");
        Console.WriteLine("PASS: recording session subscriptions, shutdown and source replacement");
    }

    private sealed class FakeGazeSource : IGazeRecordingSource
    {
        public event Action<GazeSample>? SampleReceived;
        public event Action<GazeStatusSample>? StatusChanged;
        public bool HasSubscribers => SampleReceived != null || StatusChanged != null;
        public void Sample(GazeSample sample) => SampleReceived?.Invoke(sample);
        public void Status(GazeStatusSample sample) => StatusChanged?.Invoke(sample);
    }

    private sealed class FakeGameSource : IGameRecordingSource
    {
        public event Action<RecordedGameSnapshot>? SnapshotReceived;
        public event Action<RecordedGameClick>? ClickReceived;
        public event Action<RecordedDrgFrame>? DrgFrameReceived;
        public event Action<RecordedDrgEvent>? DrgEventReceived;
        public bool HasSubscribers => SnapshotReceived != null || ClickReceived != null ||
            DrgFrameReceived != null || DrgEventReceived != null;
        public void Snapshot(RecordedGameSnapshot sample) => SnapshotReceived?.Invoke(sample);
        public void Click(RecordedGameClick sample) => ClickReceived?.Invoke(sample);
    }
}
