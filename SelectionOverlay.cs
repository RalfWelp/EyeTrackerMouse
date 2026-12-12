using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using EyeTrackerMouse.Targeting;

namespace EyeTrackerMouse;

internal sealed class SelectionOverlay : Form
{
    private GameNode? lastNode;
    private Rectangle lastBounds;
    private AppSettings? lastSettings;
    private int lastPosition;
    private int lastCount;

    public SelectionOverlay()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.None;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000;
            return parameters;
        }
    }

    public void UpdateSelection(SelectedCandidate selected, GameWindow window, AppSettings settings)
    {
        double[] rect = selected.Node.Rect;
        Rectangle desktop = SystemInformation.VirtualScreen;
        double left = Math.Max(Math.Max(rect[0] - settings.SelectionBorderWidth, window.X), desktop.Left);
        double top = Math.Max(Math.Max(rect[1] - settings.SelectionBorderWidth, window.Y), desktop.Top);
        double right = Math.Min(Math.Min(rect[0] + rect[2] + settings.SelectionBorderWidth,
            (double)window.X + window.Width), desktop.Right);
        double bottom = Math.Min(Math.Min(rect[1] + rect[3] + settings.SelectionBorderWidth,
            (double)window.Y + window.Height), desktop.Bottom);
        if (!double.IsFinite(left) || !double.IsFinite(top) || !double.IsFinite(right) ||
            !double.IsFinite(bottom) || right <= left || bottom <= top)
        {
            Hide();
            lastNode = null;
            return;
        }
        var bounds = Rectangle.FromLTRB((int)Math.Floor(left), (int)Math.Floor(top),
            (int)Math.Ceiling(right), (int)Math.Ceiling(bottom));
        if ((long)bounds.Width * bounds.Height > 16000000)
            throw new InvalidOperationException("Selection overlay is too large to render.");
        if (Visible && lastNode is GameNode previous && previous.Id == selected.Node.Id &&
            previous.Rect.SequenceEqual(rect) && lastBounds == bounds && lastSettings == settings &&
            lastPosition == selected.Position && lastCount == selected.Count) return;

        using var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppPArgb);
        using (Graphics graphics = Graphics.FromImage(bitmap))
        {
            var frame = new RectangleF((float)(rect[0] - bounds.Left), (float)(rect[1] - bounds.Top),
                (float)rect[2], (float)rect[3]);
            if (!float.IsFinite(frame.X) || !float.IsFinite(frame.Y) || !float.IsFinite(frame.Width) ||
                !float.IsFinite(frame.Height) || frame.Width <= 0 || frame.Height <= 0)
                throw new InvalidOperationException("Selection overlay has invalid dimensions.");
            DrawFrame(graphics, frame, settings);
            if (frame.Width >= 70 && frame.Height >= 35 && frame.Top >= 0)
            {
                using var labelBrush = new SolidBrush(Color.FromArgb(
                    (int)Math.Round(settings.SelectionOpacityPercent * 255 / 100.0), Color.White));
                graphics.DrawString($"{selected.Position} / {selected.Count}", SystemFonts.DefaultFont,
                    labelBrush, frame.Left + settings.SelectionBorderWidth + 4, frame.Top + settings.SelectionBorderWidth + 3);
            }
        }
        if (!Visible) Show();
        Present(bitmap, bounds.Location);
        lastNode = selected.Node;
        lastBounds = bounds;
        lastSettings = settings;
        lastPosition = selected.Position;
        lastCount = selected.Count;
    }

    internal static void DrawFrame(Graphics graphics, RectangleF rect, AppSettings settings)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        float radius = Math.Min(settings.SelectionCornerRadius, Math.Min(rect.Width, rect.Height) / 2);
        using var path = new GraphicsPath();
        if (radius <= 0) path.AddRectangle(rect);
        else
        {
            float diameter = radius * 2;
            path.AddArc(rect.Left, rect.Top, diameter, diameter, 180, 90);
            path.AddArc(rect.Right - diameter, rect.Top, diameter, diameter, 270, 90);
            path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(rect.Left, rect.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
        }
        int alpha = (int)Math.Round(settings.SelectionOpacityPercent * 255 / 100.0);
        Color start = Color.FromArgb(alpha, Color.FromArgb(settings.SelectionGradientStartRgb));
        Color end = Color.FromArgb(alpha, Color.FromArgb(settings.SelectionGradientEndRgb));
        using var brush = new LinearGradientBrush(rect, start, end, LinearGradientMode.ForwardDiagonal);
        using var pen = new Pen(brush, settings.SelectionBorderWidth) { LineJoin = LineJoin.Round };
        graphics.DrawPath(pen, path);
    }

    private void Present(Bitmap bitmap, Point location)
    {
        IntPtr screen = GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not obtain the screen DC.");
        IntPtr memory = IntPtr.Zero;
        IntPtr image = IntPtr.Zero;
        IntPtr previous = IntPtr.Zero;
        try
        {
            memory = CreateCompatibleDC(screen);
            if (memory == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not create the overlay DC.");
            image = bitmap.GetHbitmap(Color.FromArgb(0));
            previous = SelectObject(memory, image);
            if (previous == IntPtr.Zero || previous == new IntPtr(-1))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not select the overlay bitmap.");
            var position = new NativePoint(location.X, location.Y);
            var size = new NativeSize(bitmap.Width, bitmap.Height);
            var source = new NativePoint(0, 0);
            var blend = new BlendFunction { SourceConstantAlpha = 255, AlphaFormat = 1 };
            if (!UpdateLayeredWindow(Handle, screen, ref position, ref size, memory, ref source, 0, ref blend, 2))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not display the selection overlay.");
        }
        finally
        {
            if (previous != IntPtr.Zero && previous != new IntPtr(-1)) SelectObject(memory, previous);
            if (image != IntPtr.Zero) DeleteObject(image);
            if (memory != IntPtr.Zero) DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint(int x, int y) { public int X = x, Y = y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize(int width, int height) { public int Width = width, Height = height; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct BlendFunction { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr window, IntPtr dc);
    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr SelectObject(IntPtr dc, IntPtr value);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr value);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr destination, ref NativePoint position,
        ref NativeSize size, IntPtr source, ref NativePoint sourcePosition, int colorKey, ref BlendFunction blend, int flags);
}
