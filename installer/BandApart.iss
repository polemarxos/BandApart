; Inno Setup for BandApart.
; At the start it asks: install only for me (no administrator, in %LOCALAPPDATA%\Programs, the default)
; or for all users (administrator, in Program Files). Command line: /CURRENTUSER or /ALLUSERS.
; The app updates itself by replacing its files in this folder (it downloads the portable release file
; by its exact name, never the Setup), so in an all-users install the folder is made writable for users.
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\dist\app"
#endif

[Setup]
AppId={{DE4931BF-3A9A-51FD-8E35-AA488F8F6C56}
AppName=BandApart
AppVersion={#AppVersion}
AppVerName=BandApart {#AppVersion}
AppPublisher=polemarxos
AppPublisherURL=https://polemarxos.github.io/app/bandapart/
AppSupportURL=https://github.com/polemarxos/BandApart/issues
DefaultDirName={autopf}\BandApart
DefaultGroupName=BandApart
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
UsePreviousPrivileges=yes
OutputDir=..\dist
OutputBaseFilename=BandApart-Setup-{#AppVersion}
SetupIconFile=..\BandApart\app.ico
UninstallDisplayIcon={app}\BandApart.exe
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
RestartApplications=no

[Languages]
#if FileExists(CompilerPath + "Languages\Unofficial\Greek.isl")
Name: "greek"; MessagesFile: "compiler:Languages\Unofficial\Greek.isl"
#elif FileExists(CompilerPath + "Languages\Greek.isl")
Name: "greek"; MessagesFile: "compiler:Languages\Greek.isl"
#endif
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Dirs]
; Self-update writes here, also in an all-users install.
Name: "{app}"; Permissions: users-modify

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[UninstallDelete]
; Files the app made itself. The library folder (separated songs) is the user's and stays.
Type: files; Name: "{app}\BandApart*.old*"
Type: files; Name: "{app}\*.old.exe"
Type: filesandordirs; Name: "{app}\tools"

[Icons]
Name: "{group}\BandApart"; Filename: "{app}\BandApart.exe"
Name: "{group}\{cm:UninstallProgram,BandApart}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\BandApart"; Filename: "{app}\BandApart.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\BandApart.exe"; Description: "{cm:LaunchProgram,BandApart}"; Flags: nowait postinstall skipifsilent
