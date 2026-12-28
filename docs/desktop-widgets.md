# 桌面挂件与异形窗口

用普通的 `Window` 加自绘内容，可以做出透明窗口、任意形状的桌面挂件和自定义标题栏。本文说明怎样设置透明、窗口轮廓、输入区域、标题栏和全屏，以及怎样查询平台是否支持、怎样从绘制故障中恢复。

文中的绘制模式指应用注册的软件、Native GPU、Skia 软件或 Skia GPU。Skia 在 [mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions) 的单独包里。

## 透明窗口

最小配置：

```csharp
window.WindowStyle = WindowStyle.None;
window.Backdrop = WindowBackdropKind.Transparent;
scene.Background = MicroSugar.Mxui.Media.Brushes.Transparent;
// window.Content 是正常铺满客户区的 DrawingContentView(scene)。
```

- MXAML 可以直接写 `WindowStyle="None" Backdrop="Transparent"`，并在场景上写 `Background="Transparent"`。
- 不要再给 Window 或最外层内容设置覆盖整个客户区的不透明填充，显式的 `Background` 会照常绘制。背景透明时，里面的按钮、图片和输入框仍然可以不透明。
- `Backdrop` 是可绑定属性。改回 `None` 就恢复平台默认材质，同时恢复需要的普通背景。
- 不需要专用的图片窗口，应用也不用管理场景、绘制批次或生命周期。

几个容易混淆的属性：

