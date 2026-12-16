using Eyeware.BeamEyeTracker;
using System.Drawing;
using BeamPoint = Eyeware.BeamEyeTracker.Point;
using PointF = System.Drawing.PointF;

namespace EyeTrackerMouse;

internal sealed class TrackingSession : IDisposable
{
    private readonly CursorInputGate inputGate;
    private readonly Func<long> timestamp;
    private readonly TrackingConnection<BeamTrackingClient> connection;
    private readonly TrackingFreshness freshness = new(Constants.NullDataTimestamp);
    private readonly TrackingPoller<UserState> poller;
    private readonly CursorController cursor = new();
    private readonly CursorControlState cursorControl;
    private readonly CursorMovement cursorMovement;
    private readonly KeyboardClick keyboardClick;
    private readonly TrackingDisplayState display = new();
    private AppSettings settings = AppSettings.CreateDefault();
    private bool inputDisposed;
    private bool disposed;

    public TrackingSession(CursorInputGate inputGate, Func<long>? timestamp = null,
        Func<Rectangle, BeamTrackingClient>? createClient = null)
    {
        this.inputGate = inputGate;
        this.timestamp = timestamp ?? (() => Environment.TickCount64);
        connection = new TrackingConnection<BeamTrackingClient>(createClient ?? (bounds => new BeamTrackingClient(bounds)));
        poller = new TrackingPoller<UserState>(freshness, this.timestamp);
        cursorControl = new CursorControlState(cursor.Reset, ReleaseClick, this.timestamp);
        cursorMovement = new CursorMovement(() => cursorControl.Enabled,
            () => WindowsInput.IsMoveKeyDown(settings.MoveKey), cursor.Reset, cursor.Move);
        keyboardClick = new KeyboardClick(CanClick, message => InputError?.Invoke(message));
        ConnectionDisplay = new TrackingConnectionDisplayState();
        GazeDisplay = new TrackingGazeDisplayState(freshness, this.timestamp,
            () => Current != null && ConnectionDisplay.Connected, () => settings.TrackingTimeoutMs);
        ConnectionDisplay.Changed += OnStateChanged;
        GazeDisplay.Changed += OnStateChanged;
        display.Changed += OnStateChanged;
    }

    public event Action<string>? InputError;
    public event EventHandler? StateChanged;
    public event Action? ToggleCursorControlRequested;
    public event Action? ReconnectRequested;
    public event Action<bool>? MovementModeRequested;
    public TrackingConnectionDisplayState ConnectionDisplay { get; }
    public TrackingGazeDisplayState GazeDisplay { get; }
    public TrackingDisplayState Display => display;
    public KeyboardClick KeyboardClick => keyboardClick;
    public BeamTrackingClient? Current => connection.Current;
    public Rectangle Bounds => connection.Bounds;
    public bool CursorEnabled => cursorControl.Enabled;
    public bool WaitingForResume => cursorControl.WaitingForResume;
    public long LastSampleAt => freshness.LastSampleAt;

    public void RequestToggleCursorControl() => ToggleCursorControlRequested?.Invoke();
    public void RequestReconnect() => ReconnectRequested?.Invoke();
    public void RequestMovementMode(bool hold) => MovementModeRequested?.Invoke(hold);

    public void Connect(Rectangle bounds)
    {
        connection.Disconnect();
        ConnectionDisplay.SetDisconnected();
        freshness.Reset();
        GazeDisplay.Clear();
        connection.Connect(bounds);
        ConnectionDisplay.SetConnected();
    }

    public BeamTrackingClient? Detach()
    {
        freshness.Invalidate();
        GazeDisplay.Clear();
        BeamTrackingClient? client = connection.Detach();
        ConnectionDisplay.SetDisconnected();
        return client;
    }

    public void Disconnect()
    {
        connection.Disconnect();
        freshness.Reset();
        GazeDisplay.Clear();
        ConnectionDisplay.SetDisconnected();
    }

    public TrackingPollResult<UserState> Poll()
    {
        BeamTrackingClient client = Current
            ?? throw new InvalidOperationException("Cannot poll before connecting to Beam.");
        return poller.Poll(client, settings.TrackingTimeoutMs);
    }

    public bool IsFresh() =>
        Current != null && ConnectionDisplay.Connected &&
        freshness.IsFresh(timestamp(), settings.TrackingTimeoutMs);

    public void InvalidateGaze()
    {
        freshness.Invalidate();
        GazeDisplay.Clear();
    }

    public void MarkFaulted()
    {
        ConnectionDisplay.SetFaulted();
        InvalidateGaze();
    }

    public CursorEnableResult TryEnable(bool hotkeyRegistered, bool recordingGame,
        bool recordingStarting, bool selectionRequested) =>
        cursorControl.TryEnable(hotkeyRegistered, inputGate.IsBlocked, recordingGame, recordingStarting,
            selectionRequested, IsFresh());

    public bool PauseCursor() => cursorControl.Pause();

    public TrackingLossResult OnTrackingLost(bool autoResume, int maximumMs)
    {
        InvalidateGaze();
        return cursorControl.OnTrackingLost(autoResume, maximumMs);
    }

    public TrackingResumeResult OnFreshGaze(int maximumMs) => cursorControl.OnFreshGaze(maximumMs);

    public bool MoveCursor(BeamPoint raw, PointF corrected, TrackingConfidence confidence, bool hold, out int error) =>
        cursorMovement.Process(raw, corrected, confidence, hold, out error);

    public bool CanClick() => cursorControl.Enabled && !inputGate.IsBlocked && IsFresh();

    public bool ReleaseClick() => keyboardClick.Release();

    public void StopInput()
    {
        if (inputDisposed) return;
        inputDisposed = true;
        keyboardClick.Dispose();
    }

    public void ApplySettings(AppSettings settings)
    {
        this.settings = settings;
        cursor.ApplySettings(settings);
    }

    public void ResetFilter() => cursor.Reset();

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try { StopInput(); }
        finally
        {
            try { connection.Dispose(); }
            finally
            {
                ConnectionDisplay.SetDisconnected();
                InvalidateGaze();
                ConnectionDisplay.Changed -= OnStateChanged;
                GazeDisplay.Changed -= OnStateChanged;
                display.Changed -= OnStateChanged;
                InputError = null;
                ToggleCursorControlRequested = null;
                ReconnectRequested = null;
                MovementModeRequested = null;
                StateChanged = null;
            }
        }
    }

    private void OnStateChanged(object? sender, EventArgs e) =>
        StateChanged?.Invoke(this, EventArgs.Empty);

}
