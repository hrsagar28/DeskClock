; DeskClock installer: per-user (no administrator prompt), ARM64 only.
[Setup]
AppId={{7C2E4F1A-93B5-4D60-A8E7-2F5B6C9D1E30}
AppName=DeskClock
AppVersion=1.0.0
AppPublisher=Sagar H R
DefaultDirName={localappdata}\Programs\DeskClock
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
OutputDir=dist
OutputBaseFilename=DeskClock-ARM64
SetupIconFile=src\Assets\app.ico
UninstallDisplayIcon={app}\DeskClock.exe
UninstallDisplayName=DeskClock
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=no

[Files]
Source: "out\app\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autoprograms}\DeskClock"; Filename: "{app}\DeskClock.exe"

[Run]
Filename: "{app}\DeskClock.exe"; Description: "Start DeskClock"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/IM DeskClock.exe /F"; Flags: runhidden; RunOnceId: "StopDeskClock"

[Registry]
; the app adds this entry itself (Start with Windows); remove it when uninstalling
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "DeskClock"; ValueType: none; Flags: uninsdeletevalue dontcreatekey

[Code]
// updating over a running copy: stop it first so its files can be replaced
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  rc: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM DeskClock.exe /F', '', SW_HIDE, ewWaitUntilTerminated, rc);
  Sleep(400);
  Result := '';
end;
