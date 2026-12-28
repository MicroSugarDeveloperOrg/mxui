# 标题栏的平台能力对比

本文说明窗口标题栏的属性，以及各平台的支持情况。完整用法和示例见[桌面挂件与异形窗口](desktop-widgets.md)。

## 1. 属性和控件

| 成员 | 说明 |
| --- | --- |
| `Window.TitleBarContent` | 自定义标题栏的内容，可以是原生控件或自绘内容。`null` 表示使用系统标题栏 |
| `TitleBarVisibility` | 标题栏是否显示：`Default`、`Visible`、`Hidden` |
| `RequestedTitleBarHeight` | 希望的标题栏高度（DIP）。0 表示使用平台的自然高度 |
| `TitleBarHeight`、`TitleBarLayout` | 由平台写入的实际高度、内容区、系统按钮占用的区域和按钮能力。应用只读取 |
| `CaptionButtonMode` | `Native`（默认）使用系统按钮，`Drawing` 使用自绘按钮。只有设置了 `TitleBarContent` 时 `Drawing` 才生效 |
| `DrawingWindowCaptionButtons` | 自绘的最小化、最大化/还原和关闭按钮。提供命令和可绑定的状态，外观由 `ControlTheme` 决定 |
| `VisibleCaptionButtons`、`EnabledCaptionButtons` | 显示和启用哪些按钮，仍受 `ControlBox`、`ResizeMode` 等属性限制 |
| `CaptionButtonsArea`、`CaptionButtonsMargin` | macOS 系统按钮的位置和边距，不影响自绘按钮 |
| `TitleBarLayoutMode` | `Separate`（默认）时正文在标题栏下方，`Overlay` 时正文延伸到标题栏后面 |
| `IsFullScreen` | 请求全屏或退出全屏，与 `WindowState` 无关。全屏时不显示自定义标题栏 |
| `FullScreenStatus`、`FullScreenStatusChanged` | 全屏的实际状态、过渡过程和失败信息 |
| `DrawingWindow.ChromeRole`、`DrawingWindow.CaptionButton` | 标记自绘内容中用于拖动、缩放和系统按钮的区域 |

坐标和尺寸都是 DIP。标题栏内容与普通内容一样挂载和释放，应用不用手动刷新或清理。

自绘按钮使用 `DrawingButton` 的键盘、焦点和无障碍行为，可以替换整套模板或样式。

## 2. 桌面平台

| 能力 | WinForms | WinUI | GTK3 | GTK4 | macOS |
| --- | --- | --- | --- | --- | --- |
| 自定义标题栏内容 | 支持 | 支持 | 支持 | 支持 | 支持 |
| 切换系统按钮和自绘按钮 | 支持 | 支持 | 支持 | 支持 | 支持 |
| 自定义系统按钮的位置和边距 | 不支持 | 不支持 | 不支持 | 不支持 | 支持 |
| 单独隐藏系统按钮 | 支持 | 不能单独隐藏关闭按钮 | 支持 | 支持 | 支持 |
| `Overlay` 布局 | 支持 | 支持 | 支持 | 支持 | 支持 |
| 全屏 | 支持 | 支持 | 由窗口管理器决定 | 由合成器决定 | 支持，有过渡过程 |
| Windows 11 贴靠布局（Snap） | 支持 | 支持 | 不适用 | 不适用 | 不适用 |
| 拖动、缩放、双击和窗口菜单 | 支持 | 支持 | 支持 | 支持 | 支持 |

- 按钮是否可用还取决于窗口的当前状态。
- GTK 的结果取决于显示服务器和窗口管理器。
- 系统可能拒绝全屏请求。
- `Overlay` 只决定布局，不保证原生控件能以任意透明度叠放。

## 3. 移动端和浏览器

