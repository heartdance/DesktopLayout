# 开发本应用

这是一个 **WPF** 应用，目标框架为 **.NET Framework 4.8**（`net48`），该框架随 Windows 10 / 11
系统自带。产物很小（几 MB）、免安装、不需要证书、也不需要额外运行库。界面是原生 WPF，
通过 `Theme/Fluent.xaml` 手工套用 Fluent 风格样式。

## 构建与运行

```powershell
dotnet build -c Release      # 产物在 bin\Release\net48\
dotnet run                   # 开发时直接编译并启动
```

只需要 .NET SDK（它自带 net48 引用程序集），NuGet 包还原过一次后就不再联网。

## 验证界面

改完后跑起来手动核对：备份当前布局、布局预览、设置弹窗、开机自启动这条主流程是否都正常。
桌面图标读写走的是原生 shell API，验证时留意实际桌面上的图标位置是否符合预期。

## net48 的坑

`net48` 比新 BCL 早，一些 API 用不了。下面这些已经处理过，加新代码时注意：

- `Math.Clamp` → 用 `MathX.Clamp`（`Polyfill.cs`，根命名空间下）。
- `ArgumentNullException.ThrowIfNull`、泛型 `Enum.IsDefined`、`Environment.ProcessPath` →
  不可用，改用显式 null 判断 / 非泛型重载 / `Process.MainModule`。
- `foreach` 里解构 `KeyValuePair` → 不支持，用 `.Key` / `.Value`。
- records、`required`、`init`、集合表达式（`[]`）→ 由 `PolySharp` 包提供，可正常使用。
- `System.Text.Json` → net48 不自带，已通过 NuGet 包引用。

## 其他

- 旧 WinUI 版本的打包、签名、MSIX 相关内容已全部移除；现在直接拷贝 `bin\Release\net48\` 目录分发，
  详见 `README.md`。
- `design/icons/build.ps1` 从矢量重新生成 `Assets/AppIcon.ico`，应用只嵌入这一个图标。
