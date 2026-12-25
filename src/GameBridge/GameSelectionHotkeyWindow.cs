namespace EyeTrackerMouse;

internal sealed class GameSelectionHotkeyWindow : NativeWindow, IDisposable
{
    private const int DestroyMessage = 0x0002;
    private static readonly IntPtr MessageOnlyParent = new(-3);
    private readonly GameBridgeSelectionController selection;
    private bool disposing;

    public GameSelectionHotkeyWindow(GameBridgeSelectionController selection)
    {
        this.selection = selection;
        CreateHandle(new CreateParams { Caption = "Project Heimdall game hotkeys", Parent = MessageOnlyParent });
    }

    public event Action<long>? HotkeyPressed;

    protected override void WndProc(ref Message message)
    {
        long id = message.WParam.ToInt64();
        if (message.Msg == WindowsInput.HotkeyMessage &&
            id is GameSelectionHotkeys.Previous or GameSelectionHotkeys.Next or
                GameSelectionHotkeys.LeftClick or GameSelectionHotkeys.RightClick or GameSelectionHotkeys.ModeToggle)
        {
            HotkeyPressed?.Invoke(id);
            return;
        }
        if (message.Msg == DestroyMessage)
        {
            if (!disposing)
                selection.StopSelectionForError("Game selection hotkey window closed; restart the application.", Handle);
            selection.HandleDestroyed(Handle);
        }
        base.WndProc(ref message);
    }

    public void Dispose()
    {
        if (disposing) return;
        disposing = true;
        if (Handle != IntPtr.Zero) DestroyHandle();
    }
}
