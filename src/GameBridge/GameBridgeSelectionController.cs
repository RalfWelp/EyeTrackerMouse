using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using EyeTrackerMouse.Targeting;

namespace EyeTrackerMouse;

internal sealed class GameBridgeSelectionController : IDisposable
{
    private readonly GameInteractionState interaction = new();
    private readonly GameGazeSelection selection;
    private readonly GameSelectionHotkeys hotkeys;
    private readonly IGameTargetEnvironment environment;
    private readonly Func<long> timestamp;
    private readonly long frequency;
    private readonly ConcurrentQueue<string> clickErrors = new();
    // DRG events arrive on the bridge's thread and are applied on the UI thread with the gaze.
    private readonly ConcurrentQueue<RecordedDrgEvent> drgEvents = new();
    private readonly HitOffset hitOffset;
    private readonly AimLock aimLock = new();
    private AimLockMode aimMode = AimLockMode.Off;
    private DrgLockStatus? lastLockStatus;
    private readonly TimedMouseClick timedClick;
    private readonly GameTargetActions targetActions;
    private AppSettings settings = AppSettings.CreateDefault();
    private IntPtr selectionWindow;

    public GameBridgeSelectionController(GameSelectionHotkeys hotkeys, IGameTargetEnvironment environment,
        Func<GameBridgeState?> currentState, Func<long> timestamp, long frequency, Func<bool, bool, bool> sendMouseButton)
    {
        this.hotkeys = hotkeys;
        this.environment = environment;
        this.timestamp = timestamp;
        this.frequency = frequency;
        selection = new GameGazeSelection(frequency);
        hitOffset = new HitOffset(frequency);
        timedClick = new TimedMouseClick(sendMouseButton, message =>
        {
            Trace.TraceError(message);
            clickErrors.Enqueue(message);
        });
        targetActions = new GameTargetActions(environment, currentState, timestamp, frequency,
            right => { bool success = timedClick.TryStart(right, out string error); return (success, error); },
            ReportError, message => StopClicksForError(message, currentHandle));
    }

    private IntPtr currentHandle;
    public event Action? SelectionStarted;
    public bool SelectionRequested => interaction.SelectionRequested;
    public bool ClicksRequested => interaction.ClicksRequested;
    public bool Recording => interaction.Recording;
    public bool ClickInProgress => timedClick.IsPressed;
    public string? Error { get; private set; }
    public string? Screen => selection.Screen;
    public SelectedCandidate? Current => selection.Current;
    /// <summary>Running gaze offset from player hits (DRG), or null before enough hits.</summary>
    public (double X, double Y)? GazeOffset => hitOffset.Offset;
    public int GazeOffsetHits => hitOffset.Count;
    /// <summary>The aim lock mode in effect: Off while the selection is off.</summary>
    public AimLockMode AimMode => SelectionRequested ? aimMode : AimLockMode.Off;
    public string? AimLockTarget => aimLock.Target;

    /// <summary>Mode and lock state for status lines.</summary>
    public string AimLockLabel
    {
        get
        {
            string mode = AimMode switch
            {
                AimLockMode.Hold => $"Hold {settings.GameLockKey}",
                AimLockMode.Tap => $"Tap {settings.GameLockKey}",
                AimLockMode.Auto => "Auto",
                _ => SelectionRequested ? "preview only" : "off"
            };
            string state = AimMode == AimLockMode.Off ? "" : aimLock.Target is string target
                ? $"locked {target}" + (lastLockStatus is { State: "turning" or "holding" } status && status.Lock == aimLock.Generation
                    ? FormattableString.Invariant($" ({status.State}, {status.ErrorDeg ?? 0:0.0}°)") : "")
                : aimLock.LastRelease is string reason ? $"released: {reason}" : "ready";
            return $"Aim mode: {mode} ({settings.GameModeKey} cycles)" + (state.Length == 0 ? "" : $" | {state}");
        }
    }

    /// <summary>Off → Hold → Tap → Auto → Off; turns the selection preview on and off with it.</summary>
    public void CycleAimMode() => CycleAimMode(currentHandle);

