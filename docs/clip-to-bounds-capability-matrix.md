# `ClipToBounds` 的平台能力对比

`IView.ClipToBounds` 决定视图是否把内容裁剪到自己的边界内。类型是 `bool`，**默认 `true`**：超出边界的部分不显示。本文说明各平台的支持情况。

## 1. 它管什么，不管什么

子元素超出父容器时涉及三件互相独立的事，`ClipToBounds` 只管第一件：

1. **绘制**：超出边界的像素是否显示。
2. **命中测试**：超出的部分能否点到。框架保留各平台的原生行为。例如 iOS 的 `UIView` 看得见超出的部分但点不到，WinUI 的 `UIElement.Clip` 让被裁掉的区域不可命中。
3. **布局尺寸**：超出的内容不计入父容器的期望尺寸。例如 `Canvas` 没有设置尺寸时上报 `Size.Zero`，不按子视图的范围扩大。

所以子元素超出边界是正常情况，`ClipToBounds` 只决定是否显示超出的部分。

默认值选 `true`，是因为 `false` 不是每个平台都能做到：WinForms 的子控件是真正的窗口句柄，系统一定会把它裁到父窗口的客户区；GTK3 没有可用的关闭方法。`true` 能让所有平台的结果一致。

## 2. 面板

`Panel`、`Grid`、`Border` 使用同一个处理器 `PanelHandler`。

| 平台 | 原生控件 | `true` | `false` | 说明 |
| --- | --- | --- | --- | --- |
| WinForms | `Panel` | 系统已裁剪 | **没有效果** | Win32 把子窗口裁到父窗口的客户区 |
| Wasm | DOM `<div>` | `overflow: hidden` | `overflow: visible` | 内联样式 |
| Android | `FrameLayout` | `SetClipChildren(true)` | `SetClipChildren(false)` | 原生默认就是裁剪 |
| GTK3 | `Gtk.Layout` | 控件已裁剪 | **没有效果** | 见[下面的说明](#gtk3-为什么不能关闭) |
| GTK4 | `Gtk.Box` | `Overflow.Hidden` | `Overflow.Visible` | `Gtk.Widget.SetOverflow` |
| WinUI | `Canvas` | `Clip = RectangleGeometry` | `Clip = null` | `UIElement.Clip` 裁剪整棵子树。矩形不会跟随尺寸，处理器在尺寸变化时重新设置 |
| iOS | `UIView` | `ClipsToBounds = true` | `ClipsToBounds = false` | 对应 `layer.MasksToBounds` |
| macOS | `NSView` | `ClipsToBounds = true` | `ClipsToBounds = false` | 原生默认值取决于链接的 SDK 版本，处理器总是明确设置 |
| HarmonyOS | ArkUI 节点 | 裁剪 | 不裁剪 | 节点的裁剪属性 |

`Canvas` 的结果与面板相同。GTK3 的 `Canvas` 由 `CanvasHandler` 处理，`true` 和 `false` 都没有额外操作；GTK4 的由 `CanvasPanelHandler` 处理，使用 `SetOverflow`；其他平台使用 `PanelHandler`。

### GTK3 为什么不能关闭

扩展 GTK3 处理器时不要尝试下面两种做法：

- 用 `SetClip` 把裁剪区声明为自己与子元素的并集：父控件的裁剪区变大，但子控件不再绘制。
- 自己写容器并只设置 `HasWindow = true`：必须重写 `OnRealize` 创建 `GdkWindow`，否则 `gtk_widget_real_realize` 断言失败，进程会中止。

## 3. `ScrollViewer`

有些平台的滚动本身就依赖裁剪，关闭裁剪等于不再滚动，所以 `false` 没有效果。

| 平台 | 原生控件 | `true` | `false` | 说明 |
| --- | --- | --- | --- | --- |
| WinForms | 开启 `AutoScroll` 的 `Panel` | 已裁剪 | **没有效果** | 与面板相同 |
| GTK3 | `Gtk.ScrolledWindow` | 已裁剪 | **没有效果** | 与面板相同 |
| Wasm | `<div>` | 已裁剪 | **没有效果** | `overflow` 同时控制滚动和滚动条，改成 `visible` 会使滚动失效 |
| WinUI | `ScrollViewer` | 已裁剪 | **没有效果** | 模板中的 `ScrollContentPresenter` 总是裁剪内容 |
| GTK4 | `Gtk.ScrolledWindow` | `Overflow.Hidden` | `Overflow.Visible` | 裁剪与滚动互相独立 |
| iOS | `UIScrollView` | `ClipsToBounds = true` | `ClipsToBounds = false` | 滚动由 `ContentOffset` 控制 |
| macOS | `NSScrollView` | `ClipsToBounds = true` | `ClipsToBounds = false` | 只设置 `NSScrollView` 自己。AppKit 通常由内部的 `NSClipView` 裁剪内容，所以 `false` 可能看不到效果 |
| Android | `NestedScrollView` | `SetClipChildren(true)` | `SetClipChildren(false)` | 滚动由 `ScrollY` 控制 |
| HarmonyOS | ArkUI 滚动节点 | 裁剪 | 不裁剪 | 节点的裁剪属性 |

## 4. `Window` 和叶子控件

`Window` 的 `ClipToBounds` 在所有平台上都没有效果。窗口内容由系统限制在窗口内，不能画到窗口外。在 Wasm 上，内容超出整页容器时只会撑长页面。

按钮、文本等没有子视图的控件不处理这个属性。HarmonyOS 是例外：`Button`、`TextBlock`、`TextBox`、`Image` 和 `NativeViewHost` 也会把它写到 ArkUI 节点。

## 5. 需要画到边界外时

- 弹出层不受 `ClipToBounds` 影响。`IPopup` 不在视觉树中，使用平台自己的弹出层，父容器裁剪不到它。见[弹出层的平台能力对比](popup-capability-matrix.md)。
- 阴影和超出边界的装饰用自绘内容实现，不要依赖 `ClipToBounds = false`，因为 WinForms 和 GTK3 做不到。

## 6. 编写处理器

处理器实现 `IClipBoundsSetter.SetClipToBounds(bool)` 就能收到这个属性。映射注册在所有处理器共用的 `ViewHandler.ViewMapper` 中，不用重复注册。

- 没有实现这个接口的处理器会被跳过，不报错。
- 默认值是 `true`，所以处理器连接时一定会先收到一次 `true`。
- 平台做不到时不要抛出异常，保留空实现并写明原因。
- 值没有变化时不要重复写原生属性。
- 断开连接时清除保存的状态，因为处理器会被复用。

自绘内容用 `IDrawingContext.ClipRectangle` 裁剪。原生控件和自绘内容要使用同一个矩形，也就是 `IView.LayoutRect`，否则两者的裁剪边界会错开。

检查 WinForms 子控件的实际裁剪区时，用 `GetClipBox`。`Graphics.VisibleClipBounds` 不反映父窗口的裁剪。
