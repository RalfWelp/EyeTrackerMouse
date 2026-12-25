using System.Diagnostics;

namespace EyeTrackerMouse;

internal sealed record GameBridgeStatus(
    GameBridgeState State, long NowTicks, double SnapshotAgeSeconds, bool SelectionReady, bool ShowOverlay, GameClick? RecentClick);

internal sealed class GameBridgeController : IDisposable
{
    private readonly Func<IGameProfile, GameBridge> createBridge;
    private readonly Func<string, IGameProfile> resolveProfile;
    private readonly Func<long> timestamp;
    private readonly long frequency;
    private GameBridge? bridge;
    private long nextDiagnosticsUpdate;
    private bool disposed;

    public static GameBridgeController CreateWindows(Func<IGameProfile, GameBridge> createBridge)
    {
        var hotkeys = new GameSelectionHotkeys(
            (handle, id, key, noRepeat) =>
            {
                bool success = WindowsInput.RegisterSelectionHotkey(handle, id, key, out int error, noRepeat);
                return (success, error);
            },
            (handle, id) =>
            {
                bool success = WindowsInput.UnregisterSelectionHotkey(handle, id, out int error);
                return (success, error);
            });
        return new GameBridgeController(createBridge, hotkeys, new WindowsGameTargetEnvironment(),
            Stopwatch.GetTimestamp, Stopwatch.Frequency, WindowsInput.SendMouseButton);
    }

    public GameBridgeController(Func<IGameProfile, GameBridge> createBridge, GameSelectionHotkeys hotkeys,
        IGameTargetEnvironment environment, Func<long> timestamp, long frequency, Func<bool, bool, bool> sendMouseButton,
        Func<string, IGameProfile>? resolveProfile = null)
    {
        this.createBridge = createBridge;
        this.resolveProfile = resolveProfile ?? GameProfileRegistry.Get;
        this.timestamp = timestamp;
        this.frequency = frequency;
        Selection = new GameBridgeSelectionController(hotkeys, environment, () => bridge?.State,
            timestamp, frequency, sendMouseButton);
    }

    public GameBridgeSelectionController Selection { get; }
    public event EventHandler? StateChanged;
    public event EventHandler? DiagnosticsChanged;
    public GameBridge? ActiveBridge => bridge;
    public bool OverlayRequested { get; private set; }
    public bool DiagnosticsVisible { get; private set; }
    public GameSnapshot? DiagnosticsSnapshot { get; private set; }
    public AppSettings Settings { get; private set; } = AppSettings.CreateDefault();

    /// <summary>The profile selected in the settings; used for the next start.</summary>
    public IGameProfile Profile => resolveProfile(Settings.GameProfile);

    /// <summary>The running bridge's profile, or the selected one while stopped.</summary>
    public IGameProfile CurrentProfile => bridge?.Profile ?? Profile;

    /// <summary>Gaze selection: for every profile; for aim lock (DRG) it previews the candidate.</summary>
    public bool SupportsSelection => true;

    /// <summary>Target clicks (moving the cursor and clicking) exist only for UI click profiles.</summary>
    public bool SupportsClicks => CurrentProfile.Interaction == GameInteractionMode.UiClickSelection;

    public void SetDiagnosticsVisible(bool visible)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (DiagnosticsVisible == visible) return;
        DiagnosticsVisible = visible;
        DiagnosticsSnapshot = null;
        nextDiagnosticsUpdate = 0;
        if (visible && bridge?.State.Snapshot is GameSnapshot snapshot)
        {
            long now = timestamp();
            DiagnosticsSnapshot = snapshot;
            nextDiagnosticsUpdate = now + frequency / 4;
        }
        DiagnosticsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void UpdateDiagnostics(GameSnapshot? snapshot, long now)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!DiagnosticsVisible || snapshot == null || ReferenceEquals(snapshot, DiagnosticsSnapshot) ||
            now < nextDiagnosticsUpdate) return;
        DiagnosticsSnapshot = snapshot;
        nextDiagnosticsUpdate = now + frequency / 4;
        DiagnosticsChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool SetSettings(AppSettings settings, IntPtr handle)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        bool hotkeysChanged = Selection.SetSettings(settings, handle);
        Settings = settings;
        return hotkeysChanged;
    }

    public void SetRecording(bool active)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        Selection.SetRecording(active);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Start()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (Selection.Recording) throw new InvalidOperationException("Stop the recording before changing the game listener.");
        if (bridge != null) throw new InvalidOperationException("The game listener is already running.");
        IGameProfile profile = Profile;
        if (!profile.ListenerAvailable)
            throw new InvalidOperationException($"The {profile.DisplayName} profile has no game listener yet.");
        bridge = createBridge(profile);
        Selection.ResetGazeOffset();
        Selection.ResetAimLock();
        bridge.DrgEventReceived += Selection.AddDrgEvent;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Stop()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (Selection.Recording) throw new InvalidOperationException("Stop the recording before changing the game listener.");
        if (bridge == null) return;
        Selection.StopSelection();
        bridge.DrgEventReceived -= Selection.AddDrgEvent;
        bridge.Dispose();
        bridge = null;
        OverlayRequested = false;
        try
        {
            if (DiagnosticsSnapshot != null)
            {
                DiagnosticsSnapshot = null;
                nextDiagnosticsUpdate = 0;
                DiagnosticsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        finally { StateChanged?.Invoke(this, EventArgs.Empty); }
    }

    public void ToggleOverlay()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (bridge == null) throw new InvalidOperationException("Start the game listener before showing the overlay.");
        OverlayRequested = !OverlayRequested;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Aim-lock profiles: Off → Hold → Tap → Auto → Off; the preview runs in every mode but Off.</summary>
    public void CycleAimMode()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (bridge == null) throw new InvalidOperationException("Start the game listener before selecting targets.");
        if (SupportsClicks) throw new InvalidOperationException($"{bridge.Profile.DisplayName} has no aim lock.");
        Selection.CycleAimMode();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ToggleSelection()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (bridge == null) throw new InvalidOperationException("Start the game listener before selecting targets.");
        Selection.ToggleSelection();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ToggleClicks()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (bridge == null) throw new InvalidOperationException("Start the game listener before enabling target clicks.");
        if (!SupportsClicks)
            throw new InvalidOperationException($"{bridge.Profile.DisplayName} has no target clicks.");
        if (!Selection.SelectionRequested) throw new InvalidOperationException("Start gaze selection before enabling target clicks.");
        if (Selection.Recording) throw new InvalidOperationException("Target clicks are unavailable during passive recording.");
        Selection.ToggleClicks();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public GameBridgeStatus? GetStatus(bool foreground)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (bridge == null) return null;
        GameBridgeState state = bridge.State;
        long now = timestamp();
        double age = state.LastSnapshotTicks == 0 ? double.PositiveInfinity :
            (now - state.LastSnapshotTicks) / (double)frequency;
        bool selectionReady = SupportsSelection && Selection.SelectionRequested && foreground && state.Snapshot != null && age <= 0.5;
        bool showOverlay = OverlayRequested && foreground && state.Snapshot != null && age <= 2;
        GameClick? recentClick = state.LastClickTicks != 0 &&
            (now - state.LastClickTicks) / (double)frequency <= 5 ? state.LastClick : null;
        return new(state, now, age, selectionReady, showOverlay, recentClick);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try { Selection.Dispose(); }
        finally
        {
            bridge?.Dispose();
            bridge = null;
        }
    }
}