    public void CycleAimMode(IntPtr handle)
    {
        aimMode = AimMode switch
        {
            AimLockMode.Off => AimLockMode.Hold,
            AimLockMode.Hold => AimLockMode.Tap,
            AimLockMode.Tap => AimLockMode.Auto,
            _ => AimLockMode.Off
        };
        if ((aimMode != AimLockMode.Off) != SelectionRequested) ToggleSelection(handle);
    }

    public void ResetAimLock()
    {
        aimLock.Reset();
        lastLockStatus = null;
    }

    /// <summary>
    /// Runs the aim lock after <see cref="RefreshSelection"/> (aim-lock profiles) and sends its
    /// commands: the lock message on every refresh while locked (heartbeat), a release once.
    /// </summary>
    public void UpdateAimLock(GameBridgeState state, long now, bool selectionReady, Func<string, bool> send)
    {
        lastLockStatus = state.DrgLock;
        GameNode[] candidates = state.Snapshot?.Nodes.Where(node => node.Enabled).ToArray() ?? [];
        bool fresh = state.LastSnapshotTicks != 0 && (now - state.LastSnapshotTicks) / (double)frequency <= AimLockFrameAgeSeconds;
        AimLockCommand command = aimLock.Update(new AimLockInput(
            AimMode, selectionReady && fresh && !Recording, selectionReady && environment.IsKeyDown(settings.GameLockKey),
            selectionReady ? selection.Current?.Node.Id : null,
            id => candidates.Any(node => node.Id == id), state.DrgLock, now / (double)frequency));
        if (command.Release is string reason) send(AimLock.ReleaseMessage(command.Generation, reason));
        if (command.Lock is string target) send(AimLock.LockMessage(target, command.Generation));
    }

    /// <summary>Older frames end the lock (3.6: about 150 ms).</summary>
    public const double AimLockFrameAgeSeconds = 0.15;
    /// <summary>The offset for status lines: the value, or how many hits are still missing.</summary>
    public string GazeOffsetLabel => hitOffset.Offset is (double x, double y)
        ? FormattableString.Invariant($"Gaze offset from hits: {x:0} / {y:0} px ({hitOffset.Count} hits)")
        : $"Gaze offset: learning ({hitOffset.Count} of {HitOffset.DefaultMinHits} hits)";

    public bool SetSettings(AppSettings value, IntPtr handle)
    {
        currentHandle = handle;
        bool changed = settings.GameRotateLeftKey != value.GameRotateLeftKey ||
            settings.GameRotateRightKey != value.GameRotateRightKey ||
            settings.GameLeftClickKey != value.GameLeftClickKey ||
            settings.GameRightClickKey != value.GameRightClickKey;
        bool modeChanged = settings.GameModeKey != value.GameModeKey;
        if (changed) ReleaseSelectionHotkeys(handle);
        if (modeChanged && handle != IntPtr.Zero) hotkeys.ReleaseMode(handle, settings, ReportError);
        settings = value;
        return changed;
    }

    public void AddGaze(PointF raw, FixationConfidence confidence)
    {
        // The hit offset learns whether or not the selection runs, so it is ready when it is turned on.
        if (confidence is FixationConfidence.Medium or FixationConfidence.High)
            hitOffset.AddGaze(timestamp(), raw.X, raw.Y);
        if (!SelectionRequested || selectionWindow == IntPtr.Zero ||
            environment.ForegroundWindow != selectionWindow) return;
        selection.AddGaze(raw, confidence, timestamp());
    }

    public void ClearGaze() => selection.ClearGaze();

    public void SetRecording(bool active) => SetRecording(active, currentHandle);

    public void SetRecording(bool active, IntPtr handle)
    {
        currentHandle = handle;
        interaction.SetRecording(active);
        if (active) DisableClicks(handle);
    }

    public void ToggleSelection() => ToggleSelection(currentHandle);

    public void ToggleSelection(IntPtr handle)
    {
        currentHandle = handle;
        interaction.ToggleSelection();
        Error = null;
        selection.ClearContext();
        if (SelectionRequested) SelectionStarted?.Invoke();
        else
        {
            DisableClicks(handle);
            selectionWindow = IntPtr.Zero;
            ReleaseSelectionHotkeys(handle);
        }
    }

