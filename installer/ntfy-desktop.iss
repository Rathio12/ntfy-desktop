; Builds ntfy-desktop-setup.exe from the published files in dist\ (see scripts\build.ps1).
; Installs for the current user, so no administrator rights are needed.
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\dist"
#endif
#define RunKey "Software\Microsoft\Windows\CurrentVersion\Run"

[Setup]
AppId={{6E3B6C1A-9C2B-4F0E-9B8D-2A7E5D1C4F90}
AppName=ntfy-desktop
AppVersion={#AppVersion}
AppPublisher=Rathio12
VersionInfoVersion={#AppVersion}
VersionInfoDescription=ntfy-desktop setup
AppPublisherURL=https://github.com/Rathio12/ntfy-desktop
LicenseFile=..\LICENSE
; The app updates itself only when it lives here, so the folder is not offered as a choice.
DefaultDirName={localappdata}\Programs\ntfy-desktop
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
SetupIconFile=..\assets\ntfy.ico
UninstallDisplayIcon={app}\ntfy-desktop.exe
OutputDir=..
OutputBaseFilename=ntfy-desktop-setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Tasks]
Name: autostart; Description: "Start ntfy-desktop when I sign in to Windows"
Name: desktopicon; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "{#SourceDir}\ntfy-desktop.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"
Source: "..\NOTICE"; DestDir: "{app}"

[Icons]
Name: "{userprograms}\ntfy-desktop"; Filename: "{app}\ntfy-desktop.exe"
Name: "{userdesktop}\ntfy-desktop"; Filename: "{app}\ntfy-desktop.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "{#RunKey}"; ValueType: string; ValueName: "ntfy-desktop"; ValueData: """{app}\ntfy-desktop.exe"" --background"; Tasks: autostart

[Run]
Filename: "{app}\ntfy-desktop.exe"; Description: "Start ntfy-desktop"; Flags: nowait postinstall

[Code]
{ The app runs in the tray, so it is closed before its file is replaced or removed. }
procedure CloseApp;
var
  Code: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM ntfy-desktop.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(500);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  CloseApp;
  Result := '';
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
begin
  if Step = usUninstall then
  begin
    CloseApp;
    { Also when it was switched on inside the app. Topics and history are kept. }
    RegDeleteValue(HKCU, '{#RunKey}', 'ntfy-desktop');
  end;
end;
