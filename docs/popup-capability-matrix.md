# 弹出层的平台能力对比

弹出层是显示在某个控件旁边的临时内容，例如下拉菜单、提示和浮出面板。它不参与窗口布局，也不算应用窗口，所以不影响“最后一个窗口关闭后退出”的判断。

框架有两类弹出层：

| 类型 | 内容 | 显示方式 |
| --- | --- | --- |
| `Popup`（`IPopup`） | 原生控件 | 总是使用平台的原生弹出层 |
| `DrawingPopup`、`DrawingFlyout`、菜单和选择器的下拉部分 | 自绘控件 | 默认画在当前场景中（`Scene`），可以改用原生弹出层（`Native`） |

第 1 节说明自绘弹出层，其他各节说明原生 `Popup`。

## 1. 自绘弹出层

`PresentationMode="Native"` 让一个 `DrawingPopup` 或 `DrawingFlyout` 使用平台的原生弹出层，这样内容可以超出窗口（平台允许时）。`DrawingElement.PopupPresentationMode` 是可继承的属性，可以通过绑定或样式统一设置菜单、选择器和自动完成。默认值是 `Scene`。

`DrawingPopup.IsEnableTransparent` 决定原生弹出层的背景是否透明，默认 `true`，可以绑定或在样式中设置。它让圆角外侧和箭头周围不出现平台的矩形底色，对 `Scene` 模式没有影响。

| 平台 | `Native` 模式使用的原生窗口或控件 |
| --- | --- |
| WinForms | 无边框窗口，支持逐像素透明 |
| macOS | `NSPanel` |
| WinUI、GTK3、GTK4、Android、iOS、Wasm、HarmonyOS | 与原生 `Popup` 相同，见第 2 节 |

WinUI 应用的接入条件见 [WinUI 弹出层的运行条件](winui-popup-runtime.md)。

## 2. 原生弹出层

| 平台 | 原生控件 | 能否超出窗口 |
| --- | --- | --- |
| WinUI | `Microsoft.UI.Xaml.Controls.Primitives.Popup` | 能，显示在独立的系统窗口中 |
| WinForms | `ToolStripDropDown` | 能 |
| GTK3、GTK4 | `Gtk.Popover` | 取决于 GTK 和窗口管理器 |
| macOS | `NSPopover` | 能 |
| iOS | `UIPopoverPresentationController` | 由系统决定 |
| Android | `PopupWindow` | 能，位置限制在屏幕的可见区域内 |
| Wasm | 绝对定位的 `<div>` | 不能，位置限制在浏览器的可见区域内 |
| HarmonyOS | 窗口内容最上层的 ArkUI 节点 | 不能 |

### 打开的条件

**`PlacementTarget` 必须是已经显示在窗口中的控件**。平台从它取得所属的窗口和位置。没有设置或还没有显示时，弹出层不会打开，也不报错。HarmonyOS 是例外：没有设置 `PlacementTarget` 时显示在当前窗口的中间。

除 HarmonyOS 外，这种情况下 `IsOpen` 仍可能变成 `true`，后面再调用 `Open()` 就没有反应。所以请先确认目标控件已经显示，再调用 `Open()`。

`IsPopupSupported()` 返回当前平台是否支持弹出层。

## 3. 属性支持

| 成员 | 支持情况 |
| --- | --- |
| `Child` | 所有平台 |
| `PlacementTarget` | 所有平台 |
| `Placement` | `Bottom`（默认）、`Top`、`Left`、`Right` 在所有平台上可用。`Relative` 和 `Center` 见下文。`Pointer` 只用于自绘弹出层 |
| `HorizontalOffset`、`VerticalOffset` | 所有平台。GTK3、iOS 和 macOS 通过移动定位矩形实现 |
| `StaysOpen` | 所有平台。`false`（默认）时，点击外部会关闭弹出层 |
| `HasArrow` | 只有 GTK4 和 iOS |
| `FlipOnOverflow` | 只有 Wasm、Android 和 HarmonyOS |
| `IsOpen` | 所有平台。`Close()` 只向平台发出请求，平台确认关闭后才变为 `false` 并触发 `Closed` |

