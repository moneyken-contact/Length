#define AppVersion "1.0.0"

[Setup]
AppId={{36A074DF-94FA-41F9-B34D-B479C1FDC81C}
AppName=Length
AppVersion={#AppVersion}
AppPublisher=moneyken-contact
AppPublisherURL=https://github.com/moneyken-contact/Length
AppUpdatesURL=https://github.com/moneyken-contact/Length/releases/latest
DefaultDirName={localappdata}\Programs\Length
PrivilegesRequired=lowest
MinVersion=10.0.17763
DisableProgramGroupPage=yes
DisableDirPage=yes
SetupIconFile=Length.ico
UninstallDisplayIcon={app}\Length.exe
OutputDir=dist
OutputBaseFilename=Length-Setup
VersionInfoVersion={#AppVersion}
WizardStyle=modern
RestartApplications=no

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "dist\Length.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Length"; Filename: "{app}\Length.exe"; WorkingDir: "{app}"

[Run]
Filename: "{app}\Length.exe"; Description: "{cm:LaunchProgram,Length}"; Flags: nowait postinstall skipifsilent
