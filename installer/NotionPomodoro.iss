; Inno Setup 6 script for Notion Pomodoro (per-user install, unsigned).
; Build with: ISCC installer\NotionPomodoro.iss
; Expects the portable publish output in dist\publish\ (see scripts\build-release.ps1).

#define MyAppName "Notion Pomodoro"
#define MyAppVersion "1.0.0"
#define MyAppExeName "NotionPomodoro.exe"
#define MyAppPublisher "Notion Pomodoro"

[Setup]
AppId={{9B5C1D2E-6A4F-4E08-8B7A-3F2D91C0A744}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\Programs\NotionPomodoro
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=NotionPomodoro-Setup-{#MyAppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\{#MyAppExeName}
; Unsigned by decision: no code signing certificate for this release candidate.

[Files]
Source: "..\dist\publish\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\dist\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "{#MyAppExeName}"

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; User data in {localappdata}\NotionPomodoro is intentionally preserved on uninstall.
Type: filesandordirs; Name: "{app}"