### `Center` 和 `Relative`

Wasm 和 HarmonyOS 支持这两个值。其他平台使用最接近的位置：WinUI 的 `Center` 由系统自动选择位置，其余情况都显示在下方。

### `HasArrow`

- WinUI、WinForms、Wasm、Android 和 HarmonyOS 的原生弹出层没有箭头。需要时在内容中自己绘制。
- macOS 总是显示箭头，GTK3 的箭头由主题决定，两者都不能关闭。
- iOS 通过不指定箭头方向来隐藏箭头。Apple 没有保证这种用法的结果。

### `FlipOnOverflow`

默认 `true`：空间不足时，弹出层翻到目标控件的另一侧。

- Wasm、Android 和 HarmonyOS 由框架计算位置。设为 `false` 时不翻转，只移动到可见区域内。
- 其他平台由系统决定是否翻转，设为 `false` 没有效果。

## 4. 背景

原生弹出层自己不画背景，所以 `Popup.Background` 由**内容的根控件**显示，效果与 `IWindow.Background` 相同。

- `Popup.Background` 和内容根控件的 `Background` 写到同一个地方，后设置的覆盖先设置的。只使用其中一个。
- 内容根控件要支持背景，例如 `Panel`、`Grid`、`Border`、`ScrollViewer` 或 `Button`。不支持时没有效果，也不报错。
- iOS 上没有设置 `Popup.Background` 时，使用内容根控件自己的背景。

### 半透明背景

内容根控件使用半透明颜色时，能不能看到后面的内容，取决于弹出层自己的表面：

| 平台 | 弹出层自己的表面 |
| --- | --- |
| Wasm、HarmonyOS | 透明 |
| Android | 透明。框架把 `PopupWindow` 的背景设为透明，以便点击外部时关闭，所以也没有主题的阴影和圆角 |
| GTK3、GTK4 | `Popup.Background` 是半透明颜色、渐变或图片时自动变为透明，否则使用主题背景 |
| WinForms | 不透明。可以用 `PopupExtensions.SetTransparencyKey` 指定透明色 |
| WinUI | 不透明，见下文 |
| iOS、macOS | 不透明，由系统绘制 |

WinForms 的 `SetTransparencyKey` 有以下限制：内容中与透明色相同的像素也会变透明，并且点击会穿过透明部分；文字和圆角边缘会残留透明色；系统阴影会被关闭。它只用于原生 `Popup`，自绘弹出层使用逐像素透明。

WinUI 的弹出层要能超出窗口，所以框架设置 `ShouldConstrainToRootBounds = false`，它因此显示在独立的顶层窗口中，而 WinUI 3 的顶层窗口不支持逐像素透明。这样做还有两个影响：

- 系统为阴影留出的区域会挡住后面内容的点击。
- 该属性以 `false` 显示过之后，不能再改回 `true`。

## 5. 背景材质

`Popup.SetBackdrop(WindowBackdropKind)` 在内容下面铺一层系统材质。只有 WinUI 支持，并且需要 Windows 11（内部版本 22000 或更高）。`Popup.IsBackdropSupported` 返回平台是否提供这个功能。不支持时调用没有效果，也不报错。

| 值 | WinUI 的材质 |
| --- | --- |
| `Mica` | `MicaBackdrop`，`MicaKind.Base` |
| `MicaAlt` | `MicaBackdrop`，`MicaKind.BaseAlt` |
| `Acrylic`、`AcrylicThin` | `DesktopAcrylicBackdrop` |
| `None`、`Solid`、`Transparent` | 移除材质。纯色背景请使用 `Popup.Background` |

材质在内容**下面**。内容的背景不透明时看不到材质，所以要把内容背景设为透明或半透明。

其他平台可以实现 `IPopupBackdropSetter` 提供材质。

## 6. 边框和圆角

GTK3 和 GTK4 的主题会给弹出层画一圈边框。`Popup.SetBorderVisible(false)` 去掉这圈边框，只留下内容自己的边框。`Popup.IsBorderToggleSupported` 返回是否支持，其他平台都返回 `false`。

