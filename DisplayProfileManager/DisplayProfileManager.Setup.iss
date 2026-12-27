; =============================================
; Inno Setup Script for Display Profile Manager
; Multi-architecture (x64 / x86 / arm64)
; =============================================

; ---- Common Settings ----
#define MyAppName       "Display Profile Manager"
#define MyAppPublisher  "exytral"
#define MyAppURL        "https://github.com/exytral/DisplayProfileManager"
#define MyAppExeName    "DisplayProfileManager.exe"
#define MyIconFile      ".\icon.ico"
#define MyLicenseFile   "..\LICENSE"
#define MyOutputFolder  ".\setup"

; ---- Version ----
; Overridden at build time via /DMyAppVersion=<tag> from GitHub Actions.
; Falls back to "dev" for local builds.
#ifndef MyAppVersion
  #define MyAppVersion "dev"
#endif

; ---- Select Target Architecture (can be x64 / x86 / arm64) ----
; GitHub Actions supplies TargetArch. Default to x64 only for local builds.
#ifndef TargetArch
  #define TargetArch "x64"
#endif

; Release builds also supply ExpectedTargetArch so an accidental local/default
; override cannot silently package the wrong architecture under another label.
#ifdef ExpectedTargetArch
  #if TargetArch != ExpectedTargetArch
    #error "TargetArch does not match ExpectedTargetArch"
  #endif
#endif

; ---- Architecture-specific Settings ----
#if TargetArch == "x64"
  #define MyBuildFolder       ".\bin\x64\Release"
  #define MyOutputFile        "DisplayProfileManager-" + MyAppVersion + "-" + TargetArch + "-Setup"
  #define MyLegacyAppId       "{CFD9DD98-5D17-43AB-88DD-549D154A64D2}-x64}"
  #define MyScopedAppIdPrefix "{CFD9DD98-5D17-43AB-88DD-549D154A64D2}-x64"
  #define ArchAllowed         "x64os"
  #define ArchInstall64       "x64os"
  #define DotNetArch          "x64"
  #define DotNetRuntimeUrl    "https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe"
  #define DotNetInstallerName "windowsdesktop-runtime-win-x64.exe"
#elif TargetArch == "x86"
  #define MyBuildFolder       ".\bin\x86\Release"
  #define MyOutputFile        "DisplayProfileManager-" + MyAppVersion + "-" + TargetArch + "-Setup"
  #define MyLegacyAppId       "{CFD9DD98-5D17-43AB-88DD-549D154A64D2}-x86}"
  #define MyScopedAppIdPrefix "{CFD9DD98-5D17-43AB-88DD-549D154A64D2}-x86"
  #define ArchAllowed         "x86"
  #define ArchInstall64       ""
  #define DotNetArch          "x86"
  #define DotNetRuntimeUrl    "https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x86.exe"
  #define DotNetInstallerName "windowsdesktop-runtime-win-x86.exe"
#elif TargetArch == "arm64"
  #define MyBuildFolder       ".\bin\ARM64\Release"
  #define MyOutputFile        "DisplayProfileManager-" + MyAppVersion + "-" + TargetArch + "-Setup"
  #define MyLegacyAppId       "{CFD9DD98-5D17-43AB-88DD-549D154A64D2}-arm64}"
  #define MyScopedAppIdPrefix "{CFD9DD98-5D17-43AB-88DD-549D154A64D2}-arm64"
  #define ArchAllowed         "arm64"
  #define ArchInstall64       "arm64"
  #define DotNetArch          "arm64"
  #define DotNetRuntimeUrl    "https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-arm64.exe"
  #define DotNetInstallerName "windowsdesktop-runtime-win-arm64.exe"
#else
  #error "Please set a valid TargetArch (x64 / x86 / arm64)"
#endif

; ---- Fail closed before wildcard DLL inclusion ----
#if !FileExists(AddBackslash(SourcePath) + MyBuildFolder + "\ShellExt.dll")
  #error "Required ShellExt.dll missing from selected architecture build folder"
