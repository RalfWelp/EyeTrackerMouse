using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace EyeTrackerMouse;

internal static class ThemeManager
{
    private static readonly Color DarkBackground = Color.FromArgb(30, 30, 30);
    private static readonly Color DarkForeground = Color.FromArgb(204, 204, 204);
    private static readonly Color DarkInput = Color.FromArgb(60, 60, 60);
    private static readonly Color DarkBorder = Color.FromArgb(80, 80, 80);
    private static readonly Color DarkHover = Color.FromArgb(73, 73, 73);
    private static readonly Color DarkSelection = Color.FromArgb(0, 122, 204);
    private static readonly ConditionalWeakTable<Form, WindowTheme> WindowThemes = new();

    public static void Apply(Control root, AppTheme theme)
    {
        bool dark = theme == AppTheme.Dark;
        if (root is Form form)
        {
            WindowTheme windowTheme = WindowThemes.GetValue(form, static window =>
            {
                var state = new WindowTheme();
                window.HandleCreated += (_, _) => ApplyTitleBar(window, state.Dark);
                return state;
            });
            windowTheme.Dark = dark;
            if (form.IsHandleCreated) ApplyTitleBar(form, dark);
        }

        ApplyToControl(root, dark);
    }

    private static void ApplyToControl(Control control, bool dark)
    {
        Color background = dark ? DarkBackground : SystemColors.Control;
        Color foreground = dark ? DarkForeground : SystemColors.ControlText;
        Color input = dark ? DarkInput : SystemColors.Window;
        control.ForeColor = foreground;
        control.BackColor = control is TextBoxBase or ComboBox or NumericUpDown or ListView ? input : background;

        if (control is Button button)
        {
            button.UseVisualStyleBackColor = false;
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = dark ? DarkBorder : SystemColors.ControlDark;
            button.FlatAppearance.MouseOverBackColor = dark ? DarkHover : SystemColors.ControlLight;
            button.FlatAppearance.MouseDownBackColor = dark ? DarkSelection : SystemColors.ControlDark;
            button.BackColor = dark ? DarkInput : SystemColors.Control;
            button.Padding = new Padding(6, 3, 6, 3);
        }
        else if (control is RadioButton radio)
        {
            radio.UseVisualStyleBackColor = false;
            radio.FlatStyle = dark ? FlatStyle.Flat : FlatStyle.Standard;
        }
        else if (control is CheckBox check)
        {
            check.UseVisualStyleBackColor = false;
            check.FlatStyle = dark ? FlatStyle.Flat : FlatStyle.Standard;
        }
        else if (control is ComboBox combo)
        {
            combo.DrawItem -= DrawComboItem;
            combo.FlatStyle = dark ? FlatStyle.Flat : FlatStyle.Standard;
            combo.DrawMode = dark ? DrawMode.OwnerDrawFixed : DrawMode.Normal;
            if (dark) combo.DrawItem += DrawComboItem;
        }

        foreach (Control child in control.Controls)
            ApplyToControl(child, dark);
    }

    private static void DrawComboItem(object? sender, DrawItemEventArgs e)
    {
        if (sender is not ComboBox combo || e.Index < 0) return;
        bool selected = (e.State & DrawItemState.Selected) != 0;
        Color background = selected ? DarkSelection : combo.BackColor;
        using var brush = new SolidBrush(background);
        e.Graphics.FillRectangle(brush, e.Bounds);
        TextRenderer.DrawText(e.Graphics, combo.GetItemText(combo.Items[e.Index]), e.Font ?? combo.Font,
            e.Bounds, combo.ForeColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        e.DrawFocusRectangle();
    }

    private static void ApplyTitleBar(Form form, bool dark)
        => ApplyTitleBar(form.Handle, dark);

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

    private sealed class WindowTheme
    {
        public bool Dark { get; set; }
    }
}