    public void ToggleClicks() => ToggleClicks(currentHandle);

    public void ToggleClicks(IntPtr handle)
    {
        currentHandle = handle;
        if (!interaction.ToggleClicks()) return;
        if (!ClicksRequested) DisableClicks(handle);
        else Error = null;
    }

    public void DisableClicks(IntPtr handle)
    {
        currentHandle = handle;
        interaction.DisableClicks();
        selection.ResetAimFollow();
        ReleaseClickHotkeys(handle);
    }

    public void StopSelection() => StopSelection(currentHandle);

    public void StopSelection(IntPtr handle)
    {
        interaction.StopSelection();
        DisableClicks(handle);
        selectionWindow = IntPtr.Zero;
        ClearGaze();
        ReleaseSelectionHotkeys(handle);
    }

    public void CheckClickErrors(IntPtr handle)
    {
        currentHandle = handle;
        if (clickErrors.TryDequeue(out string? error)) StopClicksForError(error, handle);
    }

    /// <summary>Called on the bridge's thread for each DRG event.</summary>
    public void AddDrgEvent(RecordedDrgEvent drgEvent) => drgEvents.Enqueue(drgEvent);

    /// <summary>Forgets the hit offset, for a new game listener.</summary>
    public void ResetGazeOffset()
    {
        drgEvents.Clear();
        hitOffset.Reset();
    }

    // Shots and damage since the last refresh; a hit uses the enemy's aim point of the latest frame.
    private void ApplyDrgEvents(DrgFrame? frame)
    {
        while (drgEvents.TryDequeue(out RecordedDrgEvent? recorded))
        {
            if (recorded.Event.Type == "shot") hitOffset.Shot(recorded.LocalReceiptTicks);
            else if (recorded.Event is { Type: "damage", TargetId: string target } &&
                     frame?.Enemies.FirstOrDefault(enemy => enemy.Id == target) is DrgEnemy enemy)
                hitOffset.Damage(recorded.LocalReceiptTicks, enemy.Aim[0], enemy.Aim[1]);
        }
        selection.GazeOffset = hitOffset.Offset;
    }

    public bool RefreshSelection(GameBridgeState state, long now, bool foreground, IntPtr gameWindow, IntPtr handle)
    {
        currentHandle = handle;
        ApplyDrgEvents(state.DrgFrame);
        GameSnapshot? snapshot = state.Snapshot;
        bool ready = SelectionRequested && foreground && gameWindow != IntPtr.Zero &&
            environment.ForegroundWindow == gameWindow && snapshot != null &&
            state.LastSnapshotTicks != 0 && (now - state.LastSnapshotTicks) / (double)frequency <= 0.5;
        if (!ready) ReleaseSelectionHotkeys(handle);
        else
        {
            if (handle == IntPtr.Zero) throw new InvalidOperationException("A window handle is required for selection hotkeys.");
            if (hotkeys.EnsureRotation(handle, settings) is string rotationFailure)
                StopSelectionForError(rotationFailure, handle);
            else if (!ClicksRequested || Recording)
                ReleaseClickHotkeys(handle);
            else if (hotkeys.EnsureClicks(handle, settings) is string clickFailure)
                StopClicksForError(clickFailure, handle);
        }
        ready &= SelectionRequested && hotkeys.RotationRegistered;
        if (!ready)
        {
            selectionWindow = IntPtr.Zero;
            selection.ClearContext();
        }
        else
        {
            selectionWindow = gameWindow;
            selection.Update(snapshot ?? throw new InvalidOperationException("Selection requires a snapshot."), now);
        }
        return ready;
    }

    /// <summary>
    /// The aim mode key (aim-lock profiles) is registered only while such a game is listened
    /// to and in the foreground, so it never takes the key from other applications.
    /// </summary>
    public void RefreshModeKey(bool active, IntPtr handle)
    {
        currentHandle = handle;
        if (handle == IntPtr.Zero) return;
        if (!active) hotkeys.ReleaseMode(handle, settings, ReportError);
        else if (hotkeys.EnsureMode(handle, settings) is string failure) ReportError(failure);
    }

