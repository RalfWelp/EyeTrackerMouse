using System.Diagnostics;
using System.Runtime.InteropServices;

namespace EyeTrackerMouse;

internal static class ThemeManager
{
    internal static void ApplyTitleBar(IntPtr handle, bool dark)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763)) return;
        int attribute = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 18985) ? 20 : 19;
        int value = dark ? 1 : 0;
        int result = DwmSetWindowAttribute(handle, attribute, ref value, sizeof(int));
        if (result != 0)
            Trace.TraceWarning($"Could not set the title bar theme (HRESULT 0x{result:X8}).");
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
