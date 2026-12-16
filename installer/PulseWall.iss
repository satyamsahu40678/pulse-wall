#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif

[Setup]
AppId={{8E6D204A-29F0-4C80-9DC8-0D7D9F6A7E21}
AppName=PulseWall
AppVersion={#AppVersion}
AppVerName=PulseWall {#AppVersion}
AppPublisher=PulseWall
AppPublisherURL=https://github.com/satyamsahu40678/pulse-wall
AppSupportURL=https://github.com/satyamsahu40678/pulse-wall/issues
DefaultDirName={localappdata}\Programs\PulseWall
DefaultGroupName=PulseWall
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
OutputDir=..\artifacts
OutputBaseFilename=PulseWall-Setup-win-x64-v{#AppVersion}
SetupIconFile=..\src\PulseWall.Windows\Assets\PulseWall.ico
UninstallDisplayIcon={app}\Assets\PulseWall.ico
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
VersionInfoCompany=PulseWall
VersionInfoProductName=PulseWall
VersionInfoProductVersion={#AppVersion}
VersionInfoVersion={#AppVersion}.0
SetupLogging=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "..\artifacts\publish\win-x64\PulseWall.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\artifacts\publish\win-x64\README-FIRST.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\artifacts\publish\win-x64\VERSION.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\artifacts\publish\win-x64\Assets\PulseWall.ico"; DestDir: "{app}\Assets"; Flags: ignoreversion
Source: "..\artifacts\publish\win-x64\Assets\PulseWall.svg"; DestDir: "{app}\Assets"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\PulseWall"; Filename: "{app}\PulseWall.exe"; WorkingDir: "{app}"; IconFilename: "{app}\Assets\PulseWall.ico"
Name: "{autodesktop}\PulseWall"; Filename: "{app}\PulseWall.exe"; WorkingDir: "{app}"; IconFilename: "{app}\Assets\PulseWall.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\PulseWall.exe"; Description: "Launch PulseWall"; WorkingDir: "{app}"; Flags: postinstall nowait skipifsilent
