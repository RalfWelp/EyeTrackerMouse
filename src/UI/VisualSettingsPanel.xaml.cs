using System.IO;
using System.Windows;
using System.Windows.Media;
using Wpf = System.Windows.Controls;

namespace EyeTrackerMouse;

public partial class VisualSettingsPanel : Wpf.UserControl
{
    private sealed record ProfileOption(string? Name)
    {
        public string Label => Name ?? "New profile (unsaved)";
        public override string ToString() => Label;
    }

    private MainForm? backend;
    private readonly Dictionary<string, OverlayProfile> drafts = new(StringComparer.Ordinal);
    private OverlayProfile? newDraft;
    private int startRgb;
    private int endRgb;
    private bool updating;
    private bool committing;

    public VisualSettingsPanel() => InitializeComponent();

    internal void Initialize(MainForm form)
    {
        backend = form;
        form.SettingsChanged += (_, _) => { if (!committing) RefreshProfiles(); };
        RefreshProfiles();
    }

    internal void RefreshProfiles() => RefreshProfiles((OverlayEditorProfile.SelectedItem as ProfileOption)?.Name,
        OverlayEditorProfile.SelectedItem is ProfileOption { Name: null });

    private void RefreshProfiles(string? selectedName, bool selectNew = false)
    {
        if (backend == null) return;
        OverlayProfileSet profiles = backend.CurrentSettings.GetOverlayProfiles();
        var options = profiles.Profiles.Select(profile => new ProfileOption(profile.Name)).ToList();
        foreach (string name in drafts.Keys.Where(name => !profiles.Profiles.Any(profile => profile.Name == name)))
            options.Add(new ProfileOption(name));
        if (newDraft != null) options.Add(new ProfileOption(null));
        ProfileOption selected = (selectNew ? options.FirstOrDefault(option => option.Name == null) :
            options.FirstOrDefault(option => option.Name == selectedName))
            ?? options.First(option => option.Name == profiles.ActiveName);
        updating = true;
        try
        {
            OverlayEditorProfile.ItemsSource = options;
            OverlayEditorProfile.SelectedItem = selected;
            LoadSelected(selected, profiles);
        }
        finally { updating = false; }
    }

    private void LoadSelected(ProfileOption option, OverlayProfileSet profiles)
    {
        OverlayProfile profile = option.Name == null
            ? newDraft ?? throw new InvalidOperationException("The new profile draft is unavailable.")
            : drafts.TryGetValue(option.Name, out OverlayProfile? draft) ? draft
            : profiles.Profiles.First(item => item.Name == option.Name);
        OverlayProfileName.IsReadOnly = option.Name != null;
        OverlayProfileName.Text = profile.Name;
        startRgb = profile.StartRgb;
        endRgb = profile.EndRgb;
        OverlayOpacity.Value = profile.Opacity;
        OverlayBorder.Value = profile.BorderWidth;
        OverlayRadius.Value = profile.CornerRadius;
        DeleteConfirmation.Visibility = Visibility.Collapsed;
        OverlayMessage.Text = option.Name == null || drafts.ContainsKey(option.Name)
            ? "Unsaved profile changes." : "";
        UpdateColours();
    }

    private void OverlayEditorSelectionChanged(object sender, Wpf.SelectionChangedEventArgs e)
    {
        if (updating || backend == null || OverlayEditorProfile.SelectedItem is not ProfileOption selected) return;
        updating = true;
        try { LoadSelected(selected, backend.CurrentSettings.GetOverlayProfiles()); }
        finally { updating = false; }
    }

    private OverlayProfile ReadProfile() => new(OverlayProfileName.Text.Trim(), startRgb, endRgb,
        (int)OverlayOpacity.Value, (int)OverlayBorder.Value, (int)OverlayRadius.Value);

