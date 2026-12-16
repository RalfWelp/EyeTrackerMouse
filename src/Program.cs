namespace EyeTrackerMouse;

internal static class Program
{
    internal const string ProductName = "Project Heimdall";

    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        SingleInstance instance;
        try
        {
            instance = new SingleInstance(@"Global\EyeTrackerMouse.RalfWelp.SingleInstance");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException)
        {
            ShowStartupMessage($"Could not check whether another instance is running: {ex.Message}",
                ProductName, true);
            return;
        }
        using (instance)
        {
            if (!instance.Acquired)
            {
                ShowStartupMessage($"{ProductName} is already running.", ProductName, false);
                return;
            }
            var application = new System.Windows.Application();
            application.Run(new MainWindow());
        }
    }

    private static void ShowStartupMessage(string message, string title, bool isError) =>
        System.Windows.MessageBox.Show(message, title, System.Windows.MessageBoxButton.OK,
            isError ? System.Windows.MessageBoxImage.Error : System.Windows.MessageBoxImage.Information);
}
