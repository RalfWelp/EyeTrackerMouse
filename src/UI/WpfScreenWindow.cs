using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DrawingPoint = System.Drawing.Point;
using DrawingRectangle = System.Drawing.Rectangle;

namespace EyeTrackerMouse;

internal static class WpfScreenWindow
{
    private const int WmDpiChanged = 0x02E0;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpNoOwnerZOrder = 0x0200;
    private static readonly IntPtr HwndTopmost = new(-1);

    public static void AttachToScreen(Window window, DrawingRectangle bounds)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(bounds), "Screen bounds must have a positive size.");

        window.SourceInitialized += (_, _) =>
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            HwndSource source = HwndSource.FromHwnd(handle)
                ?? throw new InvalidOperationException("Could not access the calibration window handle.");
            HwndSourceHook dpiHook = (IntPtr _, int message, IntPtr _, IntPtr _, ref bool _) =>
            {
                if (message == WmDpiChanged)
                    window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,
                        new Action(() =>
                        {
                            if (!window.IsVisible) return;
                            ApplyBounds(window, bounds, true);
                            window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,
                                new Action(() =>
                                {
                                    if (window.IsVisible) ApplyBounds(window, bounds, false);
                                }));
                        }));
                return IntPtr.Zero;
            };
            source.AddHook(dpiHook);
            window.Closed += (_, _) => source.RemoveHook(dpiHook);
            ApplyBounds(window, bounds, true);
        };
        window.Loaded += (_, _) =>
        {
            ApplyBounds(window, bounds, true);
            window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,
                new Action(() =>
                {
                    if (window.IsVisible) ApplyBounds(window, bounds, false);
                }));
        };
    }

    public static Matrix TransformToDevice(Visual visual) =>
        (PresentationSource.FromVisual(visual) as HwndSource)?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;

    public static Matrix TransformFromDevice(Visual visual) =>
        (PresentationSource.FromVisual(visual) as HwndSource)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;

    public static System.Windows.Size ToDeviceSize(System.Windows.Size size, Matrix transform)
    {
        Vector result = transform.Transform(new Vector(size.Width, size.Height));
        return new System.Windows.Size(Math.Max(0, Math.Round(result.X)), Math.Max(0, Math.Round(result.Y)));
    }

    public static DrawingPoint ToScreenPixels(System.Windows.Point point, Matrix toDevice, DrawingPoint origin)
    {
        System.Windows.Point devicePoint = toDevice.Transform(point);
        return new DrawingPoint(origin.X + (int)Math.Round(devicePoint.X),
            origin.Y + (int)Math.Round(devicePoint.Y));
    }

    public static System.Windows.Point ToLocalDips(System.Windows.Point screenPixels, DrawingPoint origin,
        Matrix fromDevice) =>
        fromDevice.Transform(new System.Windows.Point(screenPixels.X - origin.X, screenPixels.Y - origin.Y));

    private static void ApplyBounds(Window window, DrawingRectangle bounds, bool updateLogicalSize)
    {
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (!SetWindowPos(handle, HwndTopmost, bounds.Left, bounds.Top, bounds.Width, bounds.Height,
                SwpNoActivate | SwpNoOwnerZOrder))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not position the calibration window on its display.");

        if (!updateLogicalSize) return;
        uint dpi = GetDpiForWindow(handle);
        if (dpi == 0) throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not determine the display DPI.");
        window.Width = bounds.Width * 96d / dpi;
        window.Height = bounds.Height * 96d / dpi;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height,
        uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetDpiForWindow(IntPtr window);
}
