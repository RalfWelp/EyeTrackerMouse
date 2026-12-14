namespace EyeTrackerMouse;

internal static class Program
{
    internal const string ProductName = "Project Heimdall";

    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        SingleInstance instance;
        try
        {
            instance = new SingleInstance(@"Global\EyeTrackerMouse.RalfWelp.SingleInstance");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException)
        {
            MessageBox.Show($"Could not check whether another instance is running: {ex.Message}",
                ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        using (instance)
        {
            if (!instance.Acquired)
            {
                MessageBox.Show($"{ProductName} is already running.", ProductName,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!args.Contains("--winforms", StringComparer.OrdinalIgnoreCase))
            {
                var application = new System.Windows.Application();
                application.Run(new MainWindow());
            }
            else
            {
                Application.Run(new MainForm());
            }
        }
    }
}
