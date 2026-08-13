; TrayTemp Inno Setup Installer Script
; Build instructions:
;   1. Run: dotnet publish -c Release
;   2. Run: iscc installer.iss (or open in Inno Setup Compiler and click Build)

#define MyAppName "TrayTemp"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "TrayTemp"
#define MyAppURL "https://github.com/yourusername/TrayTemp"
#define MyAppExeName "TrayTemp.exe"
#define BuildOutput "bin\Release\net10.0-windows\publish"

[Setup]
; Application identifiers
AppId={{A1B2C3D4-E5F6-7890-ABCD-EF1234567890}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}

; Installation settings
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes

; Output settings
OutputDir=installer
OutputBaseFilename=TrayTemp_Setup_{#MyAppVersion}
Compression=lzma2
SolidCompression=yes

; Require Windows 10 or later
MinVersion=10.0

; Require admin rights (needed for LibreHardwareMonitor hardware access)
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog

; Visual settings
WizardStyle=modern
SetupIconFile=compiler:SetupClassicIcon.ico

; Uninstaller settings
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "startupicon"; Description: "Start {#MyAppName} when Windows starts"; GroupDescription: "Additional options:"

[Files]
; Main application files
Source: "{#BuildOutput}\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildOutput}\TrayTemp.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildOutput}\TrayTemp.deps.json"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildOutput}\TrayTemp.runtimeconfig.json"; DestDir: "{app}"; Flags: ignoreversion

; Core dependencies
Source: "{#BuildOutput}\HidSharp.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildOutput}\LibreHardwareMonitorLib.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildOutput}\System.IO.Ports.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildOutput}\System.Management.dll"; DestDir: "{app}"; Flags: ignoreversion

; Windows runtime dependencies (only include Windows-specific runtimes)
Source: "{#BuildOutput}\runtimes\win\*"; DestDir: "{app}\runtimes\win"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#BuildOutput}\runtimes\win-x64\*"; DestDir: "{app}\runtimes\win-x64"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#BuildOutput}\runtimes\win-x86\*"; DestDir: "{app}\runtimes\win-x86"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
; Start Menu shortcut
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Comment: "Monitor CPU and GPU temperatures"
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}"

; NOTE: Startup is handled by a Scheduled Task, not a Run key or Startup shortcut.
; TrayTemp's manifest requires administrator (LibreHardwareMonitor needs kernel
; driver access). Windows silently refuses to auto-run elevated apps from
; HKCU\...\Run or the Startup folder, so those never work. A logon task with
; "run with highest privileges" is the only mechanism that starts it without a
; UAC prompt at every logon.

[Run]
; Option to launch after installation. No 'runascurrentuser' here: the exe is
; manifested requireAdministrator, so launching it with the de-elevated user
; token fails with ERROR_ELEVATION_REQUIRED. Inheriting Setup's elevated token
; is what actually starts it.
Filename: "{app}\{#MyAppExeName}"; Description: "Launch {#MyAppName}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Remove the logon task
Filename: "schtasks"; Parameters: "/Delete /TN ""{#MyAppName}"" /F"; Flags: runhidden; RunOnceId: "DelTrayTempTask"
; Ensure app is closed before uninstall
Filename: "taskkill"; Parameters: "/f /im {#MyAppExeName}"; Flags: runhidden; RunOnceId: "KillTrayTemp"

[Code]
// Check if app is running during install/uninstall
function InitializeSetup(): Boolean;
var
  ResultCode: Integer;
begin
  Result := True;
  // Try to kill any running instance silently
  Exec('taskkill', '/f /im TrayTemp.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

function InitializeUninstall(): Boolean;
var
  ResultCode: Integer;
begin
  Result := True;
  // Kill running instance before uninstall
  Exec('taskkill', '/f /im TrayTemp.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

// Register a logon Scheduled Task that runs TrayTemp with highest privileges.
// This is what makes elevated auto-start work; a Run key or Startup shortcut
// would be silently blocked by UAC.
procedure CreateStartupTask();
var
  ResultCode: Integer;
  TaskUser, ExePath, Params, PsArgs: String;
begin
  TaskUser := ExpandConstant('{%USERDOMAIN}') + '\' + ExpandConstant('{%USERNAME}');
  ExePath := ExpandConstant('{app}\TrayTemp.exe');

  Params := '/Create /TN "TrayTemp"' +
            ' /TR "\"' + ExePath + '\""' +
            ' /SC ONLOGON' +
            ' /RU "' + TaskUser + '"' +
            ' /RL HIGHEST' +
            ' /F';

  if not Exec('schtasks.exe', Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) or (ResultCode <> 0) then
  begin
    MsgBox('Could not create the TrayTemp startup task (code ' + IntToStr(ResultCode) + ').' + #13#10 +
           'You can create it manually in Task Scheduler: trigger "At log on", ' +
           'action "' + ExePath + '", and tick "Run with highest privileges".',
           mbError, MB_OK);
    Exit;
  end;

  // schtasks' command line cannot set these: by default a task will not start
  // on battery and is killed after 72 hours. Both are wrong for a tray app.
  PsArgs := '-NoProfile -ExecutionPolicy Bypass -Command "' +
            '$s = (Get-ScheduledTask -TaskName ''TrayTemp'').Settings; ' +
            '$s.DisallowStartIfOnBatteries = $false; ' +
            '$s.StopIfGoingOnBatteries = $false; ' +
            '$s.ExecutionTimeLimit = ''PT0S''; ' +
            '$s.MultipleInstances = ''IgnoreNew''; ' +
            'Set-ScheduledTask -TaskName ''TrayTemp'' -Settings $s"';
  Exec('powershell.exe', PsArgs, '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ResultCode: Integer;
begin
  if CurStep = ssPostInstall then
  begin
    if WizardIsTaskSelected('startupicon') then
      CreateStartupTask()
    else
      // Clear any task left by a previous install where the option was ticked
      Exec('schtasks.exe', '/Delete /TN "TrayTemp" /F', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  end;
end;


