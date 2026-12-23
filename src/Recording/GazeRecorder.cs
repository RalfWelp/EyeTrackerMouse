using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using EyeTrackerMouse.Targeting;

namespace EyeTrackerMouse;

internal sealed record GazeRecordingMetadata(
    string Kind,
    int SchemaVersion,
    string SessionId,
    DateTimeOffset StartedAt,
    long StopwatchFrequency,
    long LocalStartTicks,
    string InitialReceptionStatus,
    Rectangle ScreenBounds,
    AppSettings Settings,
    CalibrationModel? Calibration,
    DriftVariant? SelectedDriftVariant = null,
    string? GameProfile = null);

internal sealed record GazeRecordingSummary(
    string Kind,
    string SessionId,
    DateTimeOffset EndedAt,
    long SamplesWritten,
    long StatusChangesWritten,
    long DroppedEntries,
    double? DurationSeconds,
    double? AverageSampleRateHz,
    double MaximumGapMilliseconds,
    long GameSnapshotsWritten = 0,
    long GameClicksWritten = 0,
    long DrgFramesWritten = 0,
    long DrgEventsWritten = 0);

internal sealed class GazeRecorder
{
    private const int DefaultQueueCapacity = 8192;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly object gate = new();
    private readonly Channel<object> channel;
    private readonly TaskCompletionSource<bool> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly GazeRecordingMetadata metadata;
    private Task writerTask = Task.CompletedTask;
    private bool accepting = true;
    private long acceptedSamples;
    private long acceptedStatusChanges;
    private long droppedEntries;
    private long samplesWritten;
    private long statusChangesWritten;
    private long gameSnapshotsWritten;
    private long gameClicksWritten;
    private long drgFramesWritten;
    private long drgEventsWritten;
    private long firstSampleTicks;
    private long lastSampleTicks;
    private Exception? failure;
    private string? currentPath;
    private bool finalized;

    private GazeRecorder(GazeRecordingMetadata metadata, int queueCapacity)
    {
        this.metadata = metadata;
        channel = Channel.CreateBounded<object>(new BoundedChannelOptions(queueCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });
    }

    public string? CurrentPath => Volatile.Read(ref currentPath);
    public bool IsFinalized => Volatile.Read(ref finalized);
    public Exception? Failure => Volatile.Read(ref failure);
    public long AcceptedSamples => Interlocked.Read(ref acceptedSamples);
    public long AcceptedStatusChanges => Interlocked.Read(ref acceptedStatusChanges);
    public long SamplesWritten => Interlocked.Read(ref samplesWritten);
    public long StatusChangesWritten => Interlocked.Read(ref statusChangesWritten);
    public long DroppedEntries => Interlocked.Read(ref droppedEntries);
    public long GameSnapshotsWritten => Interlocked.Read(ref gameSnapshotsWritten);
    public long GameClicksWritten => Interlocked.Read(ref gameClicksWritten);
    public long DrgFramesWritten => Interlocked.Read(ref drgFramesWritten);
    public long DrgEventsWritten => Interlocked.Read(ref drgEventsWritten);

    public double? AverageSampleRateHz
    {
        get
        {
            long first = Interlocked.Read(ref firstSampleTicks);
            long last = Interlocked.Read(ref lastSampleTicks);
            long count = SamplesWritten;
            if (count < 2 || last <= first) return null;
            return (count - 1) * (double)Stopwatch.Frequency / (last - first);
        }
    }

    public static async Task<GazeRecorder> StartAsync(
        string directory,
        GazeRecordingMetadata metadata,
        int queueCapacity = DefaultQueueCapacity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentNullException.ThrowIfNull(metadata);
        if (queueCapacity < 1) throw new ArgumentOutOfRangeException(nameof(queueCapacity));

        var recorder = new GazeRecorder(metadata, queueCapacity);
        recorder.writerTask = Task.Run(() => recorder.WriteLoopAsync(directory));
        await recorder.ready.Task.ConfigureAwait(true);
        return recorder;
    }

    public void RecordSample(GazeSample sample) => TryRecordSample(sample);

    public bool TryRecordSample(GazeSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        bool accepted = TryRecordEntry(sample);
        if (accepted) Interlocked.Increment(ref acceptedSamples);
        return accepted;
    }

    public void RecordStatus(GazeStatusSample sample) => TryRecordStatus(sample);
    public void RecordGameSnapshot(RecordedGameSnapshot snapshot) => TryRecordEntry(snapshot);
    public void RecordGameClick(RecordedGameClick click) => TryRecordEntry(click);
    public void RecordDrgFrame(RecordedDrgFrame frame) => TryRecordEntry(frame);
    public void RecordDrgEvent(RecordedDrgEvent drgEvent) => TryRecordEntry(drgEvent);

    public bool TryRecordStatus(GazeStatusSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        bool accepted = TryRecordEntry(sample);
        if (accepted) Interlocked.Increment(ref acceptedStatusChanges);
        return accepted;
    }

