; DroidLink 安装包脚本（Inno Setup 6）
; 先用 scripts\publish.ps1 生成 dist\win-x64，再运行 scripts\build-installer.ps1。
; 默认安装在当前用户的 LocalAppData\Programs 下，无需管理员权限。

#define AppName "DroidLink"
#define AppVersion "1.2.0"
#define AppPublisher "DroidLink"
#define AppExeName "DroidLink.exe"

[Setup]
AppId={{8F3A2C41-7B6E-4D2A-9C15-5E7B0D91A3C4}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={autopf}\DroidLink
DefaultGroupName=DroidLink
DisableProgramGroupPage=yes
OutputDir=..\dist\installer
OutputBaseFilename=DroidLink-Setup-{#AppVersion}-x64
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\{#AppExeName}
SetupIconFile=..\dist\win-x64\{#AppExeName}
VersionInfoVersion={#AppVersion}

#ifdef HAVE_ZH
[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
#endif

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加图标:"

[Files]
Source: "..\dist\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\DroidLink"; Filename: "{app}\{#AppExeName}"
Name: "{group}\卸载 DroidLink"; Filename: "{uninstallexe}"
Name: "{autodesktop}\DroidLink"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "立即启动 DroidLink"; Flags: nowait postinstall skipifsilent