`Popup` 没有圆角属性。给内容根控件使用 `Border.CornerRadius`，所有平台都支持。没有提供单独的属性，是因为 GTK、macOS 和 iOS 的弹出层自带圆角和箭头，修改半径会破坏箭头形状；Windows 11 也会自动给顶层窗口加圆角。

在 WinUI 上，内容圆角的外侧露出的是弹出层自己的窗口表面，不是后面的内容。圆角最好只由一层提供。

`ClipToBounds` 不影响弹出层，见 [`ClipToBounds` 的平台能力对比](clip-to-bounds-capability-matrix.md#5-需要画到边界外时)。

## 7. 编写平台处理器

- 打开前先从 `PlacementTarget` 取得平台需要的对象，取不到就不打开：WinUI 是 `XamlRoot`，iOS 是用来呈现的视图控制器，Android 是窗口令牌，其他平台是目标控件或它的位置。
- iOS 的关闭有动画。动画结束前 `IsOpen` 仍是 `true`，这时调用 `Open` 不起作用；要马上再打开，在 `Closed` 事件里调用 `Open`。
- **WinUI 必须设置 `Popup.XamlRoot`**，即使已经设置了 `PlacementTarget`。没有设置时，带内容的弹出层会抛出 `COMException`（`0x8000FFFF`）。异常的 `Message` 可能是空的，记录日志时要写出 `HResult`。`0x8001010E` 表示在错误的线程上访问了界面对象。
- 实现 `IBackgroundSetter`，把背景转交给内容根控件的处理器，不要自己再转换一次画刷。`Background` 可能比 `Child` 先设置，所以设置 `Child` 后要再转交一次。
- 平台关闭弹出层时必须调用 `IPopup.OnClosed`，点击外部关闭时也一样。否则 `IsOpen` 一直是 `true`，弹出层不能再打开。
- 平台做不到的功能不要抛出异常。

## 8. 分析打开弹出层的耗时

用 `RenderPerformanceDiagnostics.Subscribe` 接收耗时样本。没有订阅时不计时。

```csharp
var samples = new List<RenderPerformanceSample>();
using var subscription = RenderPerformanceDiagnostics.Subscribe(sample =>
    samples.Add(sample)); // 回调中只保存数据，不要逐条写日志
```

| 阶段 | 内容 |
| --- | --- |
| `Scene.Input.PointerPressed`、`Scene.Input.PointerReleased` | 处理按下和释放，不包含系统消息排队的时间 |
| `Popup.Open` | 一次实际打开，包含 `Opened` 的回调 |
| `Popup.Attach`、`Popup.Layout` | 挂载内容和计算布局 |
| `Scene.Prepare.Branch` | 重新查找一个场景分支中需要准备的元素 |
| `Text.Layout.Natural`、`Text.Layout.Bounded` | 文本布局 |
| `Wasm.Surface.FrameCallback` | Wasm 的一次帧回调，包含提交绘制命令 |

Wasm 首次排版文本的时间可以进一步细分：

| 阶段 | 内容 |
| --- | --- |
| `Wasm.Text.CacheHitLease` | 命中缓存后取得布局 |
| `Wasm.Text.CacheMiss` | 未命中缓存的全部工作，**包含下面各项，不要与它们相加** |
| `Wasm.Text.Bidi` | 双向文本分析 |
| `Wasm.Text.InteropCreate` | JavaScript 调用和浏览器或 CanvasKit 排版 |
| `Wasm.Text.MetricsRead`、`Wasm.Text.MetricsParse` | 读取和解析文字尺寸 |
| `Wasm.Text.CachePublish` | 写入缓存 |

读取样本时注意：

- `StartTimestamp` 和 `EndTimestamp` 的差除以 `Stopwatch.Frequency` 得到秒数。样本在阶段结束时才发出，所以要按时间戳排序，不能按收到的顺序判断先后。
- 外层阶段包含内层阶段，不能把所有耗时相加。
- 样本之间没有因果标识。多个弹出层同时活动时，不能只凭相邻的样本判断对应关系。
- 提交完成不表示画面已经显示。
