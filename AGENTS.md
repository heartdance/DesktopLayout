# 开发说明

WPF 应用，目标框架 .NET Framework 4.8（`net48`），Win10/11 自带。无第三方控件库，Fluent 风格全部手写。面向用户的功能与发布见 `README.md`。

## 构建

```powershell
dotnet build -c Release   # 产物 bin\Release\net48\
dotnet run                # 开发调试；勿用 bin\Debug 的 exe 发布
```

仅需 .NET SDK（自带 net48 参考程序集）；NuGet 还原过一次后离线可用。

## 版本号

单一来源：`DesktopLayout.csproj` 的 `<Version>`，编入 `InformationalVersion`，「关于」页（`Controls/SettingsView.xaml.cs`）运行时读取。发版只改这一处。

## 样式与本地化架构

- `Theme/Fluent.xaml`：控件样式，颜色一律 `DynamicResource`。
- `Theme/Palette.{Light,Dark}.xaml` + `Services/ThemeService.cs`：两套调色板字典，切换时替换 `Application.Resources` 中合并的那一套，全 UI 即时重绘、无需重启。`System` 读注册表 `...\Themes\Personalize\AppsUseLightTheme` 并监听 `SystemEvents.UserPreferenceChanged`。标题栏用 `DwmSetWindowAttribute` 单独着色，窗口构造时 `ThemeService.AttachWindow`。
- `Theme/Strings.{zh,en}.xaml` + `Services/Loc.cs`：同机制的语言热切换。XAML 用 `{DynamicResource}`；代码/工作线程须走 `Loc.Get` 的不可变快照（恢复在非 UI 线程，直读 `Application.Resources` 不安全）。英文字典叠于中文之上，缺 key 回退中文。

## 验证

跑起来核对主流程：备份、预览、设置（含主题/语言即时生效、自启动）、恢复。桌面图标读写走原生 shell API，须核对实际图标位置。

## net48 注意

较新 BCL API 在 net48 缺失，已处理项：

- `Math.Clamp` → `MathX.Clamp`（`Polyfill.cs`，根命名空间）。
- `ArgumentNullException.ThrowIfNull` / 泛型 `Enum.IsDefined` / `Environment.ProcessPath` → 用显式判空 / 非泛型重载 / `Process.MainModule`。
- `foreach` 解构 `KeyValuePair` → 用 `.Key` / `.Value`。
- records / `required` / `init` / 集合表达式 `[]` → 由 `PolySharp` 提供，可用。
- `System.Text.Json` → NuGet 引入，发布随传递 dll 一起。
- `dynamic`（WScript.Shell 建快捷方式）→ 需引用 `Microsoft.CSharp`。

## 其他

- `design/icons/build.ps1` 从矢量重生成唯一嵌入图标 `Assets/AppIcon.ico`。
