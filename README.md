这是一个windows桌面图标布局备份与恢复相关的应用。

支持以下功能：

- 备份桌面现有图标布局
- 以列表展示所有备份的桌面图标布局
- 展示每个备份布局的预览
- 从备份中恢复当前桌面图标布局
- 设置弹窗（右上角「设置」）：
  - 新增图标放到哪个角落
  - 桌面尺寸变化时是否按比例缩放
  - 恢复前是否自动备份当前布局，以及自动备份的保留数量
  - 备份文件的保存路径（可浏览选择，换文件夹时现有备份会复制过去）
  - 开机自启动（在当前用户的「启动」文件夹里放一个快捷方式）
  - 桌面开启「自动排列图标」时是否提醒

注意事项：

- 当备份的布局中存在当前桌面不存在的图标，则忽略此图标
- 当当前桌面存在备份的布局中不存在的图标，则统一放置在角落
- 设置保存在 `%LOCALAPPDATA%\DesktopLayout\settings.json`，备份默认为 `%LOCALAPPDATA%\DesktopLayout\Backups\*.json`

## 打包发布

需要 .NET SDK 11（`dotnet --version`）和 [WinApp CLI](https://github.com/microsoft/WinAppCli)
（一次性安装：`winget install Microsoft.winappcli --source winget`）。除此之外打包本身全在本机完成，
只要 NuGet 包已经还原过就不再联网。

### 一、MSIX 安装包（推荐）

MSIX 是这个工程的原生发布形态：装完有包标识，开始菜单能搜到，升级安装不会留下散落的文件，
「开机自启动」也能稳定指向包而不是某个 exe 路径。

```powershell
# 一次性：生成自签名测试证书（发布者取自 Package.appxmanifest 的 CN=AppPublisher）
winapp cert generate --output .\dist\devcert.pfx

# 一次性：让本机信任这张证书，需要管理员权限，否则后面 Add-AppxPackage 会失败
winapp cert install .\dist\devcert.pfx

# 打 x64 包，顺带签名
winapp package .\DesktopLayout.csproj -c Release --arch x64 --cert .\dist\devcert.pfx --output .\dist\DesktopLayout-x64.msix
```

产物 `dist\DesktopLayout-x64.msix`，约 35 MB。`Properties/PublishProfiles\*.pubxml` 里
`SelfContained=true`，所以 .NET 运行时已经打进去了，目标机器不用装 .NET。
但包仍然声明了 `Microsoft.WindowsAppRuntime.2` 框架包依赖（Windows 11 一般随系统更新已有），
要给干净的机器用就加 `--self-contained`，把 Windows App SDK 运行时一起打进去，包会涨到约 64 MB，
`AppxManifest.xml` 里也就不再有框架包依赖。

装 / 卸：

```powershell
Add-AppxPackage .\dist\DesktopLayout-x64.msix
Get-AppxPackage *E5AC5E0B* | Remove-AppxPackage
```

未签名的包在正常系统上装不了，所以 `--cert` 不能省（`--no-sign` 只在交给 Microsoft Store 签名时用）；
`Add-AppxPackage` 报证书链相关的错，就是 `winapp cert install` 还没跑（或没用管理员权限跑）。

同时出 x64 和 arm64 就重复传 `--arch`，会得到一个 `.msixbundle`：

```powershell
winapp package .\DesktopLayout.csproj -c Release --arch x64 --arch arm64 --cert .\dist\devcert.pfx
```

（跨架构发布需要对应 RID 的运行时包，本机没缓存的话这一步会去 NuGet 下载。）

版本号在 `Package.appxmanifest` 的 `<Identity Version="1.0.0.0" />`，每次对外发布都要递增，
同版本重装没问题，但低版本覆盖高版本会被系统拒绝。

### 二、免安装的 exe 目录（能生成，但在这台机器上跑不起来）

```powershell
dotnet publish .\DesktopLayout.csproj -c Release -p:Platform=x64
```

输出在 `bin\Release\net11.0-windows10.0.26100.0\win-x64\publish\`，约 79 MB，里面有 `DesktopLayout.exe`。
但实测在这台 Windows 10 19045 上双击不会出窗口：进程启动即在 `Microsoft.UI.Xaml.dll` 里以
`0xc000027b` 崩掉。换 `-p:WindowsPackageType=None`（改为依赖系统里已装的 Windows App Runtime）、
或者再加 `-p:WindowsAppSDKSelfContained=true` 把运行时摊平进目录，都是同样的启动即崩 ——
这个工程的 WinUI 3 是按「有包标识」接进来的，脱离 MSIX 就没有可用的启动路径。

所以这个 publish 目录只当中间产物看。想要「一个能直接跑的程序」，就用上面的 MSIX：
`Add-AppxPackage` 之后开始菜单里搜「DesktopLayout」启动，体验上和一个普通 exe 没区别，
而且 `Services/AutoStartManager.cs` 能把开机自启动指向包（exe 目录一旦被移动，自启动就废了）。
开发调试用 `dotnet run`，它会通过 winapp 注册一个调试用的包标识。

### 常见坑

- `dotnet build -c Release` 报 `NETSDK1102`（不支持优化程序集大小）：csproj 在 Release 下开了
  `PublishTrimmed`/`PublishReadyToRun`，而裁剪要求 `SelfContained=true`，这个属性只在
  `win-$(Platform).pubxml` 里，所以必须显式给平台 —— `dotnet build -c Release -p:Platform=x64` 才能过。
  直接 `dotnet publish` 也会自动选到 pubxml。
- `dotnet run` 用于开发调试（见 `AGENTS.md`），别拿 `bin\Debug` 里的 exe 当发布产物。
- `dist/` 和 `*.pfx` 都已在 `.gitignore` 里，证书私钥不要提交。

### 正式分发

自签名证书只在自己机器上有效。给别人用要么走 Microsoft Store（`--no-sign` 出包交给商店签名），
要么用 CA 签发的证书 / Azure Trusted Signing 签：

```powershell
winapp sign .\DesktopLayout-x64.msix .\release.pfx --timestamp <RFC3161时间戳服务器>
```