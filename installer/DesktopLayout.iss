; DesktopLayout 安装版脚本 — Inno Setup 6 编译
; 用前先跑: dotnet build .\DesktopLayout.csproj -c Release
; 编译:     ISCC.exe installer\DesktopLayout.iss
;           ISCC 位置: %LOCALAPPDATA%\Programs\Inno Setup 6\（winget 装的）
;                     或 C:\Program Files (x86)\Inno Setup 6\（官方安装包）
;
; 简体中文界面需要 ChineseSimplified.isl（官方安装包不带）：
; 从 https://github.com/kira-96/Inno-Setup-Chinese-Simplified-Translation 下载，
; 放到 Inno Setup 安装目录的 Languages\ 下。没有这个文件就删掉下面 [Languages] 一节，退回英文向导。

#define MyAppName "DesktopLayout"
#define MyAppVersion "1.0.0"
#define MyAppExeName "DesktopLayout.exe"
#define BuildDir "..\bin\Release\net48"

[Setup]
AppId={{77BB037E-255D-43A4-9A42-226707EF2A2F}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=heartdance
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName=桌面布局
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
OutputDir=..\bin\Installer
OutputBaseFilename={#MyAppName}-Setup-{#MyAppVersion}
SetupIconFile=..\Assets\AppIcon.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
; 允许用户在选择「为当前用户安装 / 为所有用户安装」，应用本身只写 %LOCALAPPDATA%，per-user 即可用
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog

[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加快捷方式:"

[Files]
Source: "{#BuildDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\桌面布局"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\桌面布局"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "立即运行 {#MyAppName}"; Flags: nowait postinstall skipifsilent
