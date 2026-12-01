using System.Runtime.InteropServices;

namespace EyeTrackerMouse;

internal static class WindowsInput
{
    public const int HotkeyMessage = 0x0312;
    private const uint ModNoRepeat = 0x4000;
    private const int VkF9 = 0x78;

    public static bool RegisterPauseHotkey(IntPtr window, int id, AppSettings settings) =>
        RegisterHotKey(window, id, ModNoRepeat | (settings.Alt ? 1u : 0u) |
            (settings.Control ? 2u : 0u) | (settings.Shift ? 4u : 0u), (int)settings.PauseKey);

    public static bool UnregisterPauseHotkey(IntPtr window, int id) =>
        UnregisterHotKey(window, id);

    public static bool IsMoveKeyDown() => (GetAsyncKeyState(VkF9) & 0x8000) != 0;
    public static bool IsKeyDown(Keys key) => (GetAsyncKeyState((int)key) & 0x8000) != 0;
    public static bool AnyModifierDown() =>
        (GetAsyncKeyState(0x10) & 0x8000) != 0 || (GetAsyncKeyState(0x11) & 0x8000) != 0 ||
        (GetAsyncKeyState(0x12) & 0x8000) != 0 || (GetAsyncKeyState(0x5B) & 0x8000) != 0 ||
        (GetAsyncKeyState(0x5C) & 0x8000) != 0;

    public static bool SetCursorPosition(int x, int y, out int error)
    {
        bool success = SetCursorPos(x, y);
        error = success ? 0 : Marshal.GetLastWin32Error();
        return success;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, int key);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetCursorPos(int x, int y);
}
