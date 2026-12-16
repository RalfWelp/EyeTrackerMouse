namespace EyeTrackerMouse;

internal sealed class PauseHotkeyHost(
    Func<IntPtr, int, AppSettings, bool>? register = null,
    Func<IntPtr, int, bool>? unregister = null) : IDisposable
{
    private readonly Func<IntPtr, int, AppSettings, bool> register = register ?? WindowsInput.RegisterPauseHotkey;
    private readonly Func<IntPtr, int, bool> unregister = unregister ?? WindowsInput.UnregisterPauseHotkey;
    private readonly HashSet<int> registeredIds = [];
    private IntPtr handle;

    public bool IsAttached => handle != IntPtr.Zero;
    public IntPtr WindowHandle => handle;

    public void Attach(IntPtr windowHandle)
    {
        if (windowHandle == IntPtr.Zero)
            throw new ArgumentException("A valid window handle is required.", nameof(windowHandle));
        if (IsAttached && handle != windowHandle && registeredIds.Count > 0)
            throw new InvalidOperationException("Unregister pause hotkeys before changing the host window.");
        handle = windowHandle;
    }

    public bool Register(int id, AppSettings settings)
    {
        if (!IsAttached) return false;
        bool success = register(handle, id, settings);
        if (success) registeredIds.Add(id);
        return success;
    }

    public bool Unregister(int id)
    {
        if (!IsAttached) return false;
        bool success = unregister(handle, id);
        if (success) registeredIds.Remove(id);
        return success;
    }

    public bool IsHotkeyMessage(int message, IntPtr wParam)
    {
        long id = wParam.ToInt64();
        return message == WindowsInput.HotkeyMessage && id is >= int.MinValue and <= int.MaxValue &&
            registeredIds.Contains((int)id);
    }

    public void Detach()
    {
        handle = IntPtr.Zero;
        registeredIds.Clear();
    }

    public void Dispose() => Detach();
}
