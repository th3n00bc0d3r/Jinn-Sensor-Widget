; Built by build.ps1, which passes Version and PublishDir.
#define App "Jinn Sensor Widget"
#define Exe "JinnSensorWidget.exe"
#define DriverUrl "https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe"
#define DriverSha "1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032"

[Setup]
AppId={{6B0C1E6A-52C4-4B0E-9C39-7A7B5D1F2E41}
AppName={#App}
AppVersion={#Version}
AppPublisher=Jinn Widgets
AppPublisherURL=https://github.com/th3n00bc0d3r/Jinn-Sensor-Widget
DefaultDirName={autopf}\Jinn Widgets\Sensor Widget
DefaultGroupName=Jinn Widgets
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
SetupIconFile=..\src\SensorWidget.ico
UninstallDisplayIcon={app}\{#Exe}
UninstallDisplayName={#App}
OutputDir=..\dist
OutputBaseFilename=JinnSensorWidget-Setup-{#Version}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
; The widget starts with administrator rights, so its files must be where normal programs cannot change them.
PrivilegesRequired=admin
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.17763
CloseApplications=no

[Tasks]
Name: driver; Description: "Install the PawnIO sensor driver (needed for CPU and fan readings, downloads 3 MB)"; Check: DriverMissing
Name: startup; Description: "Start with Windows"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#App}"; Filename: "{app}\{#Exe}"

[Run]
Filename: "{app}\{#Exe}"; Parameters: "--startup on"; Tasks: startup; Flags: runhidden; StatusMsg: "Setting up start with Windows..."
Filename: "{app}\{#Exe}"; Description: "Start {#App}"; Flags: postinstall nowait skipifsilent runascurrentuser

[UninstallRun]
Filename: "{app}\{#Exe}"; Parameters: "--quit"; Flags: runhidden; RunOnceId: "Quit"
Filename: "{app}\{#Exe}"; Parameters: "--startup off"; Flags: runhidden; RunOnceId: "Startup"

[Code]
function DriverMissing: Boolean;
begin
  Result := not RegKeyExists(HKLM64, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO')
    and not RegKeyExists(HKLM32, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Result := '';
  if FileExists(ExpandConstant('{app}\{#Exe}')) then
    if not Exec(ExpandConstant('{app}\{#Exe}'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code) or (Code <> 0) then
      Result := 'The widget is still running. Close it from its icon near the clock, then try again.';
end;

{ The widget also works without the driver, only with fewer readings, so a problem here does not stop the installation. }
procedure InstallDriver;
var
  Code: Integer;
  Problem: String;
begin
  Problem := '';
  try
    WizardForm.StatusLabel.Caption := 'Installing the PawnIO sensor driver...';
    DownloadTemporaryFile('{#DriverUrl}', 'PawnIO_setup.exe', '{#DriverSha}', nil);
    if not Exec(ExpandConstant('{tmp}\PawnIO_setup.exe'), '-install -silent', '', SW_HIDE, ewWaitUntilTerminated, Code) then
      Problem := SysErrorMessage(Code)
    else if (Code <> 0) and (Code <> 3010) then
      Problem := SysErrorMessage(Code);
  except
    Problem := GetExceptionMessage;
  end;
  Log('Driver: ' + Problem);
  if Problem <> '' then
    SuppressibleMsgBox('The sensor driver could not be installed, so CPU and fan readings will be missing. Run this installer again to retry, or get the driver from pawnio.eu.'
      + #13#10#13#10 + Problem, mbInformation, MB_OK, IDOK);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if (CurStep = ssPostInstall) and WizardIsTaskSelected('driver') then
    InstallDriver;
end;