    private void OverlayControlChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized || updating) return;
        UpdateDraft();
    }

    private void OverlayNameChanged(object sender, Wpf.TextChangedEventArgs e)
    {
        if (!IsInitialized || updating) return;
        UpdateDraft();
    }

    private void UpdateDraft()
    {
        if (OverlayEditorProfile.SelectedItem is not ProfileOption option) return;
        OverlayProfile profile = ReadProfile();
        if (option.Name == null) newDraft = profile;
        else drafts[option.Name] = profile with { Name = option.Name };
        OverlayMessage.Text = "Unsaved profile changes.";
        DeleteConfirmation.Visibility = Visibility.Collapsed;
        UpdatePreview();
    }

    private void NewOverlayProfileClick(object sender, RoutedEventArgs e)
    {
        if (newDraft == null) newDraft = ReadProfile() with { Name = "" };
        RefreshProfiles(null, selectNew: true);
        OverlayProfileName.Focus();
    }

    private void SaveOverlayProfileClick(object sender, RoutedEventArgs e)
    {
        if (backend == null || OverlayEditorProfile.SelectedItem is not ProfileOption option) return;
        OverlayProfile draft = ReadProfile();
        if (option.Name == null)
        {
            SaveProfile(draft, overwrite: false);
            return;
        }
        OverlayProfile? saved = backend.CurrentSettings.GetOverlayProfiles().Profiles
            .FirstOrDefault(profile => profile.Name == option.Name);
        if (saved == null)
        {
            OverlayMessage.Text = "This profile no longer exists. Create a new profile to save these changes.";
            return;
        }
        if (draft == saved)
        {
            drafts.Remove(option.Name);
            OverlayMessage.Text = "No changes to save.";
            return;
        }
        var owner = Window.GetWindow(this) ?? throw new InvalidOperationException("Visual Settings window is unavailable.");
        var dialog = new VisualProfileSaveWindow(owner, draft,
            backend.CurrentSettings.GetOverlayProfiles().Profiles.Select(profile => profile.Name));
        if (dialog.ShowDialog() != true) return;
        SaveProfile(dialog.Overwrite ? draft : draft with { Name = dialog.NewName! }, dialog.Overwrite);
    }

    private void SaveProfile(OverlayProfile profile, bool overwrite)
    {
        if (backend == null || OverlayEditorProfile.SelectedItem is not ProfileOption option) return;
        OverlayProfileSet current = backend.CurrentSettings.GetOverlayProfiles();
        try
        {
            profile.Validate();
            bool exists = current.Profiles.Any(item => string.Equals(item.Name, profile.Name, StringComparison.OrdinalIgnoreCase));
            if (!overwrite && exists) throw new InvalidDataException($"A profile named '{profile.Name}' already exists.");
            if (!overwrite && current.Profiles.Length >= 100) throw new InvalidDataException("At most 100 profiles are supported.");
            if (overwrite && !current.Profiles.Any(item => item.Name == profile.Name))
                throw new InvalidDataException("The profile no longer exists.");
            OverlayProfile[] profiles = overwrite
                ? current.Profiles.Select(item => item.Name == profile.Name ? profile : item).ToArray()
                : [.. current.Profiles, profile];
            var set = new OverlayProfileSet { ActiveName = current.ActiveName, Profiles = profiles };
            AppSettings candidate = backend.CurrentSettings with { OverlayProfiles = set };
            if (profile.Name == set.ActiveName) candidate = profile.ApplyTo(candidate);
            committing = true;
            string? error;
            try { error = backend.ApplySettingsFromUi(candidate); }
            finally { committing = false; }
            if (error != null) { OverlayMessage.Text = error; return; }
            if (option.Name == null) newDraft = null;
            else drafts.Remove(option.Name);
            RefreshProfiles(profile.Name);
            OverlayMessage.Text = $"'{profile.Name}' saved. Choose the active profile in Game Bridge.";
        }
        catch (InvalidDataException ex) { OverlayMessage.Text = ex.Message; }
    }

    private void DeleteOverlayProfileClick(object sender, RoutedEventArgs e)
    {
        if (backend == null || OverlayEditorProfile.SelectedItem is not ProfileOption option) return;
        if (option.Name == backend.CurrentSettings.GetOverlayProfiles().ActiveName)
        {
            OverlayMessage.Text = "Select another active profile in Game Bridge before deleting this one.";
            return;
        }
        OverlayMessage.Text = option.Name == null ? "Discard the new profile draft?" : $"Delete '{option.Name}'?";
        DeleteConfirmation.Visibility = Visibility.Visible;
    }

    private void CancelDeleteClick(object sender, RoutedEventArgs e)
    {
        DeleteConfirmation.Visibility = Visibility.Collapsed;
        OverlayMessage.Text = "Deletion cancelled.";
    }

    private void ConfirmDeleteClick(object sender, RoutedEventArgs e)
    {
        if (backend == null || OverlayEditorProfile.SelectedItem is not ProfileOption option) return;
        OverlayProfileSet current = backend.CurrentSettings.GetOverlayProfiles();
        if (option.Name == current.ActiveName)
        {
            DeleteConfirmation.Visibility = Visibility.Collapsed;
            OverlayMessage.Text = "Select another active profile in Game Bridge before deleting this one.";
            return;
        }
        if (option.Name != null && current.Profiles.Any(profile => profile.Name == option.Name))
        {
            var set = new OverlayProfileSet
            {
                ActiveName = current.ActiveName,
                Profiles = current.Profiles.Where(profile => profile.Name != option.Name).ToArray()
            };
            committing = true;
            string? error;
            try { error = backend.ApplySettingsFromUi(backend.CurrentSettings with { OverlayProfiles = set }); }
            finally { committing = false; }
            if (error != null) { OverlayMessage.Text = error; return; }
        }
        if (option.Name == null) newDraft = null;
        else drafts.Remove(option.Name);
        RefreshProfiles(current.ActiveName);
        OverlayMessage.Text = "Profile deleted.";
    }

    private void ChooseStartColour(object sender, RoutedEventArgs e) => ChooseColour(true);
    private void ChooseEndColour(object sender, RoutedEventArgs e) => ChooseColour(false);

    private void ChooseColour(bool start)
    {
        var owner = Window.GetWindow(this) ?? throw new InvalidOperationException("Visual Settings window is unavailable.");
        var dialog = new ColourPickerWindow(owner, start ? startRgb : endRgb) { Owner = owner };
        if (dialog.ShowDialog() != true) return;
        if (start) startRgb = dialog.SelectedRgb;
        else endRgb = dialog.SelectedRgb;
        UpdateColours();
        UpdateDraft();
    }

    private void UpdateColours()
    {
        GradientStart.Content = ColourContent("Start", startRgb);
        GradientEnd.Content = ColourContent("End", endRgb);
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        if (OverlayPreview == null || OverlayOpacityLabel == null || OverlayBorderLabel == null || OverlayRadiusLabel == null) return;
        int opacity = (int)OverlayOpacity.Value, width = (int)OverlayBorder.Value, radius = (int)OverlayRadius.Value;
        byte alpha = (byte)Math.Round(opacity * 255 / 100.0);
        static System.Windows.Media.Color Colour(int rgb, byte alpha) =>
            System.Windows.Media.Color.FromArgb(alpha, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        OverlayPreview.BorderBrush = new LinearGradientBrush(Colour(startRgb, alpha), Colour(endRgb, alpha),
            new System.Windows.Point(0, 0), new System.Windows.Point(1, 1));
        OverlayPreview.BorderThickness = new Thickness(width);
        OverlayPreview.CornerRadius = new CornerRadius(radius);
        OverlayOpacityLabel.Text = $"Opacity · {opacity}%";
        OverlayBorderLabel.Text = $"Border width · {width} px";
        OverlayRadiusLabel.Text = $"Corner radius · {radius} px";
    }

    private static Wpf.StackPanel ColourContent(string label, int rgb)
    {
        var panel = new Wpf.StackPanel { Orientation = Wpf.Orientation.Horizontal };
        panel.Children.Add(new Wpf.Border
        {
            Width = 16, Height = 16, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 9, 0),
            Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb))
        });
        panel.Children.Add(new Wpf.TextBlock { Text = $"{label}: #{rgb:X6}" });
        return panel;
    }
}
