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

本应用是 **WPF + .NET Framework 4.8**。4.8 在 Windows 10 / 11 上是系统自带的，
所以产物**不需要证书、不需要再装任何运行库**。发布分两种形态：

- **免安装版**：zip 打包 `bin\Release\net48\` 整个目录，解压双击 `DesktopLayout.exe` 即用
- **安装版**：Inno Setup 打成单个 `setup.exe`，带卸载器和快捷方式

构建只需要 .NET SDK（`dotnet --version`，SDK 11 即可，它带 net48 引用程序集）。

### 构建

```powershell
dotnet build .\DesktopLayout.csproj -c Release
```

产物在 `bin\Release\net48\`，整个目录约 **2 MB**：

- `DesktopLayout.exe`（约 720 KB，主程序）
- `System.Text.Json.dll` 等几个 NuGet 依赖的托管 dll（net48 不自带 System.Text.Json，
  其余 `System.Buffers`/`System.Memory`/`System.ValueTuple` 等是它的传递依赖）

exe 和这些 dll 必须放在一起。已在 Windows 11 实测：
桌面图标读取、备份/恢复、布局预览、设置、开机自启动全部正常。

### 免安装版

把 `bin\Release\net48\` 压成 zip 即可发布：

```powershell
Compress-Archive -Path .\bin\Release\net48\* -DestinationPath .\bin\DesktopLayout-portable.zip
```

### 安装版（Inno Setup）

脚本在 `installer\DesktopLayout.iss`，先装 Inno Setup 6（`winget install JRSoftware.InnoSetup`），再：

```powershell
# winget 装的是当前用户目录，官方安装包装在 Program Files (x86)，按实际位置调
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" .\installer\DesktopLayout.iss
```

产物是 `bin\Installer\DesktopLayout-Setup-<版本>.exe`（约 2.7 MB）。向导界面是简体中文
（需要把 `ChineseSimplified.isl` 放到 Inno 安装目录的 `Languages\` 下，官方安装包不带，脚本注释里有下载链接）。
用户可以在向导里选「为当前用户安装」或「为所有用户安装」，前者**不需要管理员权限**——
应用的数据都在 `%LOCALAPPDATA%`，per-user 安装完全够用。

为什么用 exe（Inno Setup）而不是 MSI：MSI 的优势在企业域策略批量部署，
对这个 2 MB 的单机小工具来说 WiX 的学习和维护成本不值当；Inno 几十行脚本就有
中文向导、卸载器、开始菜单/桌面快捷方式和「安装完直接运行」。MSIX 已从本项目移除，不再走那条路。

### 想要更小的产物

- 体积几乎全在 `System.Text.Json.dll`（约 640 KB）。换 `Newtonsoft.Json` 或直接手写序列化能省掉它，
  但对一个 2 MB 的工具意义不大。
- 想要真·单文件 exe，可用 Costura.Fody 把这些 dll 嵌进 exe，或 `ILMerge`/`ILRepack` 合并。
  当前没做，因为目录已经很小，单文件反而拖慢启动。

### 开机自启动

`Services/AutoStartManager.cs` 在「启动」文件夹放一个指向 exe 自身路径（`Process.MainModule.FileName`）
的快捷方式。**exe 目录一旦移动，快捷方式就指向旧路径失效**，需要重新打开设置里的自启动开关刷新。

### 常见坑

- net48 缺一些新 BCL API，已用 `PolySharp`（records / `required` / 集合表达式等语言特性）
  和根命名空间下的 `MathX`（`Math.Clamp` 的等价实现）补齐；`Enum.IsDefined` 用非泛型重载。
- `dotnet run` 用于开发调试，别拿 `bin\Debug` 里的 exe 当发布产物。