using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using Microsoft.Win32;

namespace TrayTemp;

/// <summary>
/// Manages the logon Scheduled Task that starts TrayTemp with Windows.
/// </summary>
/// <remarks>
/// TrayTemp's manifest requires administrator, and Windows silently refuses to auto-run elevated
/// programs from the Run key or the Startup folder. A logon task with "run with highest
/// privileges" is the only mechanism that works without a UAC prompt at every logon.
/// The installer uses this too, through the --enable-startup and --disable-startup arguments.
/// </remarks>
public static class StartupTask
{
    private const string TaskName = "TrayTemp";
    private const string LegacyRunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private const int TaskCreateOrUpdate = 6;
    private const int TaskLogonInteractiveToken = 3;

    /// <summary>Whether the task exists and is enabled.</summary>
    public static bool IsEnabled()
    {
        try
        {
            return GetRootFolder().GetTask(TaskName).Enabled;
        }
        catch (Exception ex) when (IsNotFound(ex))
        {
            return false;
        }
    }

    /// <summary>Creates or replaces the task for the current user.</summary>
    /// <exception cref="WrongUserException">
    /// The process was elevated with another account's credentials.
    /// </exception>
    public static void Enable()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var signedInUser = GetSignedInUser();
        if (signedInUser != null && !string.Equals(signedInUser, identity.Name, StringComparison.OrdinalIgnoreCase))
        {
            // The task would run when the administrator signs in, not this user. It cannot be
            // created for this user either, as only administrators can start TrayTemp unprompted.
            throw new WrongUserException(signedInUser, identity.Name);
        }

        var user = SecurityElement.Escape(identity.User!.Value);
        var exePath = SecurityElement.Escape(Environment.ProcessPath!);

        // By default a task does not start on battery and is stopped after 72 hours.
        // Both are wrong for a tray app.
        var xml = $"""
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Description>Starts TrayTemp at logon with administrator rights (required for hardware sensor access).</Description>
              </RegistrationInfo>
              <Triggers>
                <LogonTrigger><UserId>{user}</UserId></LogonTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{user}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>HighestAvailable</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
              </Settings>
              <Actions Context="Author">
                <Exec><Command>"{exePath}"</Command></Exec>
              </Actions>
            </Task>
            """;

        GetRootFolder().RegisterTask(TaskName, xml, TaskCreateOrUpdate, null, null, TaskLogonInteractiveToken, null);
    }

    /// <summary>Deletes the task if it exists.</summary>
    public static void Disable()
    {
        try
        {
            GetRootFolder().DeleteTask(TaskName, 0);
        }
        catch (Exception ex) when (IsNotFound(ex))
        {
            // Already gone
        }
    }

    /// <summary>Removes the Run value written by earlier versions, which never worked.</summary>
    public static void RemoveLegacyRunValue()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(LegacyRunKey, writable: true);
            key?.DeleteValue(TaskName, throwOnMissingValue: false);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
        {
            // Harmless if left behind
        }
    }

    private static dynamic GetRootFolder()
    {
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", throwOnError: true)!)!;
        service.Connect();
        return service.GetFolder("\\");
    }

    private static bool IsNotFound(Exception ex) => ex is FileNotFoundException or DirectoryNotFoundException;

    /// <summary>The DOMAIN\user signed in to this session, which can differ from the elevated account.</summary>
    private static string? GetSignedInUser()
    {
        var user = QuerySession(WtsUserName);
        var domain = QuerySession(WtsDomainName);
        return string.IsNullOrEmpty(user) || string.IsNullOrEmpty(domain) ? null : $@"{domain}\{user}";
    }

    private static string? QuerySession(int infoClass)
    {
        if (!WTSQuerySessionInformation(IntPtr.Zero, WtsCurrentSession, infoClass, out var buffer, out _)) return null;
        try
        {
            return Marshal.PtrToStringUni(buffer);
        }
        finally
        {
            WTSFreeMemory(buffer);
        }
    }

    private const int WtsCurrentSession = -1;
    private const int WtsUserName = 5;
    private const int WtsDomainName = 7;

    [DllImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW", SetLastError = true)]
    private static extern bool WTSQuerySessionInformation(IntPtr server, int sessionId, int infoClass, out IntPtr buffer, out int bytes);

    [DllImport("wtsapi32.dll")]
    private static extern void WTSFreeMemory(IntPtr memory);
}

public class WrongUserException(string signedInUser, string elevatedUser) : Exception(
    $"TrayTemp can only start automatically for an administrator. You are signed in as {signedInUser}, " +
    $"but TrayTemp is running as {elevatedUser}.");
