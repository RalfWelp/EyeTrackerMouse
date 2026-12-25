using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using EyeTrackerMouse.Targeting;

namespace EyeTrackerMouse;

internal sealed class GameBridgeRuntime : IDisposable
{
    private readonly GameBridgeController controller;
    private readonly GameBridgeSelectionController selection;
    private readonly GameSelectionHotkeyWindow hotkeyWindow;
    private readonly IGameBridgeOverlayFactory overlayFactory;
    private readonly Func<(bool Foreground, IntPtr Window)> gameForeground;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(25) };
    private IGameBridgeOverlay? overlay;
    private ISelectionOverlay? selectionOverlay;
    private long nextDebugOverlayUpdate;
    private long drawnSnapshotTicks;
    // Timer while the debug overlay is shown: Windows rounds to its ~15.6 ms tick, so this
    // repaints about once per game frame at 60 Hz. Otherwise 25 ms suffices for selection.
    private static readonly TimeSpan OverlayInterval = TimeSpan.FromMilliseconds(10);
    private static readonly TimeSpan IdleInterval = TimeSpan.FromMilliseconds(25);
    private bool disposed;

    public GameBridgeRuntime(GameBridgeController controller, GameSelectionHotkeyWindow hotkeyWindow,
        IGameBridgeOverlayFactory overlayFactory,
        Func<(bool Foreground, IntPtr Window)>? gameForeground = null)
    {
        this.controller = controller;
        selection = controller.Selection;
        this.hotkeyWindow = hotkeyWindow;
        this.overlayFactory = overlayFactory;
        this.gameForeground = gameForeground ?? GetGameForeground;
        timer.Tick += OnTimerTick;
        controller.StateChanged += OnControllerStateChanged;
        hotkeyWindow.HotkeyPressed += OnHotkeyPressed;
        OnControllerStateChanged(this, EventArgs.Empty);
    }

    public event EventHandler? Updated;
    public GameBridgeStatus? Status { get; private set; }
    public bool SelectionReady { get; private set; }

    private void OnTimerTick(object? sender, EventArgs e) => Refresh();

    private void OnControllerStateChanged(object? sender, EventArgs e)
    {
        if (controller.ActiveBridge != null) timer.Start();
        else
        {
            timer.Stop();
            overlay?.Dispose();
            overlay = null;
            selectionOverlay?.Dispose();
            selectionOverlay = null;
        }
        Refresh();
    }

    private void OnHotkeyPressed(long id)
    {
        if (id == GameSelectionHotkeys.ModeToggle)
        {
            if (controller.ActiveBridge != null && !controller.SupportsClicks && !selection.ClickInProgress)
            {
                controller.CycleAimMode();
                Refresh();
            }
            return;
        }
        if (id is GameSelectionHotkeys.LeftClick or GameSelectionHotkeys.RightClick)
        {
            if (selection.ClickInProgress) return;
            string? shownId = selectionOverlay?.Visible == true ? selection.Current?.Node.Id : null;
            string? shownScreen = selection.Screen;
            Refresh();
            var (foreground, gameWindow) = gameForeground();
            if (selection.TryClick(shownId, shownScreen, foreground, gameWindow,
                id == GameSelectionHotkeys.RightClick)) Refresh();
            else Updated?.Invoke(this, EventArgs.Empty);
            return;
        }
        if (id is GameSelectionHotkeys.Previous or GameSelectionHotkeys.Next)
        {
            if (selection.ClickInProgress) return;
            Refresh();
            if (selection.TryRotate(gameForeground().Foreground, id == GameSelectionHotkeys.Previous ? -1 : 1))
                Refresh();
        }
    }

    public void Refresh()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        IntPtr hotkeyHandle = hotkeyWindow.Handle;
        if (hotkeyHandle == IntPtr.Zero && selection.SelectionRequested)
            selection.StopSelectionForError("Game selection hotkey window closed; restart the application.", IntPtr.Zero);
        selection.CheckClickErrors(hotkeyHandle);
        if (controller.ActiveBridge == null)
        {
            selection.RefreshModeKey(false, hotkeyHandle);
            Status = null;
            SelectionReady = false;
            Updated?.Invoke(this, EventArgs.Empty);
            return;
        }

        var (foreground, gameWindow) = gameForeground();
        selection.RefreshModeKey(!controller.SupportsClicks && foreground && gameWindow != IntPtr.Zero, hotkeyHandle);
        GameBridgeStatus bridgeStatus = controller.GetStatus(foreground)
            ?? throw new InvalidOperationException("The game listener stopped during refresh.");
        long now = bridgeStatus.NowTicks;
        GameBridgeState current = bridgeStatus.State;
        bool selectionReady = selection.RefreshSelection(current, now, foreground, gameWindow, hotkeyHandle);
        if (!controller.SupportsClicks && controller.ActiveBridge is GameBridge activeBridge)
            selection.UpdateAimLock(current, now, selectionReady, activeBridge.SendToGame);
        if (bridgeStatus.ShowOverlay)
        {
            overlay ??= overlayFactory.CreateDebugOverlay();
            // Repaint on every new snapshot, and at least every 100 ms (clicks, staleness).
            if (current.LastSnapshotTicks != drawnSnapshotTicks || now >= nextDebugOverlayUpdate || !overlay.Visible)
            {
                overlay.UpdateSnapshot(current.Snapshot!, bridgeStatus.RecentClick, null,
                    current.DrgFrame is DrgFrame drgFrame ? DrgProtocol.ToOverlayProbes(drgFrame, current.DrgVisibility) : null,
                    current.LastSnapshotTicks,
                    current.DrgFrame != null ? $"{selection.GazeOffsetLabel}\n{selection.AimLockLabel}" : null);
                drawnSnapshotTicks = current.LastSnapshotTicks;
                nextDebugOverlayUpdate = now + Stopwatch.Frequency / 10;
            }
            if (!overlay.Visible) overlay.Show();
            if (timer.Interval != OverlayInterval) timer.Interval = OverlayInterval;
        }
        else
        {
            overlay?.Hide();
            if (timer.Interval != IdleInterval) timer.Interval = IdleInterval;
        }
        if (selectionReady && current.Snapshot is GameSnapshot activeSnapshot &&
            selection.Current is SelectedCandidate activeSelection)
        {
            try
            {
                selectionOverlay ??= overlayFactory.CreateSelectionOverlay();
                selectionOverlay.UpdateSelection(activeSelection, activeSnapshot.Window, controller.Settings);
            }
            catch (Exception ex) when (ex is Win32Exception or ExternalException or ArgumentException or InvalidOperationException)
            {
                selectionOverlay?.Hide();
                selection.StopSelectionForError($"Could not display the selection overlay: {ex.Message}", hotkeyHandle);
                selectionReady = false;
            }
        }
        else selectionOverlay?.Hide();
        selection.FollowAim(current.Snapshot, selectionReady, selectionOverlay?.Visible == true, gameWindow);
        if (current.Snapshot is GameSnapshot snapshot) controller.UpdateDiagnostics(snapshot, now);
        Status = bridgeStatus;
        SelectionReady = selectionReady;
        Updated?.Invoke(this, EventArgs.Empty);
    }

    private (bool Foreground, IntPtr Window) GetGameForeground()
    {
        string processName = controller.CurrentProfile.ProcessName;
        IntPtr window = GetForegroundWindow();
        if (window == IntPtr.Zero || GetWindowThreadProcessId(window, out uint processId) == 0) return (false, window);
        try
        {
            using Process process = Process.GetProcessById((int)processId);
            return (string.Equals(process.ProcessName, processName, StringComparison.OrdinalIgnoreCase), window);
        }
        catch (ArgumentException) { return (false, window); }
        catch (InvalidOperationException) { return (false, window); }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        controller.StateChanged -= OnControllerStateChanged;
        hotkeyWindow.HotkeyPressed -= OnHotkeyPressed;
        timer.Stop();
        timer.Tick -= OnTimerTick;
        try { selection.StopSelection(hotkeyWindow.Handle); }
        finally
        {
            overlay?.Dispose();
            selectionOverlay?.Dispose();
        }
    }
}
