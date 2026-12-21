#ifndef BuildRoot
  #error BuildRoot is required
#endif
#ifndef AppVersion
  #error AppVersion is required
#endif

[Setup]
AppId=paravoc.windows-capsule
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

[Run]
Filename: "{app}\DynamicIsland.exe"; WorkingDir: "{app}"; Flags: nowait skipifsilent
