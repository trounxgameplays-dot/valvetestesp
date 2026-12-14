#define AppName "Project B Server Observer"
#define AppVersion "0.1.0"
#define DesktopDir "..\artifacts\desktop"
#define ApiDir "..\artifacts\api"

[Setup]
AppId={{A1D51A8D-24C1-4B91-91CF-2E5A3A9A0101}
AppName={#AppName}
AppVersion={#AppVersion}
DefaultDirName={localappdata}\Programs\ProjectB Server Observer
DefaultGroupName={#AppName}
OutputDir=output
OutputBaseFilename=ProjectB-Setup-x64
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=lowest
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Files]
Source: "{#DesktopDir}\*"; DestDir: "{app}\Desktop"; Flags: recursesubdirs ignoreversion
Source: "{#ApiDir}\*"; DestDir: "{app}\Api"; Flags: recursesubdirs ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\Project B Observer"; Filename: "{app}\Desktop\ProjectB.Observer.exe"
Name: "{group}\Project B API"; Filename: "{app}\Api\ProjectB.Telemetry.Api.exe"
