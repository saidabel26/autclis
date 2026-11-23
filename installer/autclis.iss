; autclis installer (Inno Setup 6).
; Built by scripts\Publish-Windows.ps1 -Installer, which passes AppVersion and SourceExe.
; Installs per user (no administrator rights), adds Start menu and optional desktop shortcuts,
; and registers an uninstaller in Settings > Apps.

#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif
#ifndef SourceExe
  #define SourceExe "..\dist\win-x64\autclis.exe"
#endif

[Setup]
AppId={{8C1B4F0E-6A2D-4E9B-9F3C-2B7D5A1E4C60}
AppName=autclis
AppVersion={#AppVersion}
AppVerName=autclis {#AppVersion}
AppPublisher=autclis
DefaultDirName={localappdata}\Programs\autclis
DefaultGroupName=autclis
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputBaseFilename=autclis-setup
SetupIconFile=..\Assets\autclis.ico
UninstallDisplayIcon={app}\autclis.exe
UninstallDisplayName=autclis
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#SourceExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\autclis"; Filename: "{app}\autclis.exe"
Name: "{autodesktop}\autclis"; Filename: "{app}\autclis.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\autclis.exe"; Description: "{cm:LaunchProgram,autclis}"; Flags: nowait postinstall skipifsilent
