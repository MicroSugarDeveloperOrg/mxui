# DrawingNativeViewHost：在自绘界面里放原生控件

`DrawingNativeViewHost` 是自绘树中的一个布局槽，槽内显示 native 内容，例如 native 布局、Button、WebView 或平台 SDK 的原生视图。它对应 Avalonia 的 `NativeControlHost`。

## 先选对方向

| 需求 | 用法 |
| --- | --- |
| native 界面中嵌入自绘区域 | `DrawingContentView` + `DrawingScene`。native `Window` 为根，native 布局、Button、WebView 等组成界面 |
| 自绘界面中嵌入 native 内容 | `DrawingNativeViewHost` |

- 自绘布局中不能直接写 native 类型，也不会自动包装。native 的 `Button`、`Grid` 等与 Avalonia 中映射为自绘控件的类型同名（Avalonia `Button` → `DrawingButton`），必须显式放进 `DrawingNativeViewHost`。
- Window 不会自动生成宿主，请显式使用 `DrawingContentView` + `DrawingScene`。

## 两种内容形态

```xml
<!-- A. Mxui native 虚拟视图子树（主要用法）：native 布局、Button、WebView 照常使用 -->
<DrawingGrid RowDefinitions="Auto,*">
  <DrawingTextBlock Text="自绘标题" />
  <DrawingNativeViewHost DrawingGrid.Row="1">
    <n:Grid>                       <!-- n = native 命名空间 -->
      <n:WebView Source="https://example.com" />
    </n:Grid>
  </DrawingNativeViewHost>
</DrawingGrid>
```

```csharp
// B. 工厂钩子（Avalonia NativeControlHost 同形）：平台 SDK 原生对象
public sealed class MapHost : DrawingNativeViewHost
{
    protected override object? CreateNativeViewCore() => /* 按平台创建原生视图 */;
    protected override void DestroyNativeViewCore(object view) { /* 释放 */ }
}
```

| 形态 | 内容 | 布局 | 挂载对象 |
|---|---|---|---|
| A `Content` | `MicroSugar.Mxui.View` | host 的 Measure/Arrange 调用 `Content.Measure`/`Arrange`，坐标为槽位本地坐标 | `Content.Handler.PlatformView.View` |
| B 工厂 | 平台原生对象 | 由槽位填满 | 工厂返回值 |

A、B 互斥。同时设置时以 `Content` 为准。

工厂钩子与 `NativeViewHost` 的形状相同。区别在于 `NativeViewHost` 位于 native 树中，`DrawingNativeViewHost` 位于自绘树中。

### 在 XAML 中写 native 内容

```xml
<DrawingNativeViewHost Height="170">
  <StackPanel Spacing="10">
    <TextBox x:Name="NativeInput" Width="320" Height="32" />
    <Button x:Name="NativeButton" Content="提交" Width="200" Height="34" />
  </StackPanel>
</DrawingNativeViewHost>
```

- 只支持 `DrawingUserControl` 页面。在混合页面的 Scene、模板或资源中写 native 内容会报构建错误，请改为在代码中设置 `Content`。
- 只能有一个根，不能是 `DrawingContentView`、`Window` 或 `UserControl`。
- native 内容中的 `x:Name` 生成为页面属性。native 控件没有 Binding，请在 code-behind 中通过它订阅事件。
- 工程需要引用 Mxui.Controls。

## 树关系与布局

- `Content` 的 `Parent` 是 host，host 的 native 父级是承载该场景的 `DrawingContentView`。依赖父链查找根窗口或祖先的代码可以继续工作。host 没有 native handler，也不能从外部设置它的 native 父级。
- native 内容的 `InvalidateMeasure`/`InvalidateArrange` 会进入自绘布局。
- 形态 A 的期望尺寸取内容的 `DesiredSize`。这和没有固有尺寸的 `NativeViewHost` 不同。
- native 视图没有 `DataContext`，数据上下文不会从自绘树传入 native 内容。

## 显示规则

- **native 内容始终位于自绘表面之上，自绘内容不能覆盖槽位。** 焦点框、Adorner 和拖拽预览在槽位上会被遮挡。
- 槽位跟随布局位置，并按祖先的 `ClipToBounds` 和 ScrollViewer 视口裁剪。
- 只有平移和等比缩放精确生效。旋转、斜切、`Opacity` 和 Effect 一律忽略，使用变换后的外接矩形，与 Avalonia 一致。
- 折叠或不可见时只隐藏原生视图，不销毁。
- 同一表面的多个槽位按自绘树的顺序叠放。
- **不要让包含 native 内容的 ScrollViewer 使用合成器独立滚动。** 独立滚动由合成器移动画面，槽位的位置跟不上。

### 弹层

场景中有已挂载的槽位，并且平台有原生弹层映射时，请求为 `Scene` 的弹层会自动改用原生承载，因此可以盖住槽位。弹层的 `PresentationMode` 属性不变。

- Drawer、Modal 等视口浮层不切换。模态浮层打开时，背景中的槽位会隐藏。
- 平台没有原生弹层映射时保持 Scene，不报错。
- 槽位移除后再打开的弹层回到 Scene。