Android、iOS 和 Wasm 支持 `TitleBarContent` 和 `Overlay` 布局：标题栏显示在应用内容的上方。没有设置内容时默认不显示；把 `TitleBarVisibility` 设为 `Visible` 会显示窗口标题。它没有系统按钮，也没有拖动、缩放和桌面全屏能力，并且不会隐藏手机状态栏或浏览器工具栏。

HarmonyOS 不支持自定义标题栏，支持全屏。

## 4. 查询能力和错误编号

`window.GetWindowCapabilities()` 返回平台自己的能力。要同时考虑所选的绘制后端和当前窗口配置，使用：

```csharp
var report = RenderApplication.For(application).GetWindowCapabilities(window);
```

报告中的 `RequiresConfiguration` 表示要先修改窗口配置才能使用。

| 编号 | 含义 |
| --- | --- |
| `MXUIWIN010` | 平台不支持全屏 |
| `MXUIWIN011` | 平台不支持 `Overlay` 布局 |
| `MXUIWIN012` | 全屏请求被拒绝、出错或超时。`IsFullScreen` 会恢复为实际状态，可以再次请求 |
| `MXUIWIN013` | GTK 窗口显示后才第一次设置自定义标题栏 |

其他编号见[桌面挂件与异形窗口](desktop-widgets.md)。

## 5. 平台说明

### GTK

**第一次设置 `TitleBarContent` 必须在窗口显示之前**。窗口已经创建原生表面、又从未设置过自定义标题栏时，设置会抛出带 `MXUIWIN013` 的 `NotSupportedException`，隐藏后再显示也不能解除。这时 `CustomTitleBarInstallationBlocked` 为 `true`。新建的窗口不受影响。

设置过自定义标题栏的窗口可以随时更换或清空内容，也可以切换 `Separate` 和 `Overlay`。清空后显示系统样式的标题和按钮，但仍由应用绘制（CSD），不会改回由窗口管理器绘制（SSD）。

### 系统标题栏的明暗主题

- **WinUI**：用 `AppWindowTitleBar.PreferredTheme` 跟随 `RequestedThemeVariant`。应用自己设置的标题栏颜色会保留。
- **Windows 上的 GTK3 和 GTK4**：同步窗口非客户区的主题，重新显示窗口时再次应用。
- **Linux 上的 GTK**：由 GTK 或窗口管理器决定。

### macOS 的输入区域

`InputRegion` 只对鼠标有效。框架根据鼠标位置切换整个窗口的 `IgnoresMouseEvents`，没有向系统提交独立的区域，所以 `AtomicInputRegion` 和 `TouchPenInputRegion` 不受支持。已经开始的鼠标操作在区域改变后会继续完成，窗口失去激活或隐藏时取消。

### WinForms

使用软件绘制的透明窗口也支持独立的输入区域。

## 6. 绘制失败后的恢复

五个桌面平台都支持恢复透明窗口的绘制。标题栏和正文一起恢复，不会只恢复其中一个：

```csharp
var recovery = RenderApplication.For(application).GetWindowRecovery(window);
var retry = recovery.RetryCommand; // 只有状态为 Faulted 时可执行，每次只尝试一次
```

恢复时先释放旧的绘制目标，再重建资源和窗口呈现，并重新应用形状、输入区域和标题栏布局，最后等待新的一帧。窗口中的 `DrawingContentView.RetryRendering()` 执行相同的过程。

- WinForms 自己创建的 D3D11 设备在同一适配器上重建，WGL、GTK GL 和 Metal 重建各自的资源。
- 从外部借用的设备、GTK 上下文和 XAML Compositor 由原来的所有者负责。它们不可用时恢复失败。
- 框架不会自动更换后端，也不会改为软件绘制。
- 恢复不会增加窗口原来没有的能力。

| 编号 | 失败的阶段 |
| --- | --- |
| `MXUIREC001` | 绘制一帧 |
| `MXUIREC002` | 重建资源 |
| `MXUIREC003` | 重建窗口呈现 |
| `MXUIREC004` | 恢复后的第一帧 |
| `MXUIREC005` | 原生窗口提交 |
