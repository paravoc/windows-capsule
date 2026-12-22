#ifndef BuildRoot
  #error BuildRoot is required
#endif
#ifndef AppVersion
  #error AppVersion is required
#endif

#define CapsuleId "paravoc.windows-capsule"
#define StartupName "DynamicIsland.Personal"
#define RunKey "Software\Microsoft\Windows\CurrentVersion\Run"

[Setup]
AppId={#CapsuleId}
AppName=Островок
AppVersion={#AppVersion}
AppPublisher=paravoc
AppPublisherURL=https://github.com/paravoc/windows-capsule
AppCopyright=© 2026 kadrxy. Изменения © 2026 paravoc
DefaultDirName={localappdata}\Programs\WindowsCapsule
DefaultGroupName=Островок
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible or arm64
ArchitecturesInstallIn64BitMode=x64compatible or arm64
MinVersion=10.0.19041
DisableWelcomePage=yes
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
DisableFinishedPage=yes
LicenseFile=Terms.txt
WizardStyle=modern
OutputDir={#BuildRoot}\release
OutputBaseFilename=Windows-Capsule-Setup
UninstallDisplayIcon={app}\DynamicIsland.exe
Compression=lzma2/normal
SolidCompression=yes
CloseApplications=yes
RestartApplications=no
VersionInfoVersion={#AppVersion}.0

[Languages]
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"

[Messages]
ButtonNext=Установить

[Files]
Source: "{#BuildRoot}\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Check: not IsArm64
Source: "{#BuildRoot}\win-arm64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Check: IsArm64
Source: "Terms.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\Островок"; Filename: "{app}\DynamicIsland.exe"; WorkingDir: "{app}"

[Registry]
Root: HKCU; Subkey: "{#RunKey}"; ValueType: string; ValueName: "{#StartupName}"; ValueData: """{app}\DynamicIsland.exe"""; Check: RegisterStartup

[Run]
Filename: "{app}\DynamicIsland.exe"; WorkingDir: "{app}"; Flags: nowait skipifsilent

[Code]
var
  FirstInstall: Boolean;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then
    FirstInstall := not RegKeyExists(HKCU,
      'Software\Microsoft\Windows\CurrentVersion\Uninstall\{#CapsuleId}_is1');
end;

function RegisterStartup: Boolean;
var
  Command: String;
begin
  { Keep an opt-out on upgrade. Repoint an enabled portable copy to this installation. }
  if RegQueryStringValue(HKCU, '{#RunKey}', '{#StartupName}', Command) then
    Result := SameText(ExtractFileName(RemoveQuotes(Trim(Command))), 'DynamicIsland.exe')
  else
    Result := FirstInstall and not RegValueExists(HKCU, '{#RunKey}', '{#StartupName}');
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Command: String;
begin
  { Another copy may have taken over the switch after installation. }
  if CurUninstallStep = usPostUninstall then
    if RegQueryStringValue(HKCU, '{#RunKey}', '{#StartupName}', Command) then
      if PathSame(RemoveQuotes(Trim(Command)), ExpandConstant('{app}\DynamicIsland.exe')) then
        RegDeleteValue(HKCU, '{#RunKey}', '{#StartupName}');
end;