    private bool TryRecordEntry(object entry)
    {
        lock (gate)
        {
            if (!accepting) return false;
            if (!channel.Writer.TryWrite(entry))
            {
                Interlocked.Increment(ref droppedEntries);
                return false;
            }
            return true;
        }
    }

    public Task StopAsync()
    {
        lock (gate)
        {
            if (accepting)
            {
                accepting = false;
                channel.Writer.TryComplete();
            }
            return StopAndObserveAsync();
        }
    }

    private async Task StopAndObserveAsync()
    {
        await writerTask.ConfigureAwait(true);
        Exception? error = Failure;
        if (error != null) throw new IOException($"Gaze recording failed: {error.Message}", error);
    }

    private async Task WriteLoopAsync(string directory)
    {
        StreamWriter? writer = null;
        try
        {
            Directory.CreateDirectory(directory);
            string baseName = FilenameFormats.Timestamp(DateTime.Now);
            string finalPath = GetAvailablePath(directory, baseName, ".jsonl");
            string partialPath = finalPath + ".partial";
            writer = new StreamWriter(new FileStream(
                partialPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read,
                65536, FileOptions.Asynchronous), new UTF8Encoding(false));
            Volatile.Write(ref currentPath, partialPath);
            await writer.WriteLineAsync(JsonSerializer.Serialize(metadata, JsonOptions)).ConfigureAwait(false);
            await writer.FlushAsync().ConfigureAwait(false);
            ready.TrySetResult(true);

            long written = 0;
            long statusChanges = 0;
            long firstTicks = 0;
            long previousTicks = 0;
            long lastTicks = 0;
            double maxGapMs = 0;
            while (await channel.Reader.WaitToReadAsync().ConfigureAwait(false))
            {
                while (channel.Reader.TryRead(out object? entry))
                {
                    await writer.WriteLineAsync(JsonSerializer.Serialize(entry, entry.GetType(), JsonOptions)).ConfigureAwait(false);
                    if (entry is GazeSample sample)
                    {
                        written++;
                        if (written == 1) firstTicks = sample.LocalReceiptTicks;
                        if (previousTicks > 0 && sample.LocalReceiptTicks > previousTicks)
                            maxGapMs = Math.Max(maxGapMs,
                                (sample.LocalReceiptTicks - previousTicks) * 1000.0 / Stopwatch.Frequency);
                        previousTicks = sample.LocalReceiptTicks;
                        lastTicks = sample.LocalReceiptTicks;
                        Interlocked.Exchange(ref samplesWritten, written);
                        Interlocked.Exchange(ref firstSampleTicks, firstTicks);
                        Interlocked.Exchange(ref lastSampleTicks, lastTicks);
                    }
                    else if (entry is GazeStatusSample)
                    {
                        statusChanges++;
                        Interlocked.Exchange(ref statusChangesWritten, statusChanges);
                    }
                    else if (entry is RecordedGameSnapshot)
                        Interlocked.Increment(ref gameSnapshotsWritten);
                    else if (entry is RecordedGameClick)
                        Interlocked.Increment(ref gameClicksWritten);
                    else if (entry is RecordedDrgFrame)
                        Interlocked.Increment(ref drgFramesWritten);
                    else if (entry is RecordedDrgEvent)
                        Interlocked.Increment(ref drgEventsWritten);
                }
            }

            double? duration = written > 1 && lastTicks > firstTicks
                ? (lastTicks - firstTicks) / (double)Stopwatch.Frequency
                : null;
            double? rate = duration is > 0 ? (written - 1) / duration.Value : null;
            var summary = new GazeRecordingSummary(
                "summary", metadata.SessionId, DateTimeOffset.Now, written,
                statusChanges, DroppedEntries, duration, rate, maxGapMs,
                GameSnapshotsWritten, GameClicksWritten, DrgFramesWritten, DrgEventsWritten);
            await writer.WriteLineAsync(JsonSerializer.Serialize(summary, JsonOptions)).ConfigureAwait(false);
            await writer.FlushAsync().ConfigureAwait(false);
            await writer.DisposeAsync().ConfigureAwait(false);
            writer = null;

            File.Move(partialPath, finalPath);
            Volatile.Write(ref currentPath, finalPath);
            Volatile.Write(ref finalized, true);
        }
        catch (Exception ex)
        {
            Volatile.Write(ref failure, ex);
            ready.TrySetException(ex);
            channel.Writer.TryComplete(ex);
        }
        finally
        {
            if (writer != null)
            {
                try { await writer.DisposeAsync().ConfigureAwait(false); }
                catch (Exception ex)
                {
                    if (Failure == null) Volatile.Write(ref failure, ex);
                    ready.TrySetException(Failure!);
                }
            }
        }
    }

    private static string GetAvailablePath(string directory, string baseName, string extension)
    {
        for (int suffix = 0; ; suffix++)
        {
            string name = suffix == 0 ? baseName : $"{baseName}_{suffix:000}";
            string path = Path.Combine(directory, name + extension);
            if (!File.Exists(path) && !File.Exists(path + ".partial")) return path;
        }
    }
}
