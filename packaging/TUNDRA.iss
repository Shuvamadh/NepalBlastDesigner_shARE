; TUNDRA Windows installer (Inno Setup 6). Build: iscc /DAppFolder=<published app folder> /DAppVersion=<x> /DOutputName=<name> TUNDRA.iss
; Per-user by default (no admin rights needed); the user may choose an all-users install on the first page.
#ifndef AppFolder
  #error Pass /DAppFolder=<folder made by dotnet publish + add_gmsh.ps1>
#endif
#ifndef AppVersion
  #define AppVersion "0.9.0-beta"
#endif
#ifndef OutputName
  #define OutputName "TUNDRA-setup"
#endif

[Setup]
AppId={{7E3C1B52-4F7A-4C1E-9D3B-5A0F2E8C6B11}
AppName=TUNDRA
AppVersion={#AppVersion}
AppVerName=TUNDRA {#AppVersion}
AppPublisher=TUNDRA
DefaultDirName={autopf}\TUNDRA
DefaultGroupName=TUNDRA
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=.
OutputBaseFilename={#OutputName}
SetupIconFile=..\src\NepalBlastDesigner.UI\TUNDRA.ico
UninstallDisplayIcon={app}\NepalBlastDesigner.UI.exe
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"

[Files]
Source: "{#AppFolder}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\TUNDRA"; Filename: "{app}\NepalBlastDesigner.UI.exe"
Name: "{autoprograms}\TUNDRA third-party notices"; Filename: "{app}\THIRD_PARTY_NOTICES.md"
Name: "{autodesktop}\TUNDRA"; Filename: "{app}\NepalBlastDesigner.UI.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\NepalBlastDesigner.UI.exe"; Description: "Start TUNDRA"; Flags: nowait postinstall skipifsilent
