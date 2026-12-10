# 应用图标

`Assets/` 下所有图标资源都由这里的脚本生成，不要手工改 PNG/ICO。

## 设计

主体是一个「便当格」布局图：左侧一个竖块，右侧两个叠放的方块，右下角那块用琥珀色
「浮」起来 —— 也就是一个图标正被放回它的格子。小尺寸下三个块依然能分开辨认，
大尺寸下留白和投影让它不至于显得呆板。

| 元素 | 值 |
|------|-----|
| 底板渐变 | `#31549B` → `#1B2E57` → `#0B1220`（135°，左上打光） |
| 主块 | 白色 94% |
| 次块 | 白色 55–80%（越小越亮，否则会和底板糊在一起） |
| 强调块 | `#FFD166` → `#F59300` |
| 圆角 | 底板 19%，块体按尺寸放大 |

三套几何，按目标像素挑选：

- `roomy` —— 64px 以上，留白宽松，强调块带投影
- `compact` —— 24–64px，图形放大、间距加宽、去掉投影
- `micro` —— 16–20px，间距约 1.2px 才不会被抗锯齿吃掉，同时关掉描边高光

## 资源对应关系

| 文件 | 像素 | 变体 |
|------|------|------|
| `Square44x44Logo.scale-200.png` | 88×88 | tile |
| `Square44x44Logo.targetsize-24_altform-unplated.png` | 24×24 | compact |
| `Square44x44Logo.targetsize-48_altform-lightunplated.png` | 48×48 | compact |
| `LockScreenLogo.scale-200.png` | 88×88 | tile |
| `Square150x150Logo.scale-200.png` | 300×300 | plate（满幅，圆角由系统遮罩） |
| `Wide310x150Logo.scale-200.png` | 620×300 | wide |
| `SplashScreen.scale-200.png` | 1240×600 | splash（透明底，居中磁贴） |
| `StoreLogo.png` | 50×50 | tile |
| `AppIcon.ico` | 16/20/24/32/40/48/64/256 | micro + compact + tile |

24/48 的 unplated 版本保留了自己的底板颜色而不是纯字形：浅色任务栏上白色字形会直接
看不见，自带底色的磁贴在任何主题下都成立。

## 重新生成

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File design\icons\build.ps1
```

改完 `build.ps1` 顶部的 `$Palette` / `$Marks` / `$Variants` 再跑一次即可；
`design/icons/preview.html` 会同时输出，用来核对各尺寸和明暗任务栏下的效果。

**整个流程完全离线**：不联网、不装包、不下载字体。依赖只有

1. Windows 自带的 PowerShell 5.1；
2. 本机已安装的 Chrome 或 Edge —— 用它做 SVG 光栅化（`--headless=new --screenshot`），
   找不到时设 `CHROME_PATH` 指向可执行文件。

浏览器一律带上 `--disable-background-networking` 等参数，断网也能出图。位图转 ICO、
读取 PNG 尺寸用的是 `System.Drawing`，不需要 Pillow / ImageMagick / Inkscape / Node。
`preview.html` 里的图片全部内联成 base64，没有 CDN 引用。

每个目标尺寸都是**从矢量直接渲染**到最终像素，不存在「先出 256 再缩放」的糊边。

## 文件

- `build.ps1` —— 设计参数 + 渲染流程（唯一需要改的文件）
- `make-ico.ps1` —— 把 PNG 打包成多尺寸 ICO，条目用经典 32 位 BGRA DIB
  （不是 PNG 压缩条目），这样 `<ApplicationIcon>` 嵌进 exe 后资源管理器也能正常显示
- `svg/` —— 各变体导出的 SVG，方便在编辑器/Figma 里看
- `preview.html` —— 生成物，尺寸对照表
