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

    public static bool RegisterSelectionHotkey(IntPtr window, int id, Keys key, out int error, bool noRepeat = false)
    {
        bool success = RegisterHotKey(window, id, noRepeat ? ModNoRepeat : 0, (int)key);
        error = success ? 0 : Marshal.GetLastWin32Error();
        return success;
    }

    public static bool UnregisterSelectionHotkey(IntPtr window, int id, out int error)
    {
        bool success = UnregisterHotKey(window, id);
        error = success ? 0 : Marshal.GetLastWin32Error();
        return success;
    }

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

    public static bool GetCursorPosition(out Point point, out int error)
    {
        bool success = GetCursorPos(out point);
        error = success ? 0 : Marshal.GetLastWin32Error();
        return success;
    }

    public static bool SendMouseButton(bool right, bool down)
    {
        uint flags = right ? (down ? 0x0008u : 0x0010u) : (down ? 0x0002u : 0x0004u);
        var input = new Input { Type = 0, Data = new InputUnion { Mouse = new MouseInput { Flags = flags } } };
        return SendInput(1, [input], Marshal.SizeOf<Input>()) == 1;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input { public uint Type; public InputUnion Data; }
    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeyboardInput Keyboard;
        [FieldOffset(0)] public HardwareInput Hardware;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput { public int X, Y; public uint MouseData, Flags, Time; public UIntPtr ExtraInfo; }
    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput { public ushort VirtualKey, ScanCode; public uint Flags, Time; public UIntPtr ExtraInfo; }
    [StructLayout(LayoutKind.Sequential)]
    private struct HardwareInput { public uint Message; public ushort Low, High; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] inputs, int size);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, int key);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetCursorPos(out Point point);
}