#endif
#if TargetArch == "x64" || TargetArch == "x86"
  #if !FileExists(AddBackslash(SourcePath) + MyBuildFolder + "\AmdVrr.dll")
    #error "Required AmdVrr.dll missing from selected architecture build folder"
  #endif
#elif FileExists(AddBackslash(SourcePath) + MyBuildFolder + "\AmdVrr.dll")
  #error "AmdVrr.dll is x64 and x86 only; remove it from the selected architecture build folder"
#endif

; ---- Setup Configuration ----
[Setup]
AppId={code:GetScopeAppId}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=commandline
UsePreviousPrivileges=no
UsePreviousLanguage=no
DefaultDirName={autopf}\{#MyAppName}
DisableDirPage=yes
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={code:GetScopeDisplayName}
UninstallFilesDir={app}\uninstall
ArchitecturesAllowed={#ArchAllowed}
ArchitecturesInstallIn64BitMode={#ArchInstall64}
DisableProgramGroupPage=yes
LicenseFile={#MyLicenseFile}
OutputDir={#MyOutputFolder}
OutputBaseFilename={#MyOutputFile}
SetupIconFile={#MyIconFile}
SolidCompression=yes
WizardStyle=modern

; ---- Languages ----
[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

; ---- Tasks ----
[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

; ---- Files to Clean ----
[InstallDelete]
#if TargetArch != "x64" && TargetArch != "x86"
Type: files; Name: "{app}\AmdVrr.dll"
#endif
Type: files; Name: "{app}\AudioSwitcher.AudioApi.dll"
Type: files; Name: "{app}\AudioSwitcher.AudioApi.CoreAudio.dll"
Type: files; Name: "{app}\DisplayProfileManager.exe.config"
Type: files; Name: "{app}\*.pdb"

; ---- Files to Package ----
[Files]
Source: "{#MyBuildFolder}\*.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#MyBuildFolder}\*.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#MyBuildFolder}\*.json"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#MyBuildFolder}\runtimes\*"; DestDir: "{app}\runtimes"; Flags: ignoreversion recursesubdirs createallsubdirs skipifsourcedoesntexist
Source: "{#MyBuildFolder}\NLog.config"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\THIRD-PARTY-LICENSES.md"; DestDir: "{app}"; Flags: ignoreversion

; ---- Shortcuts ----
[Icons]
Name: "{autoprograms}\{#MyAppName}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; AppUserModelID: "exytral.DisplayProfileManager"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; AppUserModelID: "exytral.DisplayProfileManager"; Tasks: desktopicon

; ---- Run after Installation ----
[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent runasoriginaluser shellexec

; ---- Run before Uninstallation ----
[UninstallRun]
Filename: "{app}\{#MyAppExeName}"; Parameters: "--exit"; Flags: runhidden; Check: InstalledDpmMeetsLifecycleVersion; RunOnceId: "ExitApplication"
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM ""{#MyAppExeName}"""; Flags: runhidden; Check: ShouldForceTerminateDpm; RunOnceId: "ForceTerminateApplication"
Filename: "{app}\{#MyAppExeName}"; Parameters: "--unshell"; Flags: runhidden; Check: ShouldUnregisterShellMenu; RunOnceId: "UnregisterShellMenu"
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN ""\DisplayProfileManager\DisplayProfileManager_Startup"" /F"; Flags: runhidden; Check: ShouldRemoveUserIntegrationState; RunOnceId: "DeleteStartupTask"

; ---- Additional Uninstall Cleanup ----
[UninstallDelete]
Type: filesandordirs; Name: "{userprograms}\{#MyAppName}\Profiles"; Check: ShouldRemoveUserIntegrationState
Type: dirifempty; Name: "{app}"

; ---- Prerequisite Handling ----
[Code]
var
  DotNetPage: TWizardPage;
  DotNetStatusLabel: TNewStaticText;
  DotNetDownloadPage: TDownloadWizardPage;
  ShellExtStateKnown: Boolean;
  SkipDotNetBootstrap: Boolean;
  ShellExtWasRegisteredBeforeInstall: Boolean;

const
  RegistryRunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  RegistryRunValue = 'DisplayProfileManager';

  LegacyAppId = '{#MyLegacyAppId}';
  ScopedAppIdPrefix = '{#MyScopedAppIdPrefix}';
  UninstallRegistryPath = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\';

  DpmMutexName = 'DPM_Mutex';
  DpmLifecycleMajor = 2;
  DpmLifecycleMinor = 2;
  DpmLifecycleRevision = 0;
  DpmLifecycleBuild = 0;
  DpmShutdownTimeoutMs = 5000;
  DpmShutdownPollMs = 250;


function GetScopeAppId(Param: String): String;
begin
  if IsAdminInstallMode then
    Result := ScopedAppIdPrefix + '-allusers}'
  else
    Result := ScopedAppIdPrefix + '-currentuser}';
end;


function GetScopeDisplayName(Param: String): String;
begin
  if IsAdminInstallMode then
    Result := '{#MyAppName} (System)'
  else
    Result := '{#MyAppName} (User)';
end;


function GetScopeRootKey: Integer;
begin
  if IsAdminInstallMode then
    Result := HKEY_LOCAL_MACHINE
  else
    Result := HKEY_CURRENT_USER;
end;


function RegistrationExists(RootKey: Integer; AppId: String): Boolean;
begin
  Result := RegKeyExists(RootKey, UninstallRegistryPath + AppId + '_is1');
end;


function OppositeScopeRegistrationExistsInView(RootKey: Integer; ScopeSuffix: String): Boolean;
begin
  Result :=
    RegistrationExists(RootKey, '{CFD9DD98-5D17-43AB-88DD-549D154A64D2}-x86-' + ScopeSuffix + '}') or
    RegistrationExists(RootKey, '{CFD9DD98-5D17-43AB-88DD-549D154A64D2}-x64-' + ScopeSuffix + '}') or
    RegistrationExists(RootKey, '{CFD9DD98-5D17-43AB-88DD-549D154A64D2}-arm64-' + ScopeSuffix + '}') or
    RegistrationExists(RootKey, '{CFD9DD98-5D17-43AB-88DD-549D154A64D2}-x86}') or
    RegistrationExists(RootKey, '{CFD9DD98-5D17-43AB-88DD-549D154A64D2}-x64}') or
    RegistrationExists(RootKey, '{CFD9DD98-5D17-43AB-88DD-549D154A64D2}-arm64}');
end;


function OtherScopeInstallationExists: Boolean;
var
  ScopeSuffix: String;
  Root32: Integer;
  Root64: Integer;
begin
  if IsAdminInstallMode then
  begin
    ScopeSuffix := 'currentuser';
    Root32 := HKCU32;
    Root64 := HKCU64;
  end
  else
  begin
    ScopeSuffix := 'allusers';
    Root32 := HKLM32;
    Root64 := HKLM64;
  end;

  Result := OppositeScopeRegistrationExistsInView(Root32, ScopeSuffix);
  if (not Result) and IsWin64 then
    Result := OppositeScopeRegistrationExistsInView(Root64, ScopeSuffix);
end;


function ShouldRemoveUserIntegrationState: Boolean;
begin
  Result := not OtherScopeInstallationExists;
end;


procedure RemoveLegacyUninstallRegistration;
var
  RootKey: Integer;
  LegacyKey: String;
  LegacyInstallLocation: String;
begin
  RootKey := GetScopeRootKey;
  LegacyKey := UninstallRegistryPath + LegacyAppId + '_is1';

  if not RegKeyExists(RootKey, LegacyKey) then
    Exit;

  if not RegQueryStringValue(RootKey, LegacyKey, 'InstallLocation', LegacyInstallLocation) then
  begin
    Log('Legacy uninstall registration has no InstallLocation; leaving it unchanged.');
    Exit;
  end;

  if CompareText(
       AddBackslash(LegacyInstallLocation),
       AddBackslash(ExpandConstant('{app}'))) <> 0 then
  begin
    Log('Legacy uninstall registration points at a different install directory; leaving it unchanged.');
    Exit;
  end;

  if RegDeleteKeyIncludingSubkeys(RootKey, LegacyKey) then
  begin
    Log('Removed migrated legacy uninstall registration.');

    { 2.2.x stored its uninstaller directly in the application folder.
      The scoped 2.3+ uninstaller lives in its uninstall subfolder, so these
      legacy files can be removed only after replacement installation completes. }
    DeleteFile(ExpandConstant('{app}\unins000.exe'));
    DeleteFile(ExpandConstant('{app}\unins000.dat'));
    DeleteFile(ExpandConstant('{app}\unins000.msg'));
  end
  else
    Log('Failed to remove migrated legacy uninstall registration.');
end;


function ExecuteApplicationCommand(const Parameters: String; Wait: TExecWait; var ExitCode: Integer): Boolean;
var
  ExecutablePath: String;
begin
  Result := False;
  ExitCode := 0;

  ExecutablePath := ExpandConstant('{app}\{#MyAppExeName}');

  if not FileExists(ExecutablePath) then
    Exit;

  Result := ExecAsOriginalUser(
    ExecutablePath,
    Parameters,
    ExpandConstant('{app}'),
    SW_HIDE,
    Wait,
    ExitCode);
end;

function GetInstalledDpmVersion(var Major, Minor, Revision, Build: Word): Boolean;
begin
  Result := GetVersionComponents(
    ExpandConstant('{app}\{#MyAppExeName}'),
    Major,
    Minor,
    Revision,
    Build);
end;

function InstalledDpmMeetsLifecycleVersion: Boolean;
var
  Major, Minor, Revision, Build: Word;
begin
  Result := False;

  if not GetInstalledDpmVersion(Major, Minor, Revision, Build) then
    Exit;

  Result :=
    (Major > DpmLifecycleMajor) or
    ((Major = DpmLifecycleMajor) and (Minor > DpmLifecycleMinor)) or
    ((Major = DpmLifecycleMajor) and (Minor = DpmLifecycleMinor) and
     (Revision > DpmLifecycleRevision)) or
    ((Major = DpmLifecycleMajor) and (Minor = DpmLifecycleMinor) and
     (Revision = DpmLifecycleRevision) and (Build >= DpmLifecycleBuild));
end;


function ShouldUnregisterShellMenu: Boolean;
begin
  Result := InstalledDpmMeetsLifecycleVersion and ShouldRemoveUserIntegrationState;
end;


function QueryInstalledDpmProcesses(var Processes: Variant): Boolean;
var
  WbemLocator, WmiService: Variant;
  ExecutablePath: String;
begin
  Result := False;
  Processes := Unassigned;
  ExecutablePath := ExpandConstant('{app}\{#MyAppExeName}');
  StringChangeEx(ExecutablePath, '\', '\\', True);

  try
    WbemLocator := CreateOleObject('WbemScripting.SWbemLocator');
    WmiService := WbemLocator.ConnectServer('', 'root\CIMV2', '', '');
    Processes := WmiService.ExecQuery(
      'SELECT ProcessId FROM Win32_Process WHERE ExecutablePath="' + ExecutablePath + '"');
    Result := True;
  except
    Log('Could not query installed Display Profile Manager process state; falling back to mutex state.');
  end;

  WmiService := Unassigned;
  WbemLocator := Unassigned;
end;

function IsDpmProcessRunning: Boolean;
var
  Processes: Variant;
begin
  Result := CheckForMutexes(DpmMutexName);

  if QueryInstalledDpmProcesses(Processes) then
    Result := Processes.Count > 0;

  Processes := Unassigned;
end;

function WaitForDpmToExit: Boolean;
var
  ElapsedMs: Integer;
begin
  Result := True;
  ElapsedMs := 0;

  while IsDpmProcessRunning do
  begin
    if ElapsedMs >= DpmShutdownTimeoutMs then
    begin
      Result := False;
      Exit;
    end;

    Sleep(DpmShutdownPollMs);
    ElapsedMs := ElapsedMs + DpmShutdownPollMs;
  end;
end;

function ForceTerminateDpm: Boolean;
var
  Processes: Variant;
  Index, ProcessId, ResultCode: Integer;
begin
  if not QueryInstalledDpmProcesses(Processes) then
  begin
    Result := not CheckForMutexes(DpmMutexName);
    Exit;
  end;

  if Processes.Count = 0 then
  begin
    Processes := Unassigned;
    Result := True;
    Exit;
  end;

  Log('Display Profile Manager did not exit gracefully; forcing installed process termination.');

  for Index := 0 to Processes.Count - 1 do
  begin
    ProcessId := Processes.ItemIndex(Index).ProcessId;

    if not Exec(
      ExpandConstant('{sys}\taskkill.exe'),
      '/F /PID ' + IntToStr(ProcessId),
      '',
      SW_HIDE,
      ewWaitUntilTerminated,
      ResultCode) then
      Log('Failed to launch taskkill.exe for process ' + IntToStr(ProcessId) + '.')
    else if ResultCode <> 0 then
      Log('taskkill.exe returned exit code ' + IntToStr(ResultCode) +
        ' for process ' + IntToStr(ProcessId) + '.');
  end;

  Processes := Unassigned;
  Result := WaitForDpmToExit;

  if Result then
    Log('Display Profile Manager terminated successfully.')
  else
    Log('Display Profile Manager is still running after forced termination.');
end;

function ShouldForceTerminateDpm: Boolean;
begin
  Result := IsDpmProcessRunning;

  if Result and InstalledDpmMeetsLifecycleVersion then
  begin
    if not WaitForDpmToExit then
      Result := True
    else
      Result := False;
  end;
end;

function PrepareDpmForInstall: String;
var
  ExitCode: Integer;
  SupportsShellLifecycle: Boolean;
begin
  Result := '';
  ShellExtStateKnown := False;
  ShellExtWasRegisteredBeforeInstall := False;

  if not FileExists(ExpandConstant('{app}\{#MyAppExeName}')) then
  begin
    ShellExtStateKnown := True;
    Exit;
  end;

  SupportsShellLifecycle := InstalledDpmMeetsLifecycleVersion;

  if SupportsShellLifecycle then
  begin
    Log('Installed Display Profile Manager supports shell lifecycle commands.');

    if not ExecuteApplicationCommand('--exit', ewWaitUntilTerminated, ExitCode) then
      Log('Could not launch --exit; continuing to shutdown verification.');

    if not WaitForDpmToExit then
    begin
      if not ForceTerminateDpm then
      begin
        Result :=
          'Display Profile Manager could not be stopped before installation. ' +
          'Please close it and try again.';
        Exit;
      end;
    end;
  end
  else
  begin
    Log('Installed Display Profile Manager predates shell lifecycle commands; forcing termination if running.');

    if not ForceTerminateDpm then
    begin
      Result :=
        'Display Profile Manager could not be stopped before installation. ' +
        'Please close it and try again.';
      Exit;
    end;
  end;

  if not SupportsShellLifecycle then
  begin
    ShellExtStateKnown := True;
    Exit;
  end;

  if not ExecuteApplicationCommand('--unshell', ewWaitUntilTerminated, ExitCode) then
  begin
    Result :=
      'Display Profile Manager could not unregister its Explorer shell extension ' +
      'before installation. Please try again.';
    Exit;
  end;

  case ExitCode of
    0:
      ShellExtWasRegisteredBeforeInstall := True;

    2:
      ShellExtWasRegisteredBeforeInstall := False;

  else
    begin
      Result :=
        'Display Profile Manager could not confirm its Explorer shell extension ' +
        'state before installation (exit code ' + IntToStr(ExitCode) + '). ' +
        'Please try again.';
      Exit;
    end;
  end;

  ShellExtStateKnown := True;
end;

function ShouldRegisterShellExtension: Boolean;
begin
  Result := ShellExtStateKnown and ShellExtWasRegisteredBeforeInstall;
end;

procedure RemoveRegistryAutoStart;
begin
  try
    if RegValueExists(HKCU, RegistryRunKey, RegistryRunValue) then
    begin
      if RegDeleteValue(HKCU, RegistryRunKey, RegistryRunValue) then
        Log('Removed registry auto-start value.')
      else
        Log('Failed to remove registry auto-start value.');
    end
    else
      Log('Registry auto-start value not found.');
  except
    Log('Exception while removing registry auto-start value.');
  end;
end;

procedure RemoveTaskSchedulerFolder;
var
  ScheduleService: Variant;
  RootFolder: Variant;
  TaskFolder: Variant;
  Tasks: Variant;
  Folders: Variant;
begin
  try
    ScheduleService := CreateOleObject('Schedule.Service');
    ScheduleService.Connect;

    RootFolder := ScheduleService.GetFolder('\');

    try
      TaskFolder := RootFolder.GetFolder('DisplayProfileManager');
    except
      Log('Task Scheduler folder not found.');
      Exit;
    end;

    Tasks := TaskFolder.GetTasks(0);
    Folders := TaskFolder.GetFolders(0);

    if (Tasks.Count = 0) and (Folders.Count = 0) then
    begin
      try
        RootFolder.DeleteFolder('DisplayProfileManager', 0);
        Log('Removed empty Task Scheduler folder.');
      except
        Log('Failed to remove empty Task Scheduler folder.');
      end;
    end
    else
      Log('Task Scheduler folder is not empty; leaving it in place.');
  except
    Log('Exception while removing Task Scheduler folder.');
  end;
end;

procedure CurUninstallStepChanged(UninstallStep: TUninstallStep);
begin
  if UninstallStep = usUninstall then
  begin
    if ShouldRemoveUserIntegrationState then
      RemoveRegistryAutoStart
    else
      Log('Another Display Profile Manager install scope remains; preserving per-user auto-start state.');
  end
  else if (UninstallStep = usPostUninstall) and ShouldRemoveUserIntegrationState then
    RemoveTaskSchedulerFolder;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  NeedsRestart := False;
  Result := PrepareDpmForInstall;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ExitCode: Integer;
begin
  if CurStep = ssPostInstall then
  begin
    RemoveLegacyUninstallRegistration;

    if ShouldRegisterShellExtension then
    begin
      if (not ExecuteApplicationCommand('--shell', ewWaitUntilTerminated, ExitCode)) or (ExitCode <> 0) then
      begin
        MsgBox(
          'Display Profile Manager was installed successfully, but its Explorer ' +
          'right-click menu integration could not be re-enabled automatically.' + #13#10#13#10 +
          'You can re-enable it from within Display Profile Manager.',
          mbInformation,
          MB_OK);
      end;
    end;
  end;
end;

function HasCommandLineSwitch(const SwitchName: String): Boolean;
var
  I: Integer;
begin
  Result := False;

  for I := 1 to ParamCount do
  begin
    if Uppercase(ParamStr(I)) = Uppercase(SwitchName) then
    begin
      Result := True;
      Exit;
    end;
  end;
end;

function IsDotNetDesktopInstalled: Boolean;
var
  ResultCode: Integer;
  Output: TExecOutput;
  I: Integer;
  Line: String;
begin
  Result := False;

  try
    if not ExecAndCaptureOutput(
      'dotnet.exe',
      '--list-runtimes --arch {#DotNetArch}',
      '',
      SW_SHOWNORMAL,
      ewWaitUntilTerminated,
      ResultCode,
      Output) then
      Exit;
  except
    Exit;
  end;

  if ResultCode <> 0 then
    Exit;

  for I := 0 to GetArrayLength(Output.StdOut) - 1 do
  begin
    Line := Trim(Output.StdOut[I]);

    if Pos('Microsoft.WindowsDesktop.App 10.', Line) = 1 then
    begin
      Result := True;
      Exit;
    end;
  end;
end;

procedure InitializeWizard;
begin
  SkipDotNetBootstrap := HasCommandLineSwitch('/SKIPDOTNETBOOTSTRAP');

  DotNetPage := CreateCustomPage(
    wpLicense,
    '.NET 10 Desktop Runtime',
    'Display Profile Manager requires the .NET 10 Windows Desktop Runtime.');

  DotNetStatusLabel := TNewStaticText.Create(WizardForm);
  DotNetStatusLabel.Parent := DotNetPage.Surface;
  DotNetStatusLabel.Left := ScaleX(0);
  DotNetStatusLabel.Top := ScaleY(8);
  DotNetStatusLabel.Width := DotNetPage.SurfaceWidth;
  DotNetStatusLabel.Height := ScaleY(80);
  DotNetStatusLabel.AutoSize := False;
  DotNetStatusLabel.WordWrap := True;

  DotNetDownloadPage := CreateDownloadPage(
    'Downloading .NET 10 Desktop Runtime',
    'Setup is downloading the Microsoft Windows Desktop Runtime required by Display Profile Manager.',
    nil);

  DotNetDownloadPage.ShowBaseNameInsteadOfUrl := True;

end;

procedure UpdateDotNetPage;
begin
  if IsDotNetDesktopInstalled then
  begin
    DotNetStatusLabel.Caption :=
      '.NET 10 Desktop Runtime is already installed.' + #13#10#13#10 +
      'Setup can continue installing Display Profile Manager.';
  end
  else
  begin
    DotNetStatusLabel.Caption :=
      'The .NET 10 Windows Desktop Runtime is required to run Display Profile Manager.' + #13#10#13#10 +
      'Click Next to download and install the Microsoft runtime. ' +
      'If the runtime installer requires elevation, Windows will request administrator approval.';
  end;
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := False;

  if PageID = DotNetPage.ID then
    Result := SkipDotNetBootstrap or IsDotNetDesktopInstalled;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = DotNetPage.ID then
    UpdateDotNetPage;
end;

function InstallDotNetDesktopRuntime: Boolean;
var
  InstallerPath: String;
  ResultCode: Integer;
begin
  Result := False;

  if SkipDotNetBootstrap then
  begin
    Result := True;
    Exit;
  end;

  DotNetDownloadPage.Clear;
  DotNetDownloadPage.Add(
    '{#DotNetRuntimeUrl}',
    '{#DotNetInstallerName}',
    '');

  try
    DotNetDownloadPage.Show;
    try
      DotNetDownloadPage.Download;
      if DotNetDownloadPage.AbortedByUser then
        Exit;
    finally
      DotNetDownloadPage.Hide;
    end;
  except
    MsgBox(
      'The .NET 10 Desktop Runtime could not be downloaded.' + #13#10#13#10 +
      GetExceptionMessage,
      mbError,
      MB_OK);
    Exit;
  end;

  InstallerPath := ExpandConstant('{tmp}\{#DotNetInstallerName}');

  if not Exec(
    InstallerPath,
    '',
    '',
    SW_SHOWNORMAL,
    ewWaitUntilTerminated,
    ResultCode) then
  begin
    MsgBox(
      'The .NET 10 Desktop Runtime installer could not be started.' + #13#10#13#10 +
      SysErrorMessage(ResultCode),
      mbError,
      MB_OK);
    Exit;
  end;

  if (ResultCode <> 0) and (ResultCode <> 3010) then
  begin
    MsgBox(
      'The .NET 10 Desktop Runtime installation did not complete.' + #13#10#13#10 +
      'Microsoft installer exit code: ' + IntToStr(ResultCode),
      mbError,
      MB_OK);
    Exit;
  end;

  if not IsDotNetDesktopInstalled then
  begin
    MsgBox(
      'The .NET 10 Desktop Runtime is still not detected after installation.' + #13#10#13#10 +
      'Display Profile Manager cannot continue until the runtime is installed.',
      mbError,
      MB_OK);
    Exit;
  end;

  Result := True;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;

  if CurPageID = DotNetPage.ID then
  begin
    if SkipDotNetBootstrap or IsDotNetDesktopInstalled then
      Exit;

    Result := InstallDotNetDesktopRuntime;
  end;
end;
