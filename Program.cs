namespace TrayTemp;

static class Program
{
    /// <summary>
    /// The main entry point for the application.
    /// </summary>
    [STAThread]
    static void Main()
    {
        // Ensure only one instance runs at a time
        using var mutex = new Mutex(true, "TrayTemp_SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "TrayTemp is already running.\n\nCheck your system tray for the temperature icons.",
                "TrayTemp",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        
        // Run using ApplicationContext instead of a Form to avoid showing a window
        Application.Run(new TrayTempContext());
    }
}
