using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;

namespace EyeTrackerMouse;

public partial class ErrorWindow : Window
{
    internal ErrorWindow(Window owner, string title, string message)
    {
        Resources["Action"] = owner.FindResource("Action");
        InitializeComponent();
        Owner = owner;
        Icon = owner.Icon;
        Title = title;
        ErrorHeading.Text = $"{title} error";
        ErrorMessage.Text = message;
        AutomationProperties.SetName(ErrorMessage, $"{title} error details");
        AutomationProperties.SetName(CloseError, $"Close {title.ToLowerInvariant()} error");
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(new WindowInteropHelper(this).Handle, true);
    }
}
