using System.Diagnostics;
using System.Text.Json;
using System.ComponentModel;
using System.Windows.Forms;
using Eyeware.BeamEyeTracker;
using EyeTrackerMouse.Targeting;

namespace EyeTrackerMouse;

internal sealed class ApplicationServices : IDisposable
{
    private bool disposed;
    private Task? activeStartTask;
    private Task? activeStopTask;
    private bool initialized;

    public ApplicationServices(PauseHotkeyHost? pauseHotkeyHost = null)
    {
        Navigation = new NavigationState(6);
        CursorInputGate = new CursorInputGate();
        PauseHotkeyHost = pauseHotkeyHost ?? new PauseHotkeyHost();
        TrackingSession = new TrackingSession(CursorInputGate);
        GameBridgeController = GameBridgeController.CreateWindows(profile => new GameBridge(profile));
        GameBridgeHotkeyWindow = new GameSelectionHotkeyWindow(GameBridgeController.Selection);
        GameBridgeRuntime = new GameBridgeRuntime(GameBridgeController, GameBridgeHotkeyWindow,
            new WindowsGameBridgeOverlayFactory());
        RecorderState = new RecorderState(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "EyeTrackerMouse", "GazeRecordings"));
        RecordingController = new RecordingController(RecorderState, GameBridgeController.SetRecording);
        RecorderState.Changed += OnRecorderStateChanged;
        RecordingController.Changed += OnRecordingChanged;
        SettingsTransaction = new SettingsTransaction(
            PauseHotkeyHost.Register,
            PauseHotkeyHost.Unregister,
            TrackingSession.KeyboardClick.Configure,
            candidate => SettingsStore.Save(SettingsStore.StartupPath, candidate));
    }

    public NavigationState Navigation { get; }
    public CursorInputGate CursorInputGate { get; }
    public PauseHotkeyHost PauseHotkeyHost { get; }
    public TrackingSession TrackingSession { get; }
    public SettingsTransaction SettingsTransaction { get; }
    public RecorderState RecorderState { get; }
    public RecordingController RecordingController { get; }
    public GameBridgeController GameBridgeController { get; }
    public GameSelectionHotkeyWindow GameBridgeHotkeyWindow { get; }
    public GameBridgeRuntime GameBridgeRuntime { get; }
    public AppSettings Settings { get; set; } = AppSettings.CreateDefault();
    public bool HotkeyRegistered { get; set; }
    public int HotkeyId { get; set; } = 1;
    public event EventHandler? SettingsChanged;
    public event EventHandler? RecorderChanged;
    public event Action<string, string, bool>? UserMessage;
    public CalibrationModel? Calibration { get; set; }
    public string RecordingDirectory { get => RecorderState.Directory; set => RecorderState.Directory = value; }
    public bool IncludeGame { get => RecorderState.IncludeGame; set => RecorderState.IncludeGame = value; }
    public DriftVariant RecorderVariant { get => RecorderState.Variant; set => RecorderState.Variant = value; }
    public bool IncludeGameAvailable => RecorderState.Interactive && RecorderState.OptionsEnabled;
    public bool DriftOptionsAvailable => IncludeGameAvailable;
    public bool StartRecordingAvailable => RecorderState.Interactive && RecorderState.StartEnabled;
    public bool StopRecordingAvailable => RecorderState.Interactive && RecorderState.StopEnabled;
    public string RecorderStatus => RecorderState.Status;
    public bool CalibrationAvailable => Calibration != null;

    public IReadOnlyList<RecorderVariantOption> RecorderVariants => RecorderState.Variants;

    public string? ApplySettings(AppSettings candidate)
    {
        SettingsTransaction.Result result = SettingsTransaction.Apply(Settings, candidate,
            RecordingController.GameSource != null || RecordingController.Starting,
            TrackingSession.KeyboardClick.KeyHeld, TrackingSession.KeyboardClick.IsInstalled,
            HotkeyRegistered, HotkeyId);
        HotkeyRegistered = result.HotkeyRegistered;
        HotkeyId = result.HotkeyId;
        if (result.DisableControl)
        {
            TrackingSession.Display.ToggleAvailable = false;
            bool released = TrackingSession.PauseCursor();
            TrackingSession.Display.TrackingStatus = released
                ? "The pause shortcut could not be updated. Cursor control is paused."
                : "The pause shortcut could not be updated, and Windows could not release the simulated mouse button.";
        }
        if (!result.Applied)
        {
            if (result.RefreshUi) SettingsChanged?.Invoke(this, EventArgs.Empty);
            return result.Error;
        }

        Settings = candidate;
        TrackingSession.ApplySettings(candidate);
        GameBridgeController.SetSettings(candidate, GameBridgeHotkeyWindow.Handle);
        TrackingSession.Display.Instructions = $"{candidate.Shortcut} enables or pauses control. Keep a normal mouse available.\n" +
            (candidate.KeyboardClickEnabled && TrackingSession.KeyboardClick.IsInstalled
                ? $"{candidate.ClickKey} performs a left click; hold it to drag."
                : "Keyboard clicking is disabled.");
        TrackingSession.Display.ToggleAvailable = HotkeyRegistered && !TrackingSession.ConnectionDisplay.Faulted;
        TrackingSession.Display.ToggleText = $"Enable cursor control ({candidate.Shortcut})";
        bool clickReleased = TrackingSession.PauseCursor();
        TrackingSession.Display.TrackingStatus = clickReleased
            ? "Settings applied. Cursor control is paused."
            : "Settings applied, but Windows could not release the simulated mouse button.";
        SettingsChanged?.Invoke(this, EventArgs.Empty);
        return null;
    }

    public void Initialize()
    {
        if (initialized) return;
        initialized = true;
        AppSettings settings = AppSettings.CreateDefault();
        try
        {
            if (File.Exists(SettingsStore.StartupPath))
                settings = SettingsStore.Load(SettingsStore.StartupPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or
                                   InvalidDataException or ArgumentException or NotSupportedException)
        {
            UserMessage?.Invoke("Configuration",
                $"Could not load saved configuration: {ex.Message}\nDefaults will be used. The saved file has not been changed.",
                true);
        }
        Settings = settings;
        TrackingSession.ApplySettings(settings);
        try
        {
            if (File.Exists(CalibrationStore.StartupPath))
            {
                CalibrationModel saved = CalibrationStore.Load(CalibrationStore.StartupPath);
                if (IsCalibrationDisplayAvailable(saved)) Calibration = saved;
                else UserMessage?.Invoke("Calibration",
                    "Saved calibration does not match the current display layout. Calibrate again.", false);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or
                                   InvalidDataException or ArgumentException or NotSupportedException)
        {
            UserMessage?.Invoke("Calibration",
                $"Could not load calibration: {ex.Message}\nGaze correction is disabled.", true);
        }
        try { TrackingSession.KeyboardClick.Configure(settings.KeyboardClickEnabled, settings.ClickKey); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            UserMessage?.Invoke("Input error", $"Keyboard click is unavailable: {ex.Message}", true);
        }
        try { HotkeyRegistered = PauseHotkeyHost.IsAttached && PauseHotkeyHost.Register(HotkeyId, settings); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            HotkeyRegistered = false;
            UserMessage?.Invoke("Input error", $"Could not register the pause shortcut: {ex.Message}", true);
        }
        try { GameBridgeController.SetSettings(settings, GameBridgeHotkeyWindow.Handle); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            UserMessage?.Invoke("Game Bridge", $"Could not initialize Game Bridge settings: {ex.Message}", true);
        }
        TrackingSession.Display.Instructions = $"{settings.Shortcut} enables or pauses control. Keep a normal mouse available.\n" +
            (settings.KeyboardClickEnabled && TrackingSession.KeyboardClick.IsInstalled
                ? $"{settings.ClickKey} performs a left click; hold it to drag."
                : "Keyboard clicking is disabled.");
        TrackingSession.Display.HoldMode = settings.DefaultMode == MovementMode.HoldF9;
        TrackingSession.Display.ToggleText = $"Enable cursor control ({settings.Shortcut})";
        if (!HotkeyRegistered)
        {
            TrackingSession.Display.ToggleAvailable = false;
            TrackingSession.Display.TrackingStatus =
                $"Cannot register {settings.Shortcut}. Cursor control is disabled; choose another shortcut in Configuration.";
        }
        SettingsChanged?.Invoke(this, EventArgs.Empty);
        UpdateRecorderStatus();
    }

    public void Connect()
    {
        if (RecordingController.Active != null || RecordingController.Starting || RecordingController.Stopping) return;
        GameBridgeController.Selection.ClearGaze();
        PauseCursor("Connecting to Beam...");
        TrackingSession.Disconnect();
        TrackingSession.Display.GazeStatus = "";
        try
        {
            TrackingSession.Connect(SystemInformation.VirtualScreen);
            TrackingSession.Display.TrackingStatus = "Connected to the SDK. Start Beam and its tracking; cursor control is paused.";
        }
        catch (Exception ex) when (ex is InvalidOperationException or DllNotFoundException or
                                   BadImageFormatException or EntryPointNotFoundException)
        {
            TrackingSession.MarkFaulted();
            TrackingSession.Display.TrackingStatus = $"Cannot connect to Beam: {ex.Message}";
        }
        UpdateRecorderStatus();
    }

    public void ToggleCursorControl()
    {
        if (!HotkeyRegistered) return;
        if (TrackingSession.CursorEnabled)
        {
            PauseCursor("Cursor control paused.");
            return;
        }
        if (TrackingSession.WaitingForResume)
        {
            PauseCursor("Automatic resume cancelled.");
            return;
        }
        CursorEnableResult result = TrackingSession.TryEnable(HotkeyRegistered,
            RecordingController.GameSource != null, RecordingController.Starting,
            GameBridgeController.Selection.SelectionRequested);
        if (result == CursorEnableResult.Blocked) return;
        if (result == CursorEnableResult.NoFreshGaze)
        {
            TrackingSession.Display.TrackingStatus = "Cannot enable: wait for fresh, valid Beam gaze data.";
            return;
        }
        TrackingSession.Display.ToggleText = $"Pause cursor control ({Settings.Shortcut})";
        TrackingSession.Display.TrackingStatus = TrackingSession.Display.HoldMode
            ? $"Enabled. Hold {Settings.MoveKey} to move the cursor."
            : $"Enabled. Press {Settings.Shortcut} to pause.";
    }

    public void SetMovementMode(bool holdMode)
    {
        TrackingSession.ResetFilter();
        TrackingSession.Display.HoldMode = holdMode;
        TrackingSession.Display.TrackingStatus = holdMode
            ? $"Movement mode: hold {Settings.MoveKey} to move the cursor."
            : "Movement mode: continuous cursor control.";
    }

    private static bool IsCalibrationDisplayAvailable(CalibrationModel model) =>
        Screen.AllScreens.Any(screen => model.MatchesScreen(screen.DeviceName, screen.Bounds, SystemInformation.VirtualScreen));

    private void PauseCursor(string message)
    {
        bool released = TrackingSession.PauseCursor();
        TrackingSession.Display.ToggleText = $"Enable cursor control ({Settings.Shortcut})";
        TrackingSession.Display.TrackingStatus = released
            ? message
            : "Windows could not release the simulated mouse button. Use a physical mouse to release it.";
    }

    public void UpdateRecorderStatus()
    {
        if (RecordingController.Active is GazeRecorder active)
        {
            string error = active.Failure is Exception ex ? $"  |  ERROR: {ex.Message}" : "";
            if (RecordingController.GameSource is GameBridge game)
            {
                GameBridgeState gameState = game.State;
                if (gameState.Error != null) error += $"  |  GAME BRIDGE ERROR: {gameState.Error}";
                if (gameState.LastSnapshotTicks == 0 ||
                    (Stopwatch.GetTimestamp() - gameState.LastSnapshotTicks) / (double)Stopwatch.Frequency > 2)
                    error += "  |  GAME SNAPSHOTS STALE";
            }
            RecorderState.Status =
                $"Recording: {active.SamplesWritten:N0} samples written ({active.AcceptedSamples:N0} queued), " +
                $"{active.StatusChangesWritten:N0} status changes, {active.DroppedEntries:N0} dropped entries" +
                $", game snapshots: {active.GameSnapshotsWritten:N0}, game clicks: {active.GameClicksWritten:N0}" +
                (active.DrgFramesWritten + active.DrgEventsWritten > 0
                    ? $", DRG frames: {active.DrgFramesWritten:N0}, DRG events: {active.DrgEventsWritten:N0}" : "") +
                $"{error}.\n{active.CurrentPath}";
        }
        RecorderState.StartEnabled = TrackingSession.Current != null &&
            !TrackingSession.ConnectionDisplay.Faulted && RecordingController.Active == null &&
            !RecordingController.Starting && !RecordingController.Stopping;
        RecorderState.StopEnabled = RecordingController.Active != null && !RecordingController.Stopping;
        TrackingSession.Display.ReconnectAvailable = !TrackingSession.ConnectionDisplay.Faulted &&
            RecordingController.Active == null && !RecordingController.Starting && !RecordingController.Stopping;
    }

    public Task StartRecordingAsync()
    {
        BeamTrackingClient? source = TrackingSession.Current;
        if (source == null || RecordingController.Active != null ||
            RecordingController.Starting || RecordingController.Stopping)
            return Task.CompletedTask;
        GameBridge? bridge = GameBridgeController.ActiveBridge;
        string? startError = RecordingStartGuard.Check(RecorderState.IncludeGame, bridge != null,
            Calibration != null, TrackingSession.IsFresh(),
            bridge?.State.LastSnapshotTicks ?? 0, Stopwatch.GetTimestamp(), Stopwatch.Frequency);
        if (startError != null)
        {
            UserMessage?.Invoke("Gaze Recorder", startError, false);
            return Task.CompletedTask;
        }
        if (RecorderState.IncludeGame)
        {
            TrackingSession.Display.ToggleText = $"Enable cursor control ({Settings.Shortcut})";
            TrackingSession.Display.TrackingStatus = "Cursor control paused during passive recording.";
            bool released = TrackingSession.PauseCursor();
            if (!released)
            {
                UserMessage?.Invoke("Gaze Recorder",
                    "Windows could not release the simulated mouse button. Recording was not started.", true);
                return Task.CompletedTask;
            }
        }
        activeStartTask = StartRecordingCoreAsync(source);
        return activeStartTask;
    }

    private async Task StartRecordingCoreAsync(BeamTrackingClient source)
    {
        try
        {
            var metadata = new GazeRecordingMetadata(
                "session", 1, Guid.NewGuid().ToString("N"), DateTimeOffset.Now,
                Stopwatch.Frequency, Stopwatch.GetTimestamp(), source.ReceptionStatus.ToString(),
                TrackingSession.Bounds, Settings, CloneCalibration(Calibration), RecorderState.Variant,
                GameBridgeController.CurrentProfile.Id);
            GameBridge? game = RecorderState.IncludeGame ? GameBridgeController.ActiveBridge : null;
            await RecordingController.StartAsync(metadata, source, game,
                () => ReferenceEquals(TrackingSession.Current, source));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
                                   InvalidOperationException or NotSupportedException or JsonException)
        {
            UserMessage?.Invoke("Gaze Recorder", $"Could not start gaze recording: {ex.Message}", true);
        }
        finally
        {
            activeStartTask = null;
            UpdateRecorderStatus();
        }
    }

    public Task StopRecordingAsync()
    {
        if (RecordingController.Starting)
            return activeStartTask ?? Task.CompletedTask;
        if (RecordingController.Stopping)
            return activeStopTask ?? Task.CompletedTask;
        if (RecordingController.Active == null) return Task.CompletedTask;
        activeStopTask = StopRecordingCoreAsync();
        return activeStopTask;
    }

    private async Task StopRecordingCoreAsync()
    {
        try { await RecordingController.StopAsync(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or
                                   ObjectDisposedException)
        {
            UserMessage?.Invoke("Gaze Recorder", RecorderState.Status + $"\n{ex.Message}", true);
        }
        finally
        {
            activeStopTask = null;
            UpdateRecorderStatus();
        }
    }

    public async Task StopForShutdownAsync()
    {
        RecorderState.Interactive = false;
        if (activeStartTask != null) await activeStartTask;
        await StopRecordingAsync();
        if (activeStopTask != null) await activeStopTask;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        RecorderState.Changed -= OnRecorderStateChanged;
        RecordingController.Changed -= OnRecordingChanged;
        try { TrackingSession.Dispose(); }
        finally
        {
            try { GameBridgeRuntime.Dispose(); }
            finally
            {
                try { GameBridgeHotkeyWindow.Dispose(); }
                finally
                {
                    try { GameBridgeController.Dispose(); }
                    finally { PauseHotkeyHost.Dispose(); }
                }
            }
        }
    }

    private void OnRecorderStateChanged(object? sender, EventArgs e) =>
        RecorderChanged?.Invoke(this, EventArgs.Empty);

    private void OnRecordingChanged(object? sender, EventArgs e)
    {
        UpdateRecorderStatus();
        RecorderChanged?.Invoke(this, EventArgs.Empty);
    }

    private static CalibrationModel? CloneCalibration(CalibrationModel? source) =>
        source == null ? null : new CalibrationModel
        {
            Version = source.Version,
            ScreenDevice = source.ScreenDevice,
            ScreenBounds = source.ScreenBounds,
            VirtualScreenBounds = source.VirtualScreenBounds,
            RootMeanSquareError = source.RootMeanSquareError,
            OffsetX = source.OffsetX.ToArray(),
            OffsetY = source.OffsetY.ToArray()
        };
}
