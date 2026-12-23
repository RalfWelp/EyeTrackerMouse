namespace EyeTrackerMouse;

internal sealed class RecordingController(RecorderState state, Action<bool> setPassiveRecording)
{
    private readonly RecordingSession session = new();
    private Task? stopTask;
    private bool starting;
    private bool stopping;

    public event EventHandler? Changed;
    public bool Starting => starting;
    public bool Stopping => stopping;
    public GazeRecorder? Active => session.Active;
    public IGameRecordingSource? GameSource => session.GameSource;

    public Task StartAsync(GazeRecordingMetadata metadata, IGazeRecordingSource source,
        IGameRecordingSource? game, Func<bool> sourceIsCurrent)
    {
        if (starting || stopping || Active != null)
            throw new InvalidOperationException("A recording is already starting, active, or stopping.");
        if (state.IncludeGame != (game != null))
            throw new InvalidOperationException("The selected game recording source is no longer available.");
        starting = true;
        return StartCoreAsync(metadata, source, game, sourceIsCurrent);
    }

    private async Task StartCoreAsync(GazeRecordingMetadata metadata, IGazeRecordingSource source,
        IGameRecordingSource? game, Func<bool> sourceIsCurrent)
    {
        try
        {
            state.OptionsEnabled = false;
            setPassiveRecording(game != null);
            Changed?.Invoke(this, EventArgs.Empty);
            await session.StartAsync(state.Directory, metadata, source, game, sourceIsCurrent);
            GazeRecorder recorder = Active ?? throw new InvalidOperationException("Recording did not start.");
            state.Status = $"Recording started. File: {recorder.CurrentPath}";
        }
        finally
        {
            starting = false;
            if (Active == null)
            {
                state.OptionsEnabled = true;
                setPassiveRecording(false);
            }
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public Task StopAsync()
    {
        if (starting) throw new InvalidOperationException("Wait for the recording to finish starting before stopping.");
        if (stopping) return stopTask!;
        if (Active is not GazeRecorder recorder) return Task.CompletedTask;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        stopTask = completion.Task;
        stopping = true;
        _ = CompleteStopAsync(recorder, completion);
        return completion.Task;
    }

    private async Task CompleteStopAsync(GazeRecorder recorder, TaskCompletionSource completion)
    {
        try
        {
            await StopCoreAsync(recorder);
            completion.SetResult();
        }
        catch (Exception ex)
        {
            completion.SetException(ex);
        }
    }

    private async Task StopCoreAsync(GazeRecorder recorder)
    {
        try
        {
            Task stop = session.StopAsync();
            try { Changed?.Invoke(this, EventArgs.Empty); }
            finally { await stop; }
            state.Status = $"Recording saved. Samples: {recorder.SamplesWritten}; status changes: " +
                $"{recorder.StatusChangesWritten}; game snapshots: {recorder.GameSnapshotsWritten}; " +
                $"game clicks: {recorder.GameClicksWritten}; DRG frames: {recorder.DrgFramesWritten}; " +
                $"DRG events: {recorder.DrgEventsWritten}; dropped entries: {recorder.DroppedEntries}.\n{recorder.CurrentPath}";
        }
        catch (Exception ex)
        {
            state.Status = recorder.IsFinalized
                ? $"Recording saved, but a status update failed.\n{recorder.CurrentPath}\n{ex.Message}"
                : $"Recording could not be finalized; partial file retained.\n{recorder.CurrentPath}\n{ex.Message}";
            throw;
        }
        finally
        {
            stopping = false;
            stopTask = null;
            if (Active == null)
            {
                state.OptionsEnabled = true;
                setPassiveRecording(false);
            }
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
