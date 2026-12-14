# DesktopLayout

Windows 桌面布局备份与恢复工具。免安装，产物约 2 MB，无需额外运行库。

## 功能

- 备份 / 恢复桌面布局，列表管理多个备份，支持带壁纸与图标的布局预览
- 重命名备份，或用当前桌面覆盖某个已有备份（只改备份文件，不动桌面图标）
- 设置项：
  - 语言（中 / 英 / 跟随系统，即时生效）
  - 主题（浅色 / 深色 / 跟随系统，标题栏一并跟随）
  - 外来图标归置角落、桌面尺寸变化时按比例缩放
  - 恢复前自动备份及保留份数
  - 备份保存路径（换目录时自动迁移现有备份）
  - 开机自启动、自动排列图标提醒
- 数据位置：设置 `%LOCALAPPDATA%\DesktopLayout\settings.json`，备份 `%LOCALAPPDATA%\DesktopLayout\Backups\*.json`

## 行为约定

- 备份里有、当前桌面没有的图标：忽略
- 当前桌面有、备份里没有的图标：归入指定角落
- 自启动快捷方式绑定 exe 当前路径；exe 移动后需到设置里重开一次自启动刷新

## 技术栈

- **WPF** on **.NET Framework 4.8**（`net48`）：Win10/11 自带，无需证书或运行库，产物小、免安装
- 界面为原生 WPF，无第三方控件库；Fluent 样式、明暗主题、中英文案全部手写资源字典
- 桌面图标读写走原生 shell API；设置/备份用 `System.Text.Json`
- 语言与主题采用运行时替换 `ResourceDictionary` 的方式热切换，无需重启

## 项目结构

```
DesktopLayout/
├── MainPage.xaml(.cs)        主窗口：备份列表与操作
├── MainWindow.xaml(.cs)      窗口外壳、标题栏
├── App.xaml(.cs)             启动时初始化主题与语言
├── Controls/                 SettingsView / DialogWindow / InfoBar / LayoutPreview
├── Services/                 布局读写、备份、设置、自启动、Loc(语言)、ThemeService(主题)
├── Theme/                    Fluent.xaml 样式 + Palette.{Light,Dark} + Strings.{zh,en}
├── installer/DesktopLayout.iss   Inno Setup 安装脚本
├── design/icons/build.ps1        从矢量重生成 AppIcon.ico
├── Polyfill.cs               net48 缺失 API 的等价实现（MathX 等）
└── DesktopLayout.csproj      目标框架 net48、版本号 <Version>
```

## 开发

```powershell
dotnet run                # 直接编译并启动调试
```

仅需 .NET SDK（自带 net48 参考程序集），无需其它工具链。版本号在 `DesktopLayout.csproj` 的 `<Version>`（「关于」页运行时读取）与 `installer\DesktopLayout.iss` 的 `MyAppVersion` 两处，发版时一并改。

## 打包发布

发布前先构建（勿用 `bin\Debug` 的产物）：

```powershell
dotnet build .\DesktopLayout.csproj -c Release   # 产物 bin\Release\net48\
```

产物目录约 2 MB，主程序 `DesktopLayout.exe` 连同 `System.Text.Json.dll` 等传递依赖，exe 与这些 dll 必须同目录。在此之上出两种形态：

### 免安装版（zip）

直接把产物目录压成 zip，解压双击 `DesktopLayout.exe` 即用：

```powershell
Compress-Archive -Path .\bin\Release\net48\* -DestinationPath .\bin\DesktopLayout-portable.zip
```

### 安装版（Inno Setup）

用 Inno Setup 6 编译 `installer\DesktopLayout.iss`（需先装：`winget install JRSoftware.InnoSetup`）：

```powershell
# ISCC.exe 位置随安装方式而异：
#   winget 装：%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe
#   官方安装包：C:\Program Files (x86)\Inno Setup 6\ISCC.exe
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" .\installer\DesktopLayout.iss
```

输出 `bin\Installer\DesktopLayout-Setup-<版本>.exe`（约 2.7 MB），向导中/英双语（跟随系统显示语言，选不中才弹语言选择框），自带卸载器、开始菜单/桌面快捷方式与「安装完直接运行」。用户可在向导里选「为当前用户 / 为所有用户」，前者不需管理员——应用数据都在 `%LOCALAPPDATA%`，per-user 足够。

英文向导由 Inno 自带的 `Default.isl` 提供，不用准备。**简体中文要自己下 `ChineseSimplified.isl`**——Inno Setup 发行版不含简体中文（本机这份只有 29 种语言 + 英文 `Default.isl`），缺它编译直接报 `Couldn't open include file "...\Languages\ChineseSimplified.isl"`：

1. 查本机 Inno 版本：跑一次编译，`ISCC.exe` 输出开头的 `Compiler engine version: Inno Setup 6.7.3` 就是（`ISCC.exe` 的版本资源是 0.0.0.0，读不出来）。
2. 下载译文：Inno 官方译文索引 <https://jrsoftware.org/files/istrans/>（`Default.isl` 头部也指向这里）汇总各语言来源；简体中文属第三方维护，社区常用 <https://github.com/kira-96/Inno-Setup-Chinese-Simplified-Translation>，在 Releases 里挑版本号与本机匹配的那份 `ChineseSimplified.isl`。
3. 放进 Inno 的 `Languages\` 目录（和 `Default.isl` 同级，**不是**项目目录）：
   - winget 安装：`%LOCALAPPDATA%\Programs\Inno Setup 6\Languages\`
   - 官方安装包：`C:\Program Files (x86)\Inno Setup 6\Languages\`（写这个目录需要管理员）

版本不完全匹配也编得过：译文里多出的键警告 `... is not recognized by this version of Inno Setup. Ignoring.`，缺的键警告 `A message named "X" has not been defined for the "chinesesimplified" language. Will use the English message from Default.isl.` 并回退英文，都不中断编译。想确认中文向导覆盖是否完整，看编译输出里有无这两类警告即可（干净输出 = 全覆盖）。快捷方式名跟随向导语言（中「桌面布局」/ 英「DesktopLayout」），与应用内语言设置互不影响。
