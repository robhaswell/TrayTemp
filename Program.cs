using System.Runtime.InteropServices;

namespace TrayTemp;

static class Program
{
    // Also used by installer.iss
    private const string ExitEventName = "TrayTemp_Exit";

    // Exit codes for --enable-startup and --disable-startup, used by installer.iss
    private const int ExitFailed = 1;
    private const int ExitWrongUser = 2;

    /// <summary>
    /// The main entry point for the application.
    /// </summary>
    [STAThread]
    static int Main(string[] args)
    {
        switch (args)
        {
            case ["--enable-startup"]:
                return RunStartupCommand(StartupTask.Enable);
            case ["--disable-startup"]:
                return RunStartupCommand(StartupTask.Disable);
        }

        // Ensure only one instance runs at a time
        using var mutex = new Mutex(true, "TrayTemp_SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "TrayTemp is already running.\n\nCheck your system tray for the temperature icons.",
                "TrayTemp",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return 0;
        }

        ApplicationConfiguration.Initialize();
        AllowTaskbarCreatedMessage();
        StartupTask.RemoveLegacyRunValue();

        // Run using ApplicationContext instead of a Form to avoid showing a window
        using var context = new TrayTempContext();

        // Lets the installer close the app cleanly, so that it releases the hardware driver
        using var exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ExitEventName);
        var uiContext = SynchronizationContext.Current!;
        var registration = ThreadPool.RegisterWaitForSingleObject(exitEvent,
            (_, _) => uiContext.Post(_ => context.ExitApplication(), null),
            null, Timeout.Infinite, executeOnlyOnce: true);

        Application.Run(context);
        registration.Unregister(null);
        return 0;
    }

    private static int RunStartupCommand(Action command)
    {
        try
        {
            command();
            return 0;
        }
        catch (WrongUserException)
        {
            return ExitWrongUser;
        }
        catch
        {
            return ExitFailed;
        }
    }

    /// <summary>
    /// Explorer broadcasts TaskbarCreated when the taskbar (re)starts, and NotifyIcon responds by
    /// adding itself again. Windows normally blocks messages from Explorer to elevated programs. It
    /// makes an exception for this one once a tray icon has been shown, but allow it explicitly in
    /// case TrayTemp starts before the taskbar does.
    /// </summary>
    private static void AllowTaskbarCreatedMessage()
    {
        ChangeWindowMessageFilter(RegisterWindowMessage("TaskbarCreated"), MsgFltAdd);
    }

    private const uint MsgFltAdd = 1;

    [DllImport("user32.dll", EntryPoint = "RegisterWindowMessageW", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string name);

    [DllImport("user32.dll")]
    private static extern bool ChangeWindowMessageFilter(uint message, uint action);
}
