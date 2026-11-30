namespace EyeTrackerMouse;

internal static class ThemeManager
{
    public static void Apply(Control root, AppTheme theme)
    {
        bool dark = theme == AppTheme.Dark;
        Color background = dark ? Color.FromArgb(32, 32, 32) : SystemColors.Control;
        Color foreground = dark ? Color.WhiteSmoke : SystemColors.ControlText;
        Color input = dark ? Color.FromArgb(55, 55, 55) : SystemColors.Window;
        ApplyToControl(root, background, foreground, input);
    }

    private static void ApplyToControl(Control control, Color background, Color foreground, Color input)
    {
        control.ForeColor = foreground;
        control.BackColor = control is TextBoxBase or ComboBox or NumericUpDown ? input : background;
        if (control is Button button)
        {
            button.UseVisualStyleBackColor = false;
            button.BackColor = input;
        }
        foreach (Control child in control.Controls)
            ApplyToControl(child, background, foreground, input);
    }
}
