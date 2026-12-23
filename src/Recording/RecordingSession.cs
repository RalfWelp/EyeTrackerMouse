namespace EyeTrackerMouse;

internal sealed class RecordingSession
{
    private IGazeRecordingSource? gazeSource;
    private IGameRecordingSource? gameSource;
    private bool starting;
    private Task? stopTask;

    public GazeRecorder? Active { get; private set; }
    public IGameRecordingSource? GameSource => gameSource;

    public async Task StartAsync(string directory, GazeRecordingMetadata metadata,
        IGazeRecordingSource source, IGameRecordingSource? game, Func<bool> sourceIsCurrent)
    {
        if (starting || Active != null || stopTask is { IsCompleted: false })
            throw new InvalidOperationException("A recording is already starting, active, or stopping.");
        starting = true;
        try
        {
            GazeRecorder recorder = await GazeRecorder.StartAsync(directory, metadata);
            if (!sourceIsCurrent())
            {
                await recorder.StopAsync();
                throw new InvalidOperationException("Beam connection changed while the recording was starting.");
            }
            Active = recorder;
            gazeSource = source;
            gameSource = game;
            source.SampleReceived += recorder.RecordSample;
            source.StatusChanged += recorder.RecordStatus;
            if (game != null)
            {
                game.SnapshotReceived += recorder.RecordGameSnapshot;
                game.ClickReceived += recorder.RecordGameClick;
                game.DrgFrameReceived += recorder.RecordDrgFrame;
                game.DrgEventReceived += recorder.RecordDrgEvent;
            }
        }
        finally { starting = false; }
    }

    public Task StopAsync()
    {
        if (starting) throw new InvalidOperationException("Wait for the recording to finish starting before stopping.");
        if (stopTask is { IsCompleted: false }) return stopTask;
        if (Active is not GazeRecorder recorder) return Task.CompletedTask;
        Active = null;
        if (gazeSource != null)
        {
            gazeSource.SampleReceived -= recorder.RecordSample;
            gazeSource.StatusChanged -= recorder.RecordStatus;
        }
        if (gameSource != null)
        {
            gameSource.SnapshotReceived -= recorder.RecordGameSnapshot;
            gameSource.ClickReceived -= recorder.RecordGameClick;
            gameSource.DrgFrameReceived -= recorder.RecordDrgFrame;
            gameSource.DrgEventReceived -= recorder.RecordDrgEvent;
        }
        gazeSource = null;
        gameSource = null;
        stopTask = recorder.StopAsync();
        return stopTask;
    }
}
