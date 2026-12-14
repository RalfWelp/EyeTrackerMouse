using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using Color = System.Windows.Media.Color;

namespace EyeTrackerMouse;

public partial class ColourPickerWindow : Window
{
    private bool updating;
    private double hue;
    private double saturation;
    private double brightness;
    internal int SelectedRgb { get; private set; }

    internal ColourPickerWindow(Window resourceOwner, int rgb)
    {
        if (rgb is < 0 or > 0xFFFFFF) throw new ArgumentOutOfRangeException(nameof(rgb));
        Resources["Action"] = resourceOwner.FindResource("Action");
        Resources["SecondaryAction"] = resourceOwner.FindResource("SecondaryAction");
        Resources["DarkSlider"] = resourceOwner.FindResource("DarkSlider");
        InitializeComponent();
        Icon = resourceOwner.Icon;
        UpdateColour(rgb, true);
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(new WindowInteropHelper(this).Handle, true);
    }

    private void ChannelChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (updating || !IsInitialized) return;
        int rgb = ((int)RedSlider.Value << 16) | ((int)GreenSlider.Value << 8) | (int)BlueSlider.Value;
        UpdateColour(rgb, true);
    }

    private void HexChanged(object sender, TextChangedEventArgs e)
    {
        if (updating || !IsInitialized) return;
        string text = ColourHex.Text.Trim();
        if (text.StartsWith('#')) text = text[1..];
        if (text.Length != 6 || !int.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb))
        {
            ColourError.Text = "Enter six hexadecimal digits, for example #32D7FF.";
            ConfirmColour.IsEnabled = false;
            return;
        }
        UpdateColour(rgb, false);
    }

    private void UpdateColour(int rgb, bool updateHex)
        => UpdateColour(rgb, updateHex, true);

    private void UpdateColour(int rgb, bool updateHex, bool updateHsv)
    {
        updating = true;
        try
        {
            SelectedRgb = rgb;
            byte red = (byte)(rgb >> 16), green = (byte)(rgb >> 8), blue = (byte)rgb;
            if (updateHsv) SetHsvFromRgb(red, green, blue);
            RedSlider.Value = red;
            GreenSlider.Value = green;
            BlueSlider.Value = blue;
            RedValue.Text = red.ToString(CultureInfo.InvariantCulture);
            GreenValue.Text = green.ToString(CultureInfo.InvariantCulture);
            BlueValue.Text = blue.ToString(CultureInfo.InvariantCulture);
            ColourPreview.Background = new SolidColorBrush(Color.FromRgb(red, green, blue));
            HueBase.Fill = new SolidColorBrush(ColourFromHsv(hue, 1, 1));
            UpdatePaletteMarkers();
            PreviewHex.Text = $"#{rgb:X6}";
            if (updateHex) ColourHex.Text = $"#{rgb:X6}";
            ColourError.Text = "";
            ConfirmColour.IsEnabled = true;
        }
        finally { updating = false; }
    }

    private void SetHsvFromRgb(byte red, byte green, byte blue)
    {
        double r = red / 255d, g = green / 255d, b = blue / 255d;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        double delta = max - min;
        brightness = max;
        saturation = max == 0 ? 0 : delta / max;
        if (delta == 0) return;
        hue = max == r ? 60 * (((g - b) / delta) % 6) :
            max == g ? 60 * ((b - r) / delta + 2) : 60 * ((r - g) / delta + 4);
        if (hue < 0) hue += 360;
    }

    private static Color ColourFromHsv(double hue, double saturation, double brightness)
    {
        double chroma = brightness * saturation;
        double x = chroma * (1 - Math.Abs(hue / 60 % 2 - 1));
        double m = brightness - chroma;
        (double r, double g, double b) = hue switch
        {
            < 60 => (chroma, x, 0d), < 120 => (x, chroma, 0d), < 180 => (0d, chroma, x),
            < 240 => (0d, x, chroma), < 300 => (x, 0d, chroma), _ => (chroma, 0d, x)
        };
        return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255),
            (byte)Math.Round((b + m) * 255));
    }

    private void UpdatePaletteMarkers()
    {
        Canvas.SetLeft(ColourMarker, Math.Clamp(saturation * SaturationValueArea.ActualWidth - ColourMarker.Width / 2,
            0, Math.Max(0, SaturationValueArea.ActualWidth - ColourMarker.Width)));
        Canvas.SetTop(ColourMarker, Math.Clamp((1 - brightness) * SaturationValueArea.ActualHeight - ColourMarker.Height / 2,
            0, Math.Max(0, SaturationValueArea.ActualHeight - ColourMarker.Height)));
        Canvas.SetLeft(HueMarker, Math.Clamp(hue / 360 * HueBand.ActualWidth - HueMarker.Width / 2,
            0, Math.Max(0, HueBand.ActualWidth - HueMarker.Width)));
    }

    private void PaletteSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (IsInitialized) UpdatePaletteMarkers();
    }

    private void PaletteDown(object sender, MouseButtonEventArgs e)
    {
        var area = (FrameworkElement)sender;
        UpdatePalette(area, e.GetPosition(area));
        if (!area.CaptureMouse())
            ColourError.Text = "Dragging is unavailable; click the palette or use the RGB controls.";
        e.Handled = true;
    }

    private void PaletteMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        var area = (FrameworkElement)sender;
        if (area.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed)
            UpdatePalette(area, e.GetPosition(area));
    }

    private void PaletteUp(object sender, MouseButtonEventArgs e)
    {
        var area = (FrameworkElement)sender;
        if (!area.IsMouseCaptured) return;
        UpdatePalette(area, e.GetPosition(area));
        area.ReleaseMouseCapture();
        e.Handled = true;
    }

    private void UpdatePalette(FrameworkElement area, System.Windows.Point point)
    {
        if (area.ActualWidth <= 0 || area.ActualHeight <= 0) return;
        if (ReferenceEquals(area, HueBand)) hue = Math.Clamp(point.X / area.ActualWidth, 0, 1) * 360;
        else
        {
            saturation = Math.Clamp(point.X / area.ActualWidth, 0, 1);
            brightness = 1 - Math.Clamp(point.Y / area.ActualHeight, 0, 1);
        }
        Color colour = ColourFromHsv(hue, saturation, brightness);
        UpdateColour((colour.R << 16) | (colour.G << 8) | colour.B, true, false);
    }

    private void Confirm(object sender, RoutedEventArgs e) => DialogResult = true;
}
