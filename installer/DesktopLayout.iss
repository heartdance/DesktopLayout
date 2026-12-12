; DesktopLayout 安装版脚本 — Inno Setup 6 编译
; 用前先跑: dotnet build .\DesktopLayout.csproj -c Release
; 编译:     ISCC.exe installer\DesktopLayout.iss
;           ISCC 位置: %LOCALAPPDATA%\Programs\Inno Setup 6\（winget 装的）
;                     或 C:\Program Files (x86)\Inno Setup 6\（官方安装包）
;
; 向导中/英双语，按系统显示语言自动选，检测不到才弹语言选择框。
; 英文向导编译器自带（Default.isl）；简体中文需要 ChineseSimplified.isl（官方安装包不带）：
; 从 https://github.com/kira-96/Inno-Setup-Chinese-Simplified-Translation 下载，
; 放到 Inno Setup 安装目录的 Languages\ 下，缺它编译会报错。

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
DefaultGroupName={cm:DisplayName}
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
OutputDir=..\bin\Installer
OutputBaseFilename={#MyAppName}-Setup-{#MyAppVersion}
SetupIconFile=..\Assets\AppIcon.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
; 向导语言取系统显示语言；[Languages] 第一项 english 为兜底
LanguageDetectionMethod=uilanguage
ShowLanguageDialog=auto
; 允许用户在选择「为当前用户安装 / 为所有用户安装」，应用本身只写 %LOCALAPPDATA%，per-user 即可用
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

; 向导中自填的文案，按语言各一份；与应用内 Theme/Strings.*.xaml 无关
[CustomMessages]
english.DisplayName=DesktopLayout
english.DesktopShortcut=Create a desktop shortcut
english.ShortcutGroup=Additional shortcuts:
english.RunNow=Launch DesktopLayout
chinesesimplified.DisplayName=桌面布局
chinesesimplified.DesktopShortcut=创建桌面快捷方式
chinesesimplified.ShortcutGroup=附加快捷方式:
chinesesimplified.RunNow=立即运行 桌面布局

[Tasks]
Name: "desktopicon"; Description: "{cm:DesktopShortcut}"; GroupDescription: "{cm:ShortcutGroup}"

[Files]
Source: "{#BuildDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{cm:DisplayName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{cm:DisplayName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:RunNow}"; Flags: nowait postinstall skipifsilent
