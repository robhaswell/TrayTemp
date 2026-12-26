; TrayTemp Inno Setup Installer Script
; Build instructions:
;   1. Run: dotnet publish -c Release
;   2. Run: iscc installer.iss (or open in Inno Setup Compiler and click Build)

#define MyAppName "TrayTemp"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "TrayTemp"
#define MyAppURL "https://github.com/robhaswell/TrayTemp"
#define MyAppExeName "TrayTemp.exe"

; Driver that LibreHardwareMonitor uses to read CPU temperatures. To update, change the version
; and take the new SHA-256 from the release page.
#define PawnIOVersion "2.2.0"
#define PawnIOSha256 "1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032"
#define PawnIOUrl "https://github.com/namazso/PawnIO.Setup/releases/download/" + PawnIOVersion + "/PawnIO_setup.exe"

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

; Require admin rights (needed for LibreHardwareMonitor hardware access). There is no per-user
; install: the startup task needs admin rights to create, and the exe it runs elevated must not
; be in a folder that other programs can write to.
PrivilegesRequired=admin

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
Name: "pawnio"; Description: "Download and install the PawnIO driver (required for CPU temperature)"; GroupDescription: "Additional options:"; Check: not IsPawnIOInstalled

[InstallDelete]
; Earlier versions had this here, with the vulnerable WinRing0 driver embedded in it
Type: files; Name: "{app}\LibreHardwareMonitorLib.dll"

[Files]
; Everything except debug symbols and the libraries for other operating systems
Source: "{#BuildOutput}\*"; DestDir: "{app}"; Excludes: "*.pdb,\runtimes"; Flags: ignoreversion recursesubdirs
Source: "{#BuildOutput}\runtimes\win\*"; DestDir: "{app}\runtimes\win"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#BuildOutput}\runtimes\win-x64\*"; DestDir: "{app}\runtimes\win-x64"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#BuildOutput}\runtimes\win-x86\*"; DestDir: "{app}\runtimes\win-x86"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#BuildOutput}\runtimes\win-arm64\*"; DestDir: "{app}\runtimes\win-arm64"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
; Start Menu shortcut
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Comment: "Monitor CPU and GPU temperatures"
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}"

; NOTE: Startup is handled by a Scheduled Task, which TrayTemp creates itself. See StartupTask.cs
; for why a Run key or Startup shortcut does not work.

[Run]
; Option to launch after installation. No 'runascurrentuser' here: the exe is
; manifested requireAdministrator, so launching it with the de-elevated user
; token fails with ERROR_ELEVATION_REQUIRED. Inheriting Setup's elevated token
; is what actually starts it.
Filename: "{app}\{#MyAppExeName}"; Description: "Launch {#MyAppName}"; Flags: nowait postinstall skipifsilent

[Code]
const
  EVENT_MODIFY_STATE = $0002;
  // Exit code of --enable-startup, from Program.cs
  EXIT_WRONG_USER = 2;
  ERROR_SUCCESS_REBOOT_REQUIRED = 3010;

var
  RestartNeeded: Boolean;

function OpenEvent(DesiredAccess: LongWord; InheritHandle: Boolean; Name: String): THandle;
  external 'OpenEventW@kernel32.dll stdcall';
function SetEvent(Handle: THandle): Boolean;
  external 'SetEvent@kernel32.dll stdcall';
function CloseHandle(Handle: THandle): Boolean;
  external 'CloseHandle@kernel32.dll stdcall';

function IsPawnIOInstalled(): Boolean;
var
  Key: String;
begin
  Key := 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO';
  Result := RegKeyExists(HKLM32, Key) or (IsWin64 and RegKeyExists(HKLM64, Key));
end;

procedure RunHidden(const Filename, Params: String);
var
  ResultCode: Integer;
begin
  Exec(Filename, Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

// Close TrayTemp, letting it exit cleanly if it can
procedure CloseApp();
var
  ExitEvent: THandle;
  Attempt: Integer;
begin
  ExitEvent := OpenEvent(EVENT_MODIFY_STATE, False, 'TrayTemp_Exit');
  if ExitEvent <> 0 then
  begin
    SetEvent(ExitEvent);
    CloseHandle(ExitEvent);
    for Attempt := 1 to 50 do
    begin
      if not CheckForMutexes('TrayTemp_SingleInstance') then
        break;
      Sleep(100);
    end;
    // The process can outlive the mutex for a moment, with its files still locked
    Sleep(500);
  end;

  // For earlier versions, which do not have the event, or if it did not respond
  RunHidden('taskkill.exe', '/f /im TrayTemp.exe');
end;

// Versions that used WinRing0, a driver with a known vulnerability (CVE-2020-14979), left it
// loaded unless they exited cleanly
procedure RemoveLegacyDriver();
begin
  RunHidden('sc.exe', 'stop R0TrayTemp');
  RunHidden('sc.exe', 'delete R0TrayTemp');
  DeleteFile(ExpandConstant('{app}\TrayTemp.sys'));
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  CloseApp();
  RemoveLegacyDriver();
end;

procedure InstallPawnIO();
var
  ResultCode: Integer;
  Problem: String;
begin
  Problem := '';
  try
    WizardForm.StatusLabel.Caption := 'Downloading and installing the PawnIO driver...';
    DownloadTemporaryFile('{#PawnIOUrl}', 'PawnIO_setup.exe', '{#PawnIOSha256}', nil);
    if not Exec(ExpandConstant('{tmp}\PawnIO_setup.exe'), '-install -silent', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
      Problem := SysErrorMessage(ResultCode)
    else if ResultCode = ERROR_SUCCESS_REBOOT_REQUIRED then
      RestartNeeded := True
    else if ResultCode <> 0 then
      Problem := 'PawnIO setup returned code ' + IntToStr(ResultCode) + '.';
  except
    Problem := GetExceptionMessage;
  end;

  if Problem <> '' then
    SuppressibleMsgBox('Could not install the PawnIO driver, so TrayTemp cannot show the CPU temperature. ' +
      'You can install it yourself from https://pawnio.eu.' + #13#10#13#10 + Problem, mbError, MB_OK, IDOK);
end;

function NeedRestart(): Boolean;
begin
  Result := RestartNeeded;
end;

procedure SetStartup();
var
  ResultCode: Integer;
  ExePath: String;
begin
  ExePath := ExpandConstant('{app}\{#MyAppExeName}');

  if not WizardIsTaskSelected('startupicon') then
  begin
    // Clear any task left by a previous install where the option was ticked
    RunHidden(ExePath, '--disable-startup');
    Exit;
  end;

  if not Exec(ExePath, '--enable-startup', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    ResultCode := -1;

  if ResultCode = EXIT_WRONG_USER then
    SuppressibleMsgBox('TrayTemp will not start automatically, because the account you are signed in to is not an ' +
      'administrator. Automatic startup only works for administrator accounts.', mbInformation, MB_OK, IDOK)
  else if ResultCode <> 0 then
    SuppressibleMsgBox('Could not set TrayTemp to start with Windows (code ' + IntToStr(ResultCode) + '). ' +
      'You can try again from the Options window in TrayTemp.', mbError, MB_OK, IDOK);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    if WizardIsTaskSelected('pawnio') then
      InstallPawnIO();
    SetStartup();
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    CloseApp();
    RemoveLegacyDriver();
    // Not --disable-startup, which would need the .NET runtime to still be installed
    RunHidden('schtasks.exe', '/Delete /TN "TrayTemp" /F');
    // Written by earlier versions
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'TrayTemp');
  end;
end;
