; Optional Inno Setup 6 script for SQLSpark
; Run: ISCC.exe Installer\SQLSpark.iss (after publishing MySqlQueryBrowser to Installer\Stage)

#define MyAppName "SQLSpark"
#define MyAppVersion "2.1"
#define MyAppPublisher "SQLSpark"
#define MyAppExeName "SQLSpark.exe"

[Setup]
AppId={{8F3B6D12-5C4A-4E91-9A2D-7B4E1C8A0F32}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
PrivilegesRequired=admin
OutputDir=Output
OutputBaseFilename=SQLSpark-Setup
SetupIconFile=..\MySqlQueryBrowser\sqlspark.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "Stage\*"; DestDir: "{app}"; Flags: ignoreversion recursivesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\sqlspark.ico"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\sqlspark.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent
