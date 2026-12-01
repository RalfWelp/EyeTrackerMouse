using System.ComponentModel;
using System.Runtime.InteropServices;

namespace EyeTrackerMouse;

internal sealed class KeyboardClick : IDisposable
{
    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x100;
    private const int WmKeyUp = 0x101;
    private const int WmSysKeyDown = 0x104;
    private const int WmSysKeyUp = 0x105;
    private const int LlkhfInjected = 0x10;
    private readonly HookProc callback;
    private readonly Action<string> onError;
    private readonly Func<bool> canClick;
    private readonly Func<bool, bool> sendMouseButton;
    private IntPtr hook;
    private bool consumedKey;
    private bool keyDown;
    private bool mouseDown;
    private Keys key;
    public bool KeyHeld => keyDown;
    public bool IsInstalled => hook != IntPtr.Zero;

    public KeyboardClick(Func<bool> canClick, Action<string> onError, Func<bool, bool>? sendMouseButton = null)
    {
        this.canClick = canClick;
        this.onError = onError;
        this.sendMouseButton = sendMouseButton ?? SendMouseButton;
        callback = Hook;
    }

    public void Configure(bool active, Keys clickKey)
    {
        if (keyDown) throw new InvalidOperationException("Release the click key before changing its configuration.");
        if (hook != IntPtr.Zero)
        {
            if (!Release()) throw new Win32Exception("Could not release the simulated mouse button.");
            if (!UnhookWindowsHookEx(hook)) throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not remove the keyboard hook.");
            hook = IntPtr.Zero;
            consumedKey = false;
        }
        key = clickKey;
        if (!active) return;
        keyDown = WindowsInput.IsKeyDown(key);
        hook = SetWindowsHookEx(WhKeyboardLl, callback, GetModuleHandle(null), 0);
        if (hook == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not install the keyboard hook.");
    }

    public bool Release()
    {
        if (!mouseDown) return true;
        if (!sendMouseButton(false)) return false;
        mouseDown = false;
        return true;
    }

    private IntPtr Hook(int code, IntPtr message, IntPtr data)
    {
        if (code < 0) return CallNextHookEx(hook, code, message, data);
        var keyboard = Marshal.PtrToStructure<KeyboardData>(data);
        if (keyboard.VirtualKey != (uint)key || (keyboard.Flags & LlkhfInjected) != 0)
            return CallNextHookEx(hook, code, message, data);

        int msg = unchecked((int)message.ToInt64());
        bool down = msg == WmKeyDown || msg == WmSysKeyDown;
        bool up = msg == WmKeyUp || msg == WmSysKeyUp;
        if (ProcessKey(down, up, WindowsInput.AnyModifierDown())) return (IntPtr)1;
        return CallNextHookEx(hook, code, message, data);
    }

    internal bool ProcessKey(bool down, bool up, bool modifierDown)
    {
        if (down && consumedKey) return true;
        bool firstDown = down && !keyDown;
        if (down) keyDown = true;
        if (up) keyDown = false;
        if (firstDown && canClick() && !modifierDown)
        {
            consumedKey = true;
            if (sendMouseButton(true)) mouseDown = true;
            else onError($"Windows could not press the mouse button (error {Marshal.GetLastWin32Error()}).");
            return true;
        }
        if (up && consumedKey)
        {
            consumedKey = false;
            if (!Release()) onError($"Windows could not release the mouse button (error {Marshal.GetLastWin32Error()}).");
            return true;
        }
        return false;
    }

    private static bool SendMouseButton(bool down)
    {
        var input = new Input { Type = 0, Data = new InputUnion { Mouse = new MouseInput { Flags = down ? 0x0002u : 0x0004u } } };
        return SendInput(1, [input], Marshal.SizeOf<Input>()) == 1;
    }

    public void Dispose()
    {
        if (!Release()) onError($"Windows could not release the mouse button (error {Marshal.GetLastWin32Error()}).");
        if (hook != IntPtr.Zero && !UnhookWindowsHookEx(hook))
            onError($"Windows could not remove the keyboard hook (error {Marshal.GetLastWin32Error()}).");
        hook = IntPtr.Zero;
    }

    private delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);
    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardData { public uint VirtualKey, ScanCode, Flags, Time; public UIntPtr ExtraInfo; }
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
    private static extern IntPtr SetWindowsHookEx(int id, HookProc callback, IntPtr module, uint threadId);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? name);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] inputs, int size);
}
