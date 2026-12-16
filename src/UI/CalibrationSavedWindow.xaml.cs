using System.Windows;
using System.Windows.Interop;

namespace EyeTrackerMouse;

public partial class CalibrationSavedWindow : Window
{
    internal CalibrationSavedWindow(Window owner, double fitRmsError, bool manualCorrectionActive)
    {
        Resources["Action"] = owner.FindResource("Action");
        Resources["SecondaryAction"] = owner.FindResource("SecondaryAction");
        InitializeComponent();
        Owner = owner;
        Icon = owner.Icon;
        FitRmsError.Text = $"{fitRmsError:F1} px";
        ManualCorrectionNotice.Visibility = manualCorrectionActive ? Visibility.Visible : Visibility.Collapsed;
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(new WindowInteropHelper(this).Handle, true);
    }

    private void OpenOverlayTest(object sender, RoutedEventArgs e) => DialogResult = true;
}