## 输入与焦点

- 槽位可见区域内的系统输入直接交给 native 视图，不参与自绘命中测试。
- host 是自绘焦点链里的一个 Tab 停靠点。Tab 进入时焦点交给 native 子树的首个可聚焦视图，反向进入时交给末项。到达子树边界后回到自绘树的下一个停靠点，越过场景边界则继续窗口中的其他 native 控件。禁用的按钮和未挂载的 host 会跳过。
- `IsTabStop=false` 关闭顺序进入，但不会困住已经在 native 内容中的焦点。
- 文本输入和 IME 归 native 视图处理。native 视图未处理的按键会冒泡到窗口的 KeyBindings。
- 模态弹层打开时，背景中的槽位拒绝焦点进入。内部边界上的 Tab 交给模态弹层的焦点循环。
- native 内容未处理的滚轮会交回自绘树（GTK3／GTK4）。

### 工厂视图的焦点适配

工厂返回的平台对象默认没有顺序焦点。返回 `IDrawingNativeFocusNavigation` 即可接入：重写 `CreateNativeFocusNavigationCore`，或者让原生视图自己实现该接口。

- 适配器负责内部的原生导航，只在子树边界上把未处理的 Tab 交给框架。不要转发内部的 Tab，也不要重放按键。
- 原生编辑器和 IME 未处理的 Escape 可以转发，用来关闭弹层。
- `Bind` 返回的租约在卸载时释放。释放时只退订，不销毁平台视图。
- 可选的 `IDrawingNativeFocusRestoration` 记录弹层打开前的精确焦点位置。没有提供时，关闭弹层后进入首个可用的停靠点。
- 不需要键盘的视图返回 null。

窗口级契约为 `INativeFocusScope` 和 `IWindowFocusNavigation`。WebView 内部元素之间的导航由 WebView 自己处理。

### 无障碍

native 视图是窗口的真实子视图，由平台的无障碍树直接包含。

## 生命周期

挂载、卸载和位置同步都由框架完成，应用不需要调用任何方法。

| 时机 | 动作 |
|---|---|
| host 挂上已连接表面的 Scene | 创建槽位并挂载（形态 A 取 `Content.Handler.PlatformView.View`，形态 B 调 `CreateNativeViewCore`） |
| 布局或祖先变化 | 在下一帧提交后更新位置和裁剪 |
| 折叠 / 不可见 | 隐藏，不销毁 |
| host 移出树 / Scene 卸载 / 表面断开 | 卸载并释放槽位。形态 A 的内容保留，可以重新挂载；形态 B 调 `DestroyNativeViewCore` |
| host 永久释放 | 当前的 `Content` 随之释放。要保留它，先把 `Content` 设为 null |

替换 `Content` 不会释放原来的视图。

## 平台实现

绘制表面通过 `IRenderSurfaceNativeOverlayFeature` 提供覆盖层，坐标为表面逻辑像素。每个槽位（`INativeOverlaySlot`）是「裁剪容器 → 偏移容器 → 视图」三层。类型不符或已有其他父级的平台视图不会挂载，槽位保持为空，不抛异常。

各平台的能力只在基础表面宿主实现一次，GPU 等装饰宿主把它转发给内部宿主。

| 平台 | 实现 | 覆盖层所在位置 | 说明 |
|---|---|---|---|
| WinForms | `WinFormsNativeOverlay` | 表面控件的子 `Panel` | 子 HWND 位于表面之上 |
| WinUI | `WinUINativeOverlay` | 表面上的 `Canvas` 层 | 裁剪用 `RectangleGeometry`；XAML 单位即逻辑 DIP |
| GTK3 | `GtkNativeOverlay` | 包住绘制控件的 `Gtk.Overlay` | 每个槽位是带 GdkWindow 的 `Fixed` |
| GTK4 | `Gtk4NativeOverlay` | 基础宿主的 `Gtk.Overlay` | `Fixed` + `Overflow.Hidden` |
| Wasm | `WasmNativeOverlay` | 表面元素的同级绝对定位 `div` | z-index 高于表面 |
| Android | `AndroidNativeOverlay` | 包住 `SurfaceView` 的 `FrameLayout` | 用 margin 定位；`SetZOrderOnTop` 的透明表面不提供该能力 |
| iOS | `IOSNativeOverlay` | 表面 `UIView` 的子视图 | 位于 MTKView 之上 |
| macOS | `MacOSNativeOverlay` | 表面 `NSView` 的子视图 | 裁剪与内层视图都声明 `IsFlipped` |
| HarmonyOS | `OhosNativeOverlay` | 包住 XComponent 的 Stack | 裁剪用外层 Stack，视图放在内层 Stack |

修改 GTK3 的 Windows 桥时注意：不要对没有自己窗口的 GdkWindow（`HasNative=false`）调用 `gdk_win32_window_get_handle`。它会隐式创建独立的 HWND，使槽位的透明区域变白。读取 DPI 时应向上查找已有的原生祖先。
