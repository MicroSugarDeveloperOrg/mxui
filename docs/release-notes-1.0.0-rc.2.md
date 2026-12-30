# Mxui 1.0.0-rc.2 发布说明

2026-12-29 发布。1.0 的第二个候选版，以修问题为主。从 rc.1 升级只要改版本号，不需要改代码。**扩展包从这一版起与基座用同一个版本号。**

## 版本

| 包 | 版本 |
|---|---|
| 基座的包，包括 `Mxui.Sdk`、模板和样式编译器 | `1.0.0-rc.2` |
| 鸿蒙的包 `Mxui.HarmonyOS…`，包括扩展里的 | `0.1.0-preview.10`，接口仍可能变化 |
| 扩展包（Skia、Vulkan、媒体、截图、打印等） | `1.0.0-rc.2`，原来是 `0.1.0-preview.9`。接口在 `1.0.0` 之前仍可能调整 |

从 rc.1 升级时，把 `Mxui.Sdk`、`MxuiVersion` 和扩展包的版本都改成 `1.0.0-rc.2`。以前写过 `MxuiExtensionsVersion` 的应用，删掉它或改成 `1.0.0-rc.2`。

## 修复

- **很大的面板加 `BoxShadow` 时整帧画不出来**：4K 屏上铺满窗口的面板，以及没有挂载的离屏渲染会碰到。现在外观不变，生成也更快；内存实在不够时只少一层阴影，不影响其他内容。
- **WinUI 上没有指定大小的原生 `Button` 启动时不显示**，要改变一次窗口大小才出现。
- **WinUI 的 Skia GPU 绘制在滚动时内存大幅增加**，已修；滚动时每帧的绘制时间约减少四成。
- **macOS 应用在后台启动、窗口从没有被点过时不能退出**，会挡住注销和关机。这是 rc.1 新带来的，已修。
- **WinUI 自绘输入框的中文候选栏偏离光标**，已修。
- **安卓自绘输入框里切换输入法后，输入的文字没有进去**，要换一个输入框再回来才恢复，已修。
- **自绘软键盘**：按键盘自身的宽度排列，窄键盘的文字看得见，宽键盘的按键占满；停靠在底部时四角不再露出背景。
- **苹果平台的 Home、End** 可以移动到行首、行尾，⌘+Home、⌘+End 到开头、结尾，加 Shift 时扩选。

### 扩展包

- **macOS、iOS 开始截图或录屏时应用崩溃**（`Mxui.macOS.Capture`、`Mxui.iOS.Capture`），以及录屏录几帧后画面停住，已修；macOS 用真实屏幕录过。
- **安卓播放视频时切换 `MediaView` 和 `DrawingMediaView`，应用崩溃**（`Mxui.Android.Media`），已修；安卓截图和录屏停止时的同类问题一并修好。
- **安卓上用软件绘制播放 `DrawingMediaView` 很卡**，约 2 秒才动一帧，已修；`MediaView` 和 GPU 绘制没有这个问题。
- **安卓录屏**：屏幕超出编码器支持的大小时，改为换编码器或等比缩小，不再报错；录选区时最后一帧不再变形。
- **安卓播放被系统禁止的 `http://` 地址**：立刻说明原因，不再等约 30 秒。
- **Windows 连续截图**不再每次重建设备。取 PNG 约快 16%；改用下面的像素接口，一次从约 110 毫秒降到约 40 毫秒。

## 新增

- **PNG 压缩级别可以选**：`DrawingImageEncodeOptions.PngCompression`，默认不变。实时截图可以设为 `Fastest`，1280×800 的图从 10 毫秒降到 3 毫秒，文件增大约五成。
- **截图可以直接取得 RGBA 像素**，不经过 PNG：来源支持时可以转成 `ICapturePixelSource`（扩展包）。
- **应用内的对话框可以拖动**：`DrawingOverlayPopup.CanMove` 设为 `true` 后可以按住标题移动，默认关闭。自定义模板用 `IsMoveHandle` 指定可以按住的部分。见[弹层与交互](drawing-overlays-and-interaction.md)。

## 已知限制

除上面已修复的，与 [1.0.0-rc.1](release-notes-1.0.0-rc.1.md) 相同。

- **WinForms 播放视频**：引用 `Mxui.WinForms.Media` 时，应用的目标框架要写成 `net10.0-windows10.0.19041.0`，否则报 NU1202。
- **绑定到只有 `init` 的属性（例如 `record` 的成员）**：`DrawingDataGridTextColumn` 和 `DrawingTextBox.Text` 这类默认双向的绑定会编译失败（CS8852）。写成 `{Binding Name, Mode=OneWay}` 即可；1.0.0-rc.3 修复。
- Linux 的视频（GTK 3、GTK 4）只用软件绘制验证过，GPU 绘制没有验证过；浏览器的视频只在 Chromium 上验证过。
- 安卓的截图、录屏和视频，iOS 的视频，只在模拟器上验证过。macOS 录屏时的麦克风没有验证过。
- **下面的扩展包能编译，但从来没有在目标系统上真正运行过，可能不能用**，用之前请先自己试，有问题欢迎开 issue：
  - iOS 的截图和录屏：`Mxui.iOS.Capture`。开始时的崩溃已修，但模拟器不提供画面，还没有在实体设备上录过。
  - Linux 的截图和录屏：`Mxui.Linux.Capture`、`Mxui.GTK.Capture`、`Mxui.GTK4.Capture`。
  - FFmpeg 解码：`Mxui.Android.Media.FFmpeg`、`Mxui.Linux.Media.FFmpeg`、`Mxui.Apple.Media.FFmpeg`；Windows 的 `Mxui.Media.FFmpeg` 只验证过能建立会话。
  - 打印：`Mxui.Portal.Printing`；`Mxui.Cups.Printing` 只在 macOS 上用过，没有在 Linux 上用过；`Mxui.HarmonyOS.Printing` 只打开过面板，没有打印出文件。
  - 公式排版在 win-arm64、linux-x64、android-x64、android-arm 上的原生库（`Mxui.DrawingDocuments.RaTeX.Runtime.…`）。