| 属性 | 作用 |
| --- | --- |
| `Window.Backdrop = Transparent` | 逐像素透明。窗口的 Alpha 来自最终绘制结果，包括里面的控件 |
| `Window.Opacity` | 整个窗口统一的不透明度，不能代替逐像素透明。系统标题栏不保证一起变透明 |
| `Window.IsInputTransparent` | 整个窗口不接收输入，包括窗口装饰。与透明无关 |
| `Window.InputRegion` | 哪些区域接收输入，见[输入区域](#输入区域) |
| `DrawingPopup.IsEnableTransparent` | 只管临时弹层，默认 `true`，不改变所属窗口的 `Backdrop` |

`Opacity` 在 WinForms、GTK、macOS 上对应窗口的 Alpha，在 WinUI 上对应内容合成根，在 Android、iOS 上对应平台的窗口视图，在 Wasm 上对应 DOM。不要用 `Background="Transparent"` 或 `Opacity=0` 推断命中规则。

### 各平台的透明能力

| 平台 | 怎样实现 | 限制 |
| --- | --- | --- |
| WinForms | 软件和 Skia 软件用分层位图；Native GPU 和 Skia GPU 用合成呈现 | 需要无边框或自定义标题栏；Skia GPU 依赖驱动的 `WGL_NV_DX_interop2`；不承诺普通原生子控件的任意 Alpha 混排 |
| WinUI | 透明的 SystemBackdrop，绘制表面保留 Alpha | 需要无边框或自定义标题栏；依赖 Windows 合成器；系统标题栏和装饰不会变成透明的自绘内容 |
| GTK3 | RGBA visual 加透明 CSS | 当前显示环境必须同时有 RGBA visual 和合成器，不能按操作系统名称推断 |
| GTK4 | 窗口和内容的透明 CSS | 由 GDK 和显示合成器呈现；透明不代表支持 `Shape` 或原生控件混排 |
| macOS | 非不透明的 NSWindow | 输入区域只有鼠标兼容方案，见[输入区域](#输入区域) |
| Android | 透明的窗口背景；专用弹层可以配置透明 Surface | Activity 是否透出下层取决于启动主题；不是桌面异形窗口；HDR Surface 不能与透明叠层任意组合 |
| iOS | 透明的 UIWindow 背景 | 只在应用自己的 scene 内合成，不能做跨应用的挂件或点击穿透 |
| Wasm | 透明的 DOM 背景 | 只能透出网页的下层内容，浏览器窗口和桌面由浏览器控制 |

移动端和浏览器的 `IsBackdropSupported(Transparent)` 只回答背景材质是否支持。它们的能力报告不包含 `WindowFeatures.PerPixelTransparency`，不要当成桌面透明窗口。

不支持透明时，框架不会从 GPU 回读画面，也不会自动切到软件模式。

## 窗口轮廓

有两种做法，按需要的边缘效果选择。

**`Window.Shape`**：矩形、椭圆、多边形的并集，坐标相对客户区，窗口改变尺寸时自动重建。它同时裁剪画面和输入，但只有整数像素的轮廓，没有半透明边缘。形状集合是不可变快照，不接受空值、未知的基本形状、非有限坐标和退化的几何。

**透明窗口加自绘内容**：PNG 或任意曲线用这种方式，边缘可以半透明。场景里照常组合 `DrawingImageView`、`DrawingPathShape`、按钮和输入框。

| 平台 | `Shape` |
| --- | --- |
| WinForms、WinUI | 支持 |
| GTK3 | 按当前 `Gdk.Display` 的能力查询，Wayland 等环境不一定支持 |
| GTK4、macOS | 不支持，请用透明窗口 |
| Android、iOS、Wasm | 不适用 |

## 输入区域

透明只影响画面，点击落在哪里要单独决定。

- WinForms 软件透明窗口没有设置输入区域时，最终 Alpha 为零的像素由系统穿透，半透明像素仍接收输入。
- GPU 模式、GTK 和 macOS **不会**按画面的 Alpha 自动穿透。请设置 `Shape`、`InputRegion`、`AutoInputRegion` 或 `IsInputTransparent`。
- 不支持按最终 GPU 画面的 Alpha 阈值命中。解码后的图片可以指定阈值，见下文。

### 显式区域

```csharp
window.InputRegion = new WindowInputRegion(
    new WindowShapeEllipse(new Point(.5, .5), .45, .45));
// decodedImage 是已有的解码图片，不是 GPU 画面回读。
window.InputRegion = DrawingWindowInputRegion.FromImage(decodedImage, alphaThreshold: 16);
window.InputRegion = null; // 恢复默认
```

- `Window.InputRegion` 可绑定，由矩形、椭圆、多边形取并集，坐标相对客户区，尺寸变化时由平台重建。
- `null` 恢复默认输入。空实例使客户区不接收输入。`IsInputTransparent=true` 始终优先。
- 区域只决定交互，不裁剪画面。设置了 `Shape` 时，输入区域与它相交。
- 带系统装饰的窗口保留标题栏和缩放边缘。
- `DrawingWindowInputRegion.FromGeometry` 从矢量路径生成区域，保留填充规则和孔洞。
- `FromImage` 中 Alpha 大于阈值的像素接收输入，完全透明的图片生成空区域。
- 图片和矢量区域在资源加载或几何改变时生成，不逐帧读取画面。

### 自动区域

`Window.AutoInputRegion=true` 从场景里的控件自动生成输入区域，默认 `false`。显式的 `InputRegion` 优先，设回 `null` 后恢复自动结果。

- 默认包含可聚焦或处理指针输入的自绘控件，以及声明了拖动、缩放的区域。场景根不会占用全部空白。
- `DrawingWindow.InputRole=Include` 把普通装饰元素加进来；`Exclude` 挖出孔洞，优先于包含。
- `DrawingWindow.InputGeometry` 绑定一个现成的 `WindowInputRegion`，例如 PNG 的 Alpha 掩码。它是引用类型的绑定，不解析字符串。
- 计算时考虑变换、祖先裁剪、圆角、可见性和路径命中，每个逻辑 DIP 取一个样本。几何不变就复用快照，颜色和透明度动画不会反复重建。
- 多个场景的结果会合并，场景移除后自动撤销。

### 图片按 Alpha 命中

`DrawingImageView` 和 mxui-extensions 中 `Mxui.DrawingImaging` 的 `DrawingAsyncImage` 支持：

```xml
<DrawingImageView Source="{Binding Picture}" Stretch="UniformToFill"
                  DrawingWindow.ImageAlphaThreshold="16" IsDecorative="True" />
```

窗口同时设置 `AutoInputRegion=True`。

- `ImageAlphaThreshold` 可绑定，也可以由 Style 设置。`null`（默认）关闭；0–255 表示 Alpha 必须大于该值才接收输入。
- 优先顺序：`IsInputTransparent`、窗口的 `InputRegion`、元素的 `InputGeometry`、图片 Alpha。`InputRole=Exclude` 仍可挖孔，图片上的按钮和编辑器单独计入。
- 图片来源、加载结果、占位图、颜色调整、动画当前帧改变后自动更新。
- 结果与绘制一致：支持 `None`、`Fill`、`Uniform`、`UniformToFill` 的居中、留白和裁剪，以及最近邻、线性采样和图片圆角。
- 图片还没加载出来时，区域为空。隐藏的节点不会为此发起加载。
- 不包含阴影、Effects 和父级 `Opacity` 等合成结果。
- 装饰图片不会因此进入无障碍树。

### 上限

采样最多 16,777,216 个样本，结果最多 65,536 个矩形。自动区域的采样和资产掩码分别计算样本上限。超出时明确报错。

### 平台差异

用 `window.IsShapeSupported(WindowShapeKind.InputRegion)` 或[能力报告](#查询能力和诊断)查询，不要按操作系统名称判断。

| 平台 | 实现 | 限制 |
| --- | --- | --- |
| WinForms | 一次提交完整的原生区域，软件和 GPU 透明窗口都支持 | 只用于透明窗口 |
| WinUI | 一次提交完整的原生区域 | 只用于透明窗口 |
| GTK3 | GDK 输入形状 | 取决于当前 `Gdk.Display` |
| GTK4 | GDK surface 的输入区域 | 取决于当前 `Gdk.Display` |
| macOS | 监视鼠标事件，并按 16 ms 的定时器更新整窗的 `IgnoresMouseEvents` | 只对鼠标有效，有时序边界；不是原子区域，不支持触摸和笔的区域穿透 |
| Android、iOS、Wasm | 不支持 | |

需要强保证的应用查询 `WindowFeatures.AtomicInputRegion` 和 `WindowFeatures.TouchPenInputRegion`。macOS 对这两项返回 `Unsupported`。

macOS 上只有本窗口收到的按下才算本窗口的操作，拖动和选择期间保持输入目标，替换区域不会打断它。窗口隐藏、失活、关闭或设为整窗穿透时取消。

Windows 上“原子”指一次提交完整的输入区域，不保证它与画面在同一时刻更新。设为 `IsInputTransparent` 时会解除本窗口的鼠标捕获，已有的触摸和笔接触按系统的捕获规则结束。

## 拖动窗口

推荐在自绘元素上声明 `DrawingWindow.ChromeRole="Drag"`，见[声明拖动和缩放区域](#声明拖动和缩放区域)。

也可以在预览阶段的主键按下处理中调用 `window.TryBeginMove(args.Pointer)`，并把返回值赋给路由事件的 `Handled`。只在原生输入回调内调用，不要保存 `NativeEvent`。平台没有实现时返回 `false`。移交给系统后，框架会取消当前的指针捕获，不会留下按下状态。

无边框挂件仍有普通窗口的置顶、随所有者关闭和正常输入能力。WinForms 中 `ResizeMode=NoResize` 不会覆盖 `WindowStyle=None`。

## 自定义标题栏

设置 `Window.TitleBarContent` 就换成自己的标题栏，设为 `null` 恢复系统标题栏。它与 `Content` 相互独立，可以是原生视图或 `DrawingContentView`。

```xml
<Window xmlns="http://www.microsugar.com/mxui"
        xmlns:d="using:MicroSugar.Mxui.DrawControls">
  <Window.TitleBarContent>
    <DrawingContentView>
      <d:DrawingScene>
        <d:DrawingGrid DrawingWindow.ChromeRole="Drag">
          <d:DrawingTextBlock Text="自定义标题" />
          <!-- 输入框、按钮等交互后代自动保留客户区输入。 -->
        </d:DrawingGrid>
      </d:DrawingScene>
    </DrawingContentView>
  </Window.TitleBarContent>
  <DrawingContentView><!-- 正文场景 --></DrawingContentView>
</Window>
```

重复声明或写多个根元素会在编译时报错。

### 属性

这些都是 `Window` 的可绑定属性，与绘制模式无关，不需要另外注册。

| 属性 | 说明 |
| --- | --- |
| `RequestedTitleBarHeight` | 请求的高度，逻辑单位。0 表示原生自然高度。平台不会把原生按钮压到最小尺寸以下 |
| `TitleBarHeight` | 平台回报的实际高度，只读取，不要赋值 |
| `TitleBarLayout` | 不可变快照：实际高度、内容可用矩形、按钮矩形、哪些按钮能单独隐藏、是否支持自定义按钮位置。坐标相对整条标题栏 |
| `TitleBarLayoutMode` | `Separate`（默认）让正文避开标题栏；`Overlay` 让正文延伸到标题栏下方 |
| `VisibleCaptionButtons`、`EnabledCaptionButtons` | `Close`、`Minimize`、`Maximize` 的组合，默认 `All` |
| `CaptionButtonMode` | `Native`（默认）用系统按钮；`Drawing` 用自绘按钮 |
| `CaptionButtonsArea`、`CaptionButtonsMargin` | macOS 红绿灯的位置和边距 |

`ControlBox` 是按钮的总开关，`MinimizeBox`、`MaximizeBox` 和 `ResizeMode` 会进一步限制。按钮状态不是关闭权限，是否允许关闭请在 `Closing` 里处理。

```csharp
window.TitleBarContent = titleContent; // 普通布局或 DrawingContentView，交互与内容由应用声明
window.RequestedTitleBarHeight = 48;
window.CaptionButtonsArea = new Rect(8, 0, 92, 48); // macOS
window.CaptionButtonsMargin = new Thickness(8, 0, 8, 0);
window.VisibleCaptionButtons = WindowCaptionButtons.All;
window.EnabledCaptionButtons = WindowCaptionButtons.Close | WindowCaptionButtons.Minimize;
```

| 平台 | 系统按钮的显示和启用 | 自定义系统按钮位置 |
| --- | --- | --- |
| WinForms | 三个按钮都可以单独设置 | 不支持，固定在右侧 |
| WinUI | 只能单独隐藏 Minimize 和 Maximize，不能单独隐藏 Close | 不支持 |
| GTK3、GTK4 | 可以单独设置，使用 GTK 的客户端装饰按钮 | 不支持 |
| macOS | 可以单独设置 | 支持，`TitleBarLayout.SupportsCaptionButtonPlacement` 为 `true` |

macOS 自定义红绿灯位置时：

- 使用系统原来的按钮，保留尺寸和间距，在有效区域内垂直居中。高度不够时扩展到按钮的最小尺寸，宽度不够时不缩放。
- `null`、零边距和默认高度表示保留系统位置。右侧边距也计入标题内容的避让。
- 进入全屏前按钮交还系统，退出后恢复自定义位置。移除标题栏或关闭窗口时恢复原位。

### 声明拖动和缩放区域

`DrawingWindow.ChromeRole` 可绑定，也可以由样式设置：

| 值 | 作用 |
| --- | --- |
| `Auto`（默认） | 可聚焦或处理指针输入的控件阻止窗口操作，其他元素交给祖先 |
| `Client` | 明确阻止向祖先转交窗口操作 |
| `Drag` | 拖动窗口，支持双击和右键菜单 |
| `Left`、`Top`、`Right`、`Bottom` 和四个角 | 缩放窗口。窗口不能调整大小或已最大化时不起作用 |

双击的时间阈值取自系统，GTK 和 macOS 还遵守系统的标题栏双击偏好。指针外观由样式决定。应用不需要自己订阅指针事件或管理捕获。macOS 的边角缩放在关闭、失活、松键或按 Escape 时结束。

### 自绘窗口按钮

把 `CaptionButtonMode` 设为 `Drawing` 并提供 `TitleBarContent`，桌面平台就撤去系统按钮和它的预留区域。在标题内容里放 `DrawingWindowCaptionButtons`，位置由普通布局决定：

```xml
<Window CaptionButtonMode="Drawing">
  <Window.TitleBarContent>
    <DrawingContentView>
      <DrawingScene>
        <DrawingGrid ColumnDefinitions="*,Auto">
          <DrawingBorder DrawingWindow.ChromeRole="Drag">
            <DrawingTextBlock Text="应用标题" />
          </DrawingBorder>
          <DrawingWindowCaptionButtons DrawingGrid.Column="1" />
        </DrawingGrid>
      </DrawingScene>
    </DrawingContentView>
  </Window.TitleBarContent>
</Window>
```

示例省略了命名空间。控件挂载后自动找到所在的窗口，应用不需要转发事件。它提供：

- 命令：`MinimizeCommand`、`MaximizeRestoreCommand`、`CloseCommand`。未挂载时不可执行，关闭仍可在 `Closing` 里取消。
- 状态：`IsAvailable`、`IsMaximized`、`IsWindowActive`、三个按钮的可见状态，以及供主题使用的 `:maximized`、`:inactive`。
- 文字：`MinimizeText`、`MaximizeText`、`RestoreText`、`CloseText`，以及随状态变化的 `MaximizeAutomationName`。

`ControlBox`、`VisibleCaptionButtons`、`EnabledCaptionButtons` 和 `ResizeMode` 对两种模式都有效。自绘模式下 `CaptionButtonsArea` 和 `CaptionButtonsMargin` 不起作用。

默认外观来自 Ant Design 的 ControlTheme，由三个普通的 `DrawingButton` 组成，键盘、焦点和无障碍行为与它相同。可以替换整个 Template，不要求固定的部件名称。自己写最大化按钮时，声明 `DrawingWindow.CaptionButton="Maximize"` 并绑定 `MaximizeRestoreCommand`，系统才能识别它。

### Windows 11 的贴靠布局

WinForms 和 WinUI 的最大化按钮，不论是系统的还是自绘的，都支持 Windows 11 的贴靠布局，用 `WindowFeatures.SnapLayouts` 查询。最大化被禁用或隐藏时返回 `RequiresConfiguration`。是否弹出布局菜单、有哪些分区由系统设置和窗口的最小尺寸决定。其他平台不模拟这个菜单。

### 覆盖标题栏

```csharp
window.TitleBarLayoutMode = WindowTitleBarLayoutMode.Overlay;
// 默认 Separate；切回后正文重新避让标题带。
```

`Separate` 的 `ClientHeight` 不含标题栏，`Overlay` 的正文客户区包含被标题栏覆盖的部分。`TitleBarLayout.ContentBounds` 始终描述标题内容自己的坐标，系统按钮的预留区仍然有效。切换时保留正文、标题内容和它们的 ViewModel。

标题内容不透明时会遮住正文。要透出正文，请把标题内容设为透明，并选择支持多个透明表面的绘制后端。

### GTK 的安装时机

最好在窗口显示之前设置第一个自定义标题栏，GTK 会把它放进系统的标题栏位置。窗口显示之后才设置时，标题栏画在窗口的内容区里，其他功能不变。

之后可以随时移除、恢复标题内容，切换 `Separate`、`Overlay` 或按钮模式。显示前设置过标题栏的窗口，不能在运行时切回窗口管理器绘制的装饰。

## 全屏

```csharp
window.IsFullScreen = true;
window.IsFullScreen = false;
```

`IsFullScreen` 可双向绑定，表示请求的值，与 `WindowState` 相互独立。没有自定义标题栏的窗口也能用。

只读的 `FullScreenStatus` 报告实际情况，变化时触发 `FullScreenStatusChanged`：

- 属性：`Requested`、`Actual`、`Phase`、`ErrorCode`、`ErrorMessage`。
- `Phase`：`Windowed`、`Entering`、`FullScreen`、`Exiting`、`Failed`。

行为：

- WinForms 和 WinUI 立即确认，GTK 和 macOS 等系统通知确认。GTK 和 macOS 在窗口可见后才开始请求和计时。
- 过渡期间的新请求会合并，当前操作完成后执行最后一个。
- 系统拒绝、出现异常，或默认 10 秒内没有确认时，以 `MXUIWIN012` 报告失败，并把 `IsFullScreen` 改回实际值。可以再次请求，框架不会自动重试。超时时如果操作其实已完成，则按成功处理。
- 失败信息保留到下一次请求或实际状态变化。
- 全屏时自定义标题栏高度为零，窗口按钮、拖动和边角缩放停用，退出后恢复。
- Escape 退出全屏。已被控件或弹层处理的 Escape、输入法组字期间的 Escape 除外。

## 查询能力和诊断

不同平台、绘制模式和窗口配置的组合支持程度不同，启用前先查询：

```csharp
var native = window.GetWindowCapabilities(); // Core；不分配渲染器或 GPU 设备
var report = RenderApplication.For(application).GetWindowCapabilities(window);
var input = report.GetAvailability(WindowFeatures.InputRegion);
foreach (var issue in report.Issues) Console.WriteLine(issue); // 稳定错误编号及平台／后端／修正条件
report.ThrowIfUnsupported(); // 可在提交用户配置前预检
```

| `WindowFeatureAvailability` | 含义 |
| --- | --- |
| `Available` | 平台和绘制模式支持，窗口配置也满足。驱动、合成器或设备仍可能在运行时失败 |
| `RequiresConfiguration` | 支持，但要先改窗口配置，例如设为透明、无边框或允许缩放 |
| `Unsupported` | 不支持。框架不会自动换绘制模式 |

- 查询需要窗口已经挂接 WindowHandler，不会创建 GPU 设备。没有桌面能力的平台返回不可用的报告。
- 报告是不可变快照，修改窗口或环境后要重新查询。
- 窗口配置变化后，下一次绘制前会自动检查组合，错误通过 `RenderFailed` 和 `LastRenderError` 报告。
- `IsTitleBarCustomSupported`、`IsBackdropSupported`、`IsShapeSupported` 只回答各自的问题，`RenderApplication.SupportsTransparentWindows` 只是绘制后端的声明，都不能代替完整的报告。

| 编号 | 不支持或配置不完整的组合 |
| --- | --- |
| MXUIWIN001 | 平台不支持自定义标题栏 |
| MXUIWIN002 | 当前后端或合成器不支持逐像素透明，或者需要无边框、自定义标题栏 |
| MXUIWIN003 | 后端没有声明支持标题和正文各自的透明表面 |
| MXUIWIN004 | 显式或自动输入区域缺少平台能力、透明配置或需要的 GPU 模式 |
| MXUIWIN005 | 平台不支持桌面整窗输入穿透 |
| MXUIWIN006 | 平台不支持 `Shape` |
| MXUIWIN007 | 平台不支持自定义系统按钮的位置或边距 |
| MXUIWIN008 | 平台不能单独隐藏指定的标题栏按钮 |
| MXUIWIN009 | 平台不支持原生窗口圆角。自绘圆角不受影响 |
| MXUIWIN010 | 平台不支持全屏 |
| MXUIWIN011 | 平台不支持覆盖标题栏 |
| MXUIWIN012 | 全屏请求失败或超时，见[全屏](#全屏) |
| MXUIWIN013 | 平台要求在窗口显示之前设置第一个自定义标题栏。自带的平台都没有这个限制 |

`WindowFeatures.RoundedCorners` 单独查询：Windows 需要 Windows 11，GTK3 取决于原生区域能力，GTK4 不支持。macOS 的圆角只影响外观，不改变输入区域。

### 第三方平台和绘制后端

- 平台桥处理 `WindowCapabilitiesRequest.Command`，返回 `WindowPlatformCapabilities`。
- 绘制后端在 `RenderBackendRegistration` 上声明 `SupportsTransparentWindows` 和 `SupportsMultipleTransparentSurfaces`，两者默认都是 `false`。只有确实管理了每个表面的位置、裁剪、合成和释放，才把后者设为 `true`。
- 报告取平台和后端两份声明的交集。没有实现 Alpha 呈现的 WinForms GPU 宿主会明确失败。

## 多个透明绘制表面

标题栏和正文可以各用一个 `DrawingContentView`。框架处理它们的位置、裁剪、可见性和前后顺序，窗口的 `Opacity` 只作用一次，不会在每个表面上重复相乘。

WinForms 上，同一个透明窗口不能混用软件和 GPU 表面，否则报错。第三方原生控件不会变成透明图层。

## 透明窗口故障恢复

显卡驱动重置等情况会使绘制失败。`WindowRenderRecovery` 把一个窗口里的所有绘制表面一起恢复，不替换窗口、场景、控件和 ViewModel。

```csharp
var recovery = RenderApplication.For(application).GetWindowRecovery(window);
// 可直接绑定 RetryCommand；外层窗口仍可操作时，由它显示故障与重试入口。
var retry = recovery.RetryCommand;
recovery.Changed += (_, _) => ShowStatus(recovery.Status);
```

- 标题栏和正文里的 `DrawingContentView` 自动加入和退出，应用不用登记。所有操作在窗口的 UI 线程上执行。
- 出故障的窗口画面会停住，重试入口最好放在另一个窗口里。
- 显卡设备丢失时，框架自动恢复，连续最多 3 次。仍然失败时进入 `Faulted`，由应用决定是否重试。
- 每次 `Retry()` 或 `RetryCommand` 只尝试一次。不在 `Faulted` 状态、正在恢复或已关闭时拒绝请求。
- `DrawingContentView.RetryRendering()` 走同一个流程，不会只恢复标题或正文。
- 改变窗口尺寸、切换主题或重新显示不会清除故障。

`Status` 是不可变快照，包含 `Phase`、`Stage`、`Generation`、`Attempt`、`Code`、`Error`。

- `Phase` 依次是 `Ready`、`Faulted`、`Recovering`、`WaitingForFrame`，然后回到 `Ready` 或 `Faulted`；窗口关闭后是 `Closed`。
- `Ready` 表示可见表面已经画完一帧，不表示显示器已经呈现。之后原生提交失败会立即变成 `Faulted`。
- `Generation` 是各表面的最大代次，只用于诊断。

| `Code` | `Stage` | 含义 |
| --- | --- | --- |
| MXUIREC001 | `Frame` | 场景或绘制帧失败 |
| MXUIREC002 | `Resources` | 资源重建失败，或借用设备的所有者还没准备好 |
| MXUIREC003 | `Presentation` | 重建窗口呈现或重放几何失败，或平台没有透明呈现的恢复能力 |
| MXUIREC004 | `FirstFrame` | 恢复后第一帧超时，或无法安排绘制 |
| MXUIREC005 | `NativeSurface` | 绘制返回后，原生提交等宿主回调失败 |

一次恢复按以下顺序进行：

1. 所有表面停止绘制，释放旧目标和 GPU 资源。
2. 通过 `IRenderSurfaceRecoveryFeature` 重建后端拥有的资源。
3. 通过 `WindowPresentationRecoveryRequest` 重建窗口呈现，接收输入的窗口不变。
4. 重新应用标题栏布局、`Opacity`、`Shape` 和输入区域。
5. 重新挂接原来的场景，等待新的一帧。默认 10 秒，可在 `UseRender` 中用 `RecoveryTimeout` 修改。

任何一步失败，所有表面都停止并保留异常，可以再次重试。隐藏或最小化时没有帧不算故障，显示后重新等待。文本、选区和仍有效的焦点会保留，未完成的输入法组字、拖动和弹层操作不保证继续。

恢复不会更换后端或适配器，也不会降级到软件模式。进程崩溃、驱动永久失效或平台拒绝重建时无法恢复。

| 路径 | 恢复什么 |
| --- | --- |
| WinForms 软件、Skia 软件 | 重建分层呈现窗口，重放已有图像和输入几何，不创建 GPU 设备 |
| WinForms Native GPU | 释放交换链，在同一适配器上重建设备 |
| WinForms Skia GPU | 释放 WGL、Skia 和合成资源，下一帧在新的上下文里重建 |
| WinUI Native GPU、Skia | 重建所选的 GPU 资源和独立的呈现桥，XAML Compositor 仍归 XAML |
| GTK3、GTK4 Native GL、Skia GL | 在当前 GLArea 的上下文中重建后端，上下文仍归 GTK |
| macOS Metal、Skia Metal | 重建队列、目标和后端 |
| 第三方宿主、借用的设备 | GPU 宿主要实现 `IRenderSurfaceRecoveryFeature`，不能恢复时返回 `false` 或抛异常。借用的设备由它的所有者恢复或更换 |

只负责宿主资源的恢复实现应标记 `IRenderSurfaceResourceRecoveryFeature`，框架会继续恢复绘制器自己拥有的部分。同时管理宿主和引擎的实现只用基础接口。

要测试错误处理，可以打开故障注入：`UseRender(options => options.EnableRecoveryFaultInjection = true)`。默认关闭，不要在发布版本中开启。注入点有 `Frame`、`ResourceReset`、`PresentationReset`，后两个在下一次手动恢复时触发一次。它只模拟错误路径，不会真的移除设备。

## 实现要点

这一节写给开发平台桥和绘制后端的人。

### Windows

设置了输入区域的透明窗口由两个 HWND 组成：

- 原窗口负责身份、焦点、输入法、无障碍、键盘和捕获，用一次 `SetWindowRgn` 提交完整的输入区域，不用鼠标钩子和轮询。
- 框架拥有的弹出窗口只负责呈现，不接收输入、不激活、不进任务栏。它跟随原窗口移动、隐藏和关闭。

WinForms 和 WinUI 共用 `Source/Shared/ProjectWindowsInputShared`。更换输入区域不会重建交换链。

- WinForms 的 GPU 宿主从 `IWinFormsWindowAlphaHost.GetCompositionWindow` 借用呈现窗口的 HWND，**不要销毁它**。
- WinForms Native GPU 使用预乘 Alpha 的合成交换链和 DirectComposition。Skia GPU 经 WGL 与 DX 的互操作进入同一条路径，驱动不支持时明确失败。同一窗口的多个表面共享一个 DirectComposition 根，最后一个表面卸载后释放。
- WinForms 软件模式用 `UpdateLayeredWindow` 呈现预乘位图，不创建图形设备。不透明的窗口不分配这张位图。
- WinUI 用 `CompositionVisualSurface`、`ContentIsland` 和 `DesktopChildSiteBridge` 复制根视觉树，不释放 XAML 的 compositor 和 visual。

### GTK 和 macOS

- GTK3、GTK4 的 GL 和 Skia 使用当前 GLArea 的帧缓冲。GTK4 在窗口 map、分配和 layout 之后重放输入区域，恢复默认时传 `null`，整窗穿透用空区域。
- macOS 的 Metal 和 Skia Metal 共用非不透明的 Metal 视图和输入父层。隐藏、最小化、关闭和断开时撤销鼠标监视器和定时器。

### 启动时的主题颜色

WinForms 在创建窗口之前就应用初始的颜色模式，并用当前 `BackColor` 擦除背景，避免深色主题下先闪出白底。WinUI 在首次激活前和主题变化时同步标题栏颜色。应用显式设置的底色和标题栏颜色会保留，高对比度模式使用系统颜色。示例和应用的启动代码不需要自己处理。

### WinUI 应用的架构

WinUI 应用必须使用明确的架构，AnyCPU 可能把不同架构的 Windows App Runtime 混在一起，启动时抛出 `BadImageFormatException`。仓库里的 WinUI 示例导入 `Build/Mxui.WinUI.Application.props`，由它选择相符的 `PlatformTarget` 和 `RuntimeIdentifier`，并按 RID 分开输出，设置冲突时构建报错。

## 示例

运行任一桌面的 RenderSample：

- **窗口 / 异形桌面挂件**：PNG 和任意曲线挂件、替换图片、`Stretch`、Alpha 阈值和动画。
- **窗口 / 统一标题栏**：标题栏高度和按钮、自绘按钮、覆盖布局、全屏、透明和自动输入区域。
- **交互 / Cursor 鼠标指针**：指针样式。

页面按能力报告启用或禁用开关。移动端和浏览器不能打开这些桌面窗口。

## 参考

- [SetWindowRgn](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowrgn)、[Windows 分层窗口](https://learn.microsoft.com/en-us/windows/win32/winmsg/window-features)、[DirectComposition 合成表面](https://learn.microsoft.com/en-us/windows/win32/directcomp/bitmap-surfaces)、[WGL_NV_DX_interop2](https://registry.khronos.org/OpenGL/extensions/NV/WGL_NV_DX_interop2.txt)
- [WinUI SystemBackdrop](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.media.systembackdrop)、[CompositionVisualSurface](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.composition.compositionvisualsurface)、[DesktopChildSiteBridge](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.content.desktopchildsitebridge)
- [GTK3 输入形状](https://docs.gtk.org/gdk3/method.Window.input_shape_combine_region.html)、[GTK4 输入区域](https://docs.gtk.org/gdk4/method.Surface.set_input_region.html)、[GTK4 GLArea](https://docs.gtk.org/gtk4/class.GLArea.html)
- [AppKit 鼠标穿透](https://developer.apple.com/documentation/appkit/nswindow/ignoresmouseevents)
