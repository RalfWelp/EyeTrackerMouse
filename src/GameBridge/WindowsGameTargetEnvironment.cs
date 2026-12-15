using System.Drawing;
using System.Runtime.InteropServices;

namespace EyeTrackerMouse;

internal sealed class WindowsGameTargetEnvironment : IGameTargetEnvironment
{
    public IEnumerable<Rectangle> Screens => Screen.AllScreens.Select(screen => screen.Bounds);
    public IntPtr ForegroundWindow => GetForegroundWindow();

    public bool TryGetWindowBounds(IntPtr window, out GameWindowBounds bounds, out int error)
    {
        bool success = GetWindowRect(window, out NativeRectangle rectangle);
        error = success ? 0 : Marshal.GetLastWin32Error();
        bounds = new(rectangle.Left, rectangle.Top, rectangle.Right, rectangle.Bottom);
        return success;
    }

    public bool TrySetCursorPosition(Point point, out int error) =>
        WindowsInput.SetCursorPosition(point.X, point.Y, out error);

    public bool TryGetCursorPosition(out Point point, out int error) =>
        WindowsInput.GetCursorPosition(out point, out error);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRectangle { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr window, out NativeRectangle rectangle);
}
