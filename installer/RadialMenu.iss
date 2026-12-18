[Setup]
AppId=RadialMenu
AppName=Noma Menu
AppVersion=1.0.0
DefaultDirName={autopf}\RadialMenu
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\RadialMenu.exe
SetupIconFile=..\Assets\NomaMenu.ico
OutputDir=output
OutputBaseFilename=RadialMenuSetup
Compression=lzma2
SolidCompression=yes

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked
Name: "startup"; Description: "Run Noma Menu when I sign in to Windows"; Flags: unchecked

[Files]
Source: "..\publish\win-x64\RadialMenu.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Noma Menu"; Filename: "{app}\RadialMenu.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\Noma Menu"; Filename: "{app}\RadialMenu.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "RadialMenu"; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "RadialMenu"; ValueData: """{app}\RadialMenu.exe"""; Tasks: startup

[Run]
Filename: "{app}\RadialMenu.exe"; Description: "Launch Noma Menu"; Flags: nowait postinstall skipifsilent
