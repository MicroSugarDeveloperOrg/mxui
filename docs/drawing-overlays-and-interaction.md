# 抽屉、通知、消息框与按钮反馈

本文介绍三种场景内弹层 `DrawingDrawer`、`DrawingNotification`、`DrawingOverlayMessageBox`，以及 Ant Design 主题中按钮波纹和输入框光晕的行为。

控件位于 `DrawControls`，公共契约位于 `Core`，Ant Design 外观位于可选的 `DrawControls.Styles`。这些弹层只覆盖所在的 DrawingScene，不会创建原生窗口，也不会切换软件／GPU 后端。模态遮罩只阻断当前场景的输入，不能遮挡场景以外的原生控件。

## 三种弹层

| 控件 | 能力 |
| --- | --- |
| DrawingDrawer | 四个物理边缘、Extent、Title/TitleTemplate、Content/ContentTemplate、关闭按钮、可选模态遮罩、Esc、Tab 循环和焦点恢复 |
| DrawingNotification | 按位置定位，同位置多条堆叠，Information/Success/Warning/Error，Duration 自动关闭，悬停／焦点暂停，关闭按钮；不抢焦点、不阻止背景操作 |
| DrawingOverlayMessageBox | 场景内定位、ShowAsync、Ok/OkCancel/YesNo/YesNoCancel、只读 Result、模态输入阻断、Esc/关闭、Tab 循环与焦点恢复 |

示例入口为 gallery 的“反馈 / Drawer、Notification 与 Overlay MessageBox”。

```csharp
using var drawer = new DrawingDrawer { Title = "编辑", Content = editor, Edge = DrawerEdge.Right };
drawer.Show(openButton);
using var dialog = new DrawingOverlayMessageBox
{
    Title = "确认", Content = "继续？", Buttons = MessageBoxButtons.YesNoCancel
};
var result = await dialog.ShowAsync(openButton);
```

所有操作都要在场景的 UI 线程上进行。

### 尺寸与位置

- 使用 Ant Design 主题时，`DrawingOverlayMessageBox` 在空间足够时默认距视口顶部 100 DIP。需要垂直居中时，设置 `IsCentered = true`。
- 普通 `DrawingOverlayPopup` 在未指定尺寸的轴上按内容定尺寸，受最小尺寸、最大尺寸和视口限制，并保留 16 DIP 边距。内容过宽时按可用宽度重新折行，超高内容由模板的滚动区承载。已指定尺寸的轴保留原有约束和居中方式。
- `DrawingDrawer.CanResize` 默认 false，设为 true 后可以拖动内侧边缘调整 Extent，范围由 `MinExtent` 和 `MaxExtent` 限制。

### 所有权与关闭

- Content 和作为元素的 Title 由调用方持有。关闭或释放弹层都不会释放它们。
- 独立弹层打开期间借用触发控件的资源上下文，关闭时解除。调用方已经指定的逻辑归属不变。
- 消息框的按钮结果完成 Task。Esc、关闭按钮、场景拆卸和 Dispose 返回 None。
- 同一消息框已有进行中的 ShowAsync 时，拒绝重复打开。

## 通知的堆叠与计时

- `Duration` 为零表示手动关闭。鼠标悬停或焦点在通知内时暂停计时，开始关闭后停止计时。
- 最新的通知位于同一组的顶部，旧通知平滑移动到新位置，连续插入时从当前位置接续。
- 默认的字符串标题和正文会自动换行。自定义的 ContentTemplate／TitleTemplate 和借用的元素内容不受影响。
- Ant Design 主题的位置移动为 240 ms EaseOut，退出为 24 DIP、200 ms EaseOut 的平移淡出（时长来自 `overlay.motion-duration`），完成后其他通知回流。
- 不支持按 key 更新已有通知。需要按 key 更新时可以使用 [Message 全局提示](drawing-message.md)。

第三方模板可以用可选的 `IDrawingPopupPlacementObserver` 得到位置变化。

## 关闭动画

弹层关闭时先引发 `Closing`，再引发一次 `Closed`。主题可以在 `Closing` 回调中取得延迟，让弹层保留到动画结束：

