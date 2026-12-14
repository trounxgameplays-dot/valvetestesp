#define MyAppName "Project B"
#ifndef AppVersion
  #define AppVersion "0.11.0-rc1"
#endif
#ifndef SourceRoot
  #define SourceRoot "..\artifacts"
#endif

[Setup]
AppId={{03C457B4-F0AE-4E45-8B28-4050B85B0DBB}
AppName={#MyAppName}
AppVersion={#AppVersion}
AppVerName={#MyAppName} {#AppVersion}
AppPublisher=Project B
DefaultDirName={autopf}\Project B
DefaultGroupName=Project B
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=admin
OutputDir=..\artifacts\release
OutputBaseFilename=ProjectB-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\desktop\ProjectB.Observer.exe
CloseApplications=yes
RestartApplications=no
SetupLogging=yes

[Types]
Name: "overlayonly"; Description: "Somente Overlay CS2 (recomendado)"
Name: "full"; Description: "Instalação completa"
Name: "custom"; Description: "Personalizada"; Flags: iscustom

[Components]
Name: "overlay"; Description: "Project B CS2 Overlay (HUD transparente)"; Types: overlayonly full custom
Name: "docs"; Description: "Tutorial e documentação"; Types: overlayonly full custom
Name: "desktop"; Description: "Project B Observer (desktop)"; Types: full custom
Name: "api"; Description: "API local de telemetria"; Types: full custom
Name: "adapter"; Description: "Plugin para servidor CS2 dedicado"; Types: full custom

[Tasks]
Name: "desktopicon"; Description: "Criar atalho na área de trabalho"; GroupDescription: "Atalhos:"; Flags: unchecked

[Files]
Source: "{#SourceRoot}\desktop\*"; DestDir: "{app}\desktop"; Flags: ignoreversion recursesubdirs createallsubdirs; Components: desktop
Source: "{#SourceRoot}\overlay\*"; DestDir: "{app}\overlay"; Flags: ignoreversion recursesubdirs createallsubdirs; Components: overlay
Source: "{#SourceRoot}\api\*"; DestDir: "{app}\api"; Flags: ignoreversion recursesubdirs createallsubdirs; Components: api
Source: "{#SourceRoot}\cs2-adapter\*"; DestDir: "{app}\cs2-adapter"; Flags: ignoreversion recursesubdirs createallsubdirs; Components: adapter
Source: "{#SourceRoot}\docs\*"; DestDir: "{app}\docs"; Flags: ignoreversion recursesubdirs createallsubdirs; Components: docs
Source: "{#SourceRoot}\scripts\*"; DestDir: "{app}\scripts"; Flags: ignoreversion recursesubdirs createallsubdirs; Components: api or desktop or docs
Source: "{#SourceRoot}\server-config\*"; DestDir: "{app}\server-config"; Flags: ignoreversion recursesubdirs createallsubdirs; Components: adapter or docs
Source: "{#SourceRoot}\README.md"; DestDir: "{app}"; Flags: ignoreversion; Components: docs

[Icons]
Name: "{group}\Project B Observer"; Filename: "{app}\desktop\ProjectB.Observer.exe"; WorkingDir: "{app}\desktop"; Components: desktop
Name: "{group}\Project B CS2 Overlay"; Filename: "{app}\overlay\ProjectB.Overlay.exe"; WorkingDir: "{app}\overlay"; Components: overlay
Name: "{group}\Iniciar API do Project B"; Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoExit -NoProfile -ExecutionPolicy Bypass -File ""{app}\scripts\Start-ProjectBApi.ps1"""; WorkingDir: "{app}"; Components: api
Name: "{group}\Configurar credenciais (API ou desktop)"; Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\scripts\Configure-ProjectB.ps1"""; WorkingDir: "{app}"; Components: api or desktop
Name: "{userdesktop}\Project B Observer"; Filename: "{app}\desktop\ProjectB.Observer.exe"; WorkingDir: "{app}\desktop"; Tasks: desktopicon; Components: desktop

[Run]
Filename: "{app}\desktop\ProjectB.Observer.exe"; Description: "Abrir Project B Observer"; WorkingDir: "{app}\desktop"; Flags: postinstall nowait skipifsilent runasoriginaluser; Components: desktop
Filename: "{app}\overlay\ProjectB.Overlay.exe"; Description: "Abrir Project B CS2 Overlay"; WorkingDir: "{app}\overlay"; Flags: postinstall nowait skipifsilent runasoriginaluser; Components: overlay

