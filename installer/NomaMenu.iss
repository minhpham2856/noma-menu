[Setup]
AppId=RadialMenu
AppName=NomaMenu
AppVersion=1.0.0
DefaultDirName={autopf}\NomaMenu
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\NomaMenu.exe
SetupIconFile=..\Assets\NomaMenu.ico
OutputDir=output
OutputBaseFilename=NomaMenuSetup
Compression=lzma2
SolidCompression=yes

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked
Name: "startup"; Description: "Run NomaMenu when I sign in to Windows"; Flags: unchecked

[Files]
Source: "..\publish\win-x64\NomaMenu.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\NomaMenu"; Filename: "{app}\NomaMenu.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\NomaMenu"; Filename: "{app}\NomaMenu.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "RadialMenu"; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "RadialMenu"; ValueData: """{app}\NomaMenu.exe"""; Tasks: startup

[Run]
Filename: "{app}\NomaMenu.exe"; Description: "Launch NomaMenu"; Flags: nowait postinstall skipifsilent
