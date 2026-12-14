using System.IO;
using System.Windows;
using System.Windows.Interop;

namespace EyeTrackerMouse;

public partial class VisualProfileSaveWindow : Window
{
    private readonly OverlayProfile profile;
    private readonly string[] existingNames;
    internal bool Overwrite { get; private set; }
    internal string? NewName { get; private set; }

    internal VisualProfileSaveWindow(Window owner, OverlayProfile profile, IEnumerable<string> existingNames)
    {
        this.profile = profile;
        this.existingNames = existingNames.ToArray();
        Resources["Action"] = owner.FindResource("Action");
        Resources["SecondaryAction"] = owner.FindResource("SecondaryAction");
        InitializeComponent();
        Owner = owner;
        Icon = owner.Icon;
        Prompt.Text = $"Overwrite '{profile.Name}', or save the changes as a new profile?";
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(new WindowInteropHelper(this).Handle, true);
    }

    private void OverwriteClick(object sender, RoutedEventArgs e)
    {
        Overwrite = true;
        DialogResult = true;
    }

    private void SaveAsNewClick(object sender, RoutedEventArgs e)
    {
        string name = NewProfileName.Text.Trim();
        try
        {
            (profile with { Name = name }).Validate();
            if (existingNames.Contains(name, StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException($"A profile named '{name}' already exists.");
        }
        catch (InvalidDataException ex) { NameError.Text = ex.Message; return; }
        NewName = name;
        DialogResult = true;
    }
}