    public bool TryClick(string? shownId, string? shownScreen, bool foreground, IntPtr gameWindow, bool right)
    {
        if (timedClick.IsPressed) return false;
        if (shownId != null && ClicksRequested && !Recording && hotkeys.ClicksRegistered &&
            selection.Current is SelectedCandidate selected && selected.Node.Id == shownId &&
            selection.Screen == shownScreen && foreground && gameWindow == selectionWindow &&
            selection.Snapshot is GameSnapshot snapshot)
        {
            if (!targetActions.TryClick(selected, snapshot, gameWindow, () => selection.LastGazeTicks, right)) return false;
            Error = null;
            selection.ResetSelection();
            return true;
        }
        if (SelectionRequested && ClicksRequested && !Recording && foreground)
            ReportError("Target changed or is not currently valid; no click was sent. Try again after it is highlighted.");
        return false;
    }

    public bool TryRotate(bool foreground, int direction)
    {
        if (timedClick.IsPressed || !SelectionRequested || !hotkeys.RotationRegistered || !foreground) return false;
        selection.Rotate(direction);
        return true;
    }

    public void FollowAim(GameSnapshot? snapshot, bool selectionReady, bool overlayVisible, IntPtr gameWindow)
    {
        if (snapshot == null) { selection.ResetAimFollow(); return; }
        bool active = selectionReady && ClicksRequested && !Recording && !timedClick.IsPressed && hotkeys.ClicksRegistered &&
            ReferenceEquals(selection.Snapshot, snapshot) && overlayVisible;
        SelectedCandidate? target = selection.Current;
        AimMoveDecision decision = selection.PlanAim(snapshot, target, active, environment.Screens, out Point point);
        if (decision == AimMoveDecision.InvalidTarget)
            ReportError("Selected enemy is outside the visible game window or displays; the cursor was not moved.");
        else if (decision == AimMoveDecision.Move && target != null &&
                 targetActions.TryMove(target, snapshot, gameWindow, out _, out _))
        {
            selection.AimMoved(target.Node.Id, point);
            Error = null;
        }
    }

    public void StopSelectionForError(string message, IntPtr handle)
    {
        interaction.StopSelection();
        DisableClicks(handle);
        selectionWindow = IntPtr.Zero;
        ClearGaze();
        ReportError(message);
        ReleaseSelectionHotkeys(handle);
    }

    private void StopClicksForError(string message, IntPtr handle)
    {
        DisableClicks(handle);
        if (timedClick.IsPressed)
            message += " The mouse button could not be released; use a physical mouse to release it.";
        ReportError(hotkeys.AnyClickRegistered
            ? $"{message} A click shortcut could not be released; restart the application."
            : message);
    }

    private void ReleaseClickHotkeys(IntPtr handle)
    {
        if (!timedClick.Release(out string error)) ReportError(error);
        if (handle != IntPtr.Zero) hotkeys.ReleaseClicks(handle, settings, ReportError);
    }

    private void ReleaseSelectionHotkeys(IntPtr handle)
    {
        if (handle == IntPtr.Zero) return;
        ReleaseClickHotkeys(handle);
        hotkeys.ReleaseRotation(handle, settings, ReportError);
    }

    private void ReportError(string message)
    {
        Error = message;
        Trace.TraceError(message);
    }

    public void HandleDestroyed(IntPtr handle)
    {
        ReleaseSelectionHotkeys(handle);
        if (handle != IntPtr.Zero) hotkeys.ReleaseMode(handle, settings, ReportError);
        selectionWindow = IntPtr.Zero;
        ClearGaze();
        hotkeys.HandleDestroyed();
        currentHandle = IntPtr.Zero;
    }

    public void Dispose()
    {
        StopSelection(currentHandle);
        if (currentHandle != IntPtr.Zero) hotkeys.ReleaseMode(currentHandle, settings, ReportError);
        timedClick.Dispose();
    }
}