- `Closing` 期间 `IsOpen=false`，`IsClosing=true`。弹层仍然显示并占据堆叠位置，但不接受输入。
- 在 `Closing` 回调内调用 `GetDeferral()`，完成后在 UI 线程 Dispose。最后一个延迟释放后才卸载。没有取得延迟时立即关闭。
- 关闭中再次 Show 会取消这次关闭，旧动画的完成不会移除新打开的弹层。
- `CloseImmediately`、场景关闭全部弹层、失焦和释放资源时不等待动画。

`AntDesignOverlayBorder` 负责 Ant Design 主题的动画，默认 200 ms，可以用 `MotionEnabled=false` 关闭。减少动态效果时不播放。应用本地设置的 RenderTransform 优先。

## 替换模板

模板部件为 `PART_CloseButton` 和 `PART_ContentPresenter`，消息框另外支持 `PART_OkButton`、`PART_CancelButton`、`PART_YesButton`、`PART_NoButton`。第三方主题可以替换整个模板、标题模板或内容模板，控件本体不绘制外观。

需要自定义视口浮层时，实现 `IDrawingViewportPopupPresentation`，它提供视口放置、模态和堆叠能力。

默认蒙版为 `#73000000`，可以用 `MaskBrush` 通过主题或本地值覆盖。

模板对象槽中的 TemplateBinding 只能用于模板自己持有的对象，不能绑定借用的外部对象。

## 按钮波纹与输入框光晕

参考 Ant Design 的 [Wave 实现](https://github.com/ant-design/ant-design/tree/master/components/_util/wave)及 [Input 设计令牌](https://ant.design/components/input/#design-token)：

- 按钮点击后，外轮廓在 0.4 秒内扩散至 6 DIP，透明度从 0.2 在 2 秒内衰减。它不是从点击点向内部扩散的 Material ripple。
- 输入框获得焦点时显示 2 DIP、透明度 0.1 的外侧光晕。
- 按钮的 text/link 类型及禁用状态不播放波纹。减少动态效果时关闭波纹。

`AntDesignInteractionBorder` 是对应的模板部件，提供 WaveEnabled、WaveBrush、HaloEnabled、HaloBrush。动画使用场景帧时钟和矢量路径，不使用模糊、私有计时器或 GPU 回读。

## 颜色写法

MXAML／XAML 中的颜色和 Brush 属性、资源、渐变色标、颜色动画及绑定回退值，统一使用 `#RGB`／`#ARGB`／`#RRGGBB`／`#AARRGGBB`，透明度在前。**CSS 使用标准写法，透明度在后。**

## 平台说明

- WinForms：切换明暗时，框架会刷新已打开窗口的原生主题和标题栏，并保留控件本地的 BackColor／ForeColor。嵌入的外部 HWND 不会刷新。切换时标准按钮可能重建 HWND，请不要长期保存按钮的旧句柄。系统行为参考 [Application.SetColorMode 官方说明](https://learn.microsoft.com/en-us/dotnet/api/system.windows.forms.application.setcolormode?view=windowsdesktop-10.0)。
- 弹层在自绘界面嵌入原生控件时的叠放规则，见 [DrawingNativeViewHost](drawing-native-control-host-design.md#弹层)。

## 修改平台桥时的注意事项

- 局部原生绘制到达时，**不要清除尚未完成的整幅失效**。原生裁剪没有覆盖全部可见的失效区域时，要在本帧之后重新调度。
- GTK3 Windows 的软件绘制与父窗口共享表面，另有一个只接收输入的 GDK 子窗口。不要改回独立的软件绘图子窗口，那会造成画面更新延迟。需要原生独立合成时才创建单独的子窗口。
- 解除 GTK 信号前先用 `g_signal_handler_is_connected` 检查，`destroy` 回调中要立即解除订阅并释放引用。

### 在窗口内移动对话框

将 `DrawingOverlayPopup.CanMove` 设为 `true` 后，可以用鼠标左键、触摸或笔拖动默认标题行。`DrawingOverlayMessageBox` 也支持此选项。默认关闭。自定义模板或内容需要在可拖动的区域设置 `DrawingOverlayPopup.IsMoveHandle="True"`，区域里的按钮和输入框仍可操作。拖动中按 Esc 恢复原位，关闭后重新打开会回到默认位置。

偏移相对于默认位置，方向跟随指针。窗口缩小或软键盘出现时对话框会退回可用区域，空间恢复时回到拖动位置。要移到窗口外，请用独立窗口的 `ShowDialog`。`DrawingDrawer`、`DrawingMessage`、`DrawingNotification` 和 `DrawingImagePreview` 忽略此选项。
