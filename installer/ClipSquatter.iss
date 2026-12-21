; Built by build.ps1, which passes AppVersion and HandBrakeVersion.
#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif
#define AppName "ClipSquatter"
#define AppExe "ClipSquatter.exe"

[Setup]
AppId={{B7E4D2A9-31C6-4F58-8E0B-9A2D5C7F1E36}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppName}
DefaultDirName={localappdata}\Programs\{#AppName}
; Per-user install: no admin prompt, nothing to choose.
PrivilegesRequired=lowest
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
DisableWelcomePage=yes
WizardStyle=modern
SetupIconFile=..\src\assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
OutputDir=..\dist
OutputBaseFilename={#AppName}-Setup-{#AppVersion}
Compression=lzma2/ultra64
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

[Files]
Source: "..\publish\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\publish\HandBrakeCLI.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\vendor\handbrake\doc\COPYING"; DestDir: "{app}\licenses"; DestName: "HandBrake-COPYING.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"

[Run]
Filename: "{app}\{#AppExe}"; Description: "Start {#AppName}"; Flags: nowait postinstall

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/f /im {#AppExe}"; Flags: runhidden; RunOnceId: "StopApp"

[Registry]
; The app adds itself to startup; make sure uninstall removes it.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "{#AppName}"; Flags: uninsdeletevalue dontcreatekey

[Code]
const
  // The app's earlier name. Its installer used this AppId.
  OldUninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{6C2B1E7A-4F0D-4B8E-9A61-3D5E2F7C8B90}_is1';

// Close a running copy before files are replaced on upgrade, and quietly remove
// the old "VideoWatcher" install (the app copies its settings over on first start).
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  rc: Integer;
  uninstaller: String;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/f /im {#AppExe}', '', SW_HIDE, ewWaitUntilTerminated, rc);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/f /im VideoWatcher.exe', '', SW_HIDE, ewWaitUntilTerminated, rc);
  if RegQueryStringValue(HKCU, OldUninstallKey, 'UninstallString', uninstaller) then
    Exec(RemoveQuotes(uninstaller), '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART', '', SW_HIDE, ewWaitUntilTerminated, rc);
  Sleep(500);
  Result := '';
end;
