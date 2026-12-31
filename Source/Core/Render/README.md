# Mxui Render

下文各阶段的测试数量是历史记录，最新验证范围以验收记录为准。

独立于 Core 的显示表面模块，目标框架为 netstandard2.0，公开命名空间为 `MicroSugar.Mxui.Rendering`。
接口位于工程根目录，实现位于 `Core/`；平台宿主使用 `MicroSugar.Mxui.<平台>.Rendering`。
本工程只依赖 Core；Core 和 Controls 不依赖 Render。

## 2026-10-03 Composition / GPU 表面

`Composition/` 提供 retained objects、类型化动画、immutable commit 和绘制命令回放；通过 `IRenderSurfaceCompositionFeature` 接入，不改变平台表面必需契约。控件布局/样式/输入仍属 DrawControls，通用只读 presentation 协议归 Core。
WinUI + Win2D 可通过 `CanvasImageSource` GPU 侧复制提交帧；无宿主能力时保留 Snapshot fallback。Skia 仍为显式可选 CPU 路径，不冒充 GPU/独立动画。
GPU feature、设备代际/同步租约及 `GpuSurfaceRenderer` 为 Viewport3D/场景装饰共享引擎输出；真实 import 当前只有 Win2D。没有选定 3D 引擎。

## 本次范围

- `DrawingSurface` 和 `Viewport3D` 是共享布局系统中的叶子 View，分别表达 2D 与 3D 用途；不包含场景图、相机或具体绘图引擎。
- `IRenderSurface` 提供不可变尺寸快照、资源代次和可选的类型化平台能力，不将平台句柄强制抽象成单一整数。
- `IRenderSurfaceRenderer` 定义 Attach / Resize / Render / Detach；创建者拥有 renderer，框架不会 Dispose 它。同一个 renderer 不能同时绑定多个表面。
- `RenderSurfaceController` 管理生命周期、按需重绘合并、连续绘制、隐藏/零尺寸暂停和故障恢复。
- `IRenderSurfaceHost` 由平台提供原生 View、表面状态和帧回调；`RenderSurfaceHandler` 将它接入现有 ViewHandlerProvider 和 SetFrame 布局命令。

## 平台接入

本次提供可选工程 `Source/Bridges/Mxui.WinForms.Render`，不修改原有 WinForms 桥的依赖。
在创建任何表面 View 之前注册：

```csharp
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms.Rendering;

provider.RegisterRenderSurfaces(() => new WinFormsRenderSurfaceHost());
var surface = new DrawingSurface { Height = 180, Renderer = renderer };
surface.InvalidateVisual();
```

派生控件按现有 provider 的精确类型匹配规则，使用 `RegisterRenderSurface<MySurface>(factory)` 单独注册。
`Source/Samples/Render/RenderSurfaceDemo` 展示原生按钮与两个显示表面混排。
示例的 DrawingSurface 使用统一 2D API 绘制基础图形，Viewport3D 只画诊断文字，尚不渲染真实三维场景。

WinForms 宿主提供 `IWinFormsPaintFeature`，其 Graphics 只允许在 Render 回调期间使用，不得缓存或释放。
宿主使用原生 Paint 提交图像；该能力下 renderer 不应另外执行 Present。
连续帧由 16ms UI 定时器请求，不承诺精确帧率或垂直同步。
另提供 `Source/Bridges/Mxui.WinUI.Render`，使用方式：

```csharp
// 在 WinUI UI 线程内、创建 DrawingSurface / Viewport3D 之前注册。
provider.RegisterRenderSurfaces(() => new WinUIRenderSurfaceHost());
```

WinUI 宿主提供 `IWinUISwapChainPanelFeature.Panel`，供后续引擎通过 WinUI 的
`ISwapChainPanelNative` 接口绑定交换链。宿主不创建 GPU 设备，不绑定交换链，不调用 Present。
renderer 独占这些职责，并在 Detach 中解绑交换链、释放代次相关资源。
Loaded / Unloaded 驱动附着生命周期；卸载通知期间 Panel 对象仍然存活。
宿主通过 CompositionTarget.Rendering 兑现帧请求。连续需要画帧时保留同一个订阅，一次没有请求的回调之后解除；隐藏或销毁时立即解除。
观察自身、祖先 Visibility 和 XamlRoot.IsHostVisible；不尝试检测其他窗口遮挡或透明度导致的不可见。

`RenderSurfaceInfo.ScaleX / ScaleY` 分别表达两个方向的缩放，WinUI 使用 CompositionScaleX/Y，
缓冲区建议像素尺寸为逻辑尺寸乘各轴缩放后向上取整。原有单 scale 构造函数继续可用，
`Scale` 保留为 ScaleX 的兼容别名。这里的像素尺寸是宿主要求的目标尺寸，不表示交换链已分配。

目前八个平台均已有首版宿主，但能力并不等价：WinForms/GTK3/GTK4 为软件绘制目标，
WinUI/Android/iOS/macOS/Wasm 提供后端接入点。八个平台均已提供统一 2D 最小接口的首版实现，
但实现方式和运行验证程度不同；跨平台 GPU 交换链和 3D 引擎适配尚未完成。

## 统一 2D 最小接口

接口仍在独立 Render 工程中，不增加 Core/Controls 对 Render 的反向依赖。

- `IDrawingContext`：逻辑像素坐标、左上角原点，实色矩形、椭圆和实线；颜色复用 Core 的 `Media.Color`。
- `IDrawingSession`：一帧内的绘图作用域，释放后上下文失效，不拥有宿主原生目标。
- `IDrawingSurfaceFeature`：可选后端能力，仅能在 Render 回调中 BeginDraw，不允许嵌套会话。
- `DrawingRenderer`：将业务绘图委托接入现有生命周期，自动释放会话；异常继续走 RenderFailed/RetryRendering。

```csharp
var renderer = new DrawingRenderer((context, info, frame) =>
{
    context.FillRectangle(new Rect(info.LogicalSize), MicroSugar.Mxui.Media.Colors.White);
    context.FillEllipse(new Rect(20, 20, 80, 80), MicroSugar.Mxui.Media.Colors.Red);
    context.DrawLine(new Point(120, 20), new Point(200, 100), MicroSugar.Mxui.Media.Colors.Black, 2);
});
var view = new DrawingSurface { Width = 640, Height = 180, Renderer = renderer };
```

绘图采用 source-over 合成，保留宿主脏区裁剪；不隐式清屏，需由业务绘制背景。
矩形零尺寸不绘制，负尺寸、非有限坐标和非正线宽拒绝；后端可拒绝超出其数值精度范围的输入。
线宽为逻辑单位，居中描边、平直端点；不同后端不承诺抗锯齿像素完全一致。
会话释放恢复原生绘图状态，不回滚已经绘制的内容，也不允许业务额外 Present。

WinForms 首版复用 GDI+ Paint 目标，按 ScaleX/ScaleY 转换一次，保存/恢复 Graphics 状态，
及时释放画刷和画笔；Paint 返回时兜底结束遗漏的会话。不要在会话中混用原生 Graphics 操作。
不支持该 feature 的平台会明确报告 NotSupportedException，不会静默绘制空白或选择图形引擎。
WinForms 现已包含渐变与显式 TextLayout；它仍是 GDI+ 软件绘制目标，不声明 GPU 资源能力。
状态作用域、二维变换和矩形裁剪见下节。

### 图片绘制（首轮）

`DrawingImage` 是 Render 自有的不可变 RGBA32 像素快照。`FromRgba32` 复制调用方数据；
`Decode` 使用应用注册的图片解码器；没有注册时用系统自带的解码器。之后不再依赖输入字节、文件或流的寿命。
浏览器只能异步解码，同步调用会抛出异常，改用图片控件、`Mxui.Imaging` 的 `ImagePipeline`，或安装 `Mxui.Imaging.SimdCodecs`。

系统解码支持的格式：

| 格式 | Windows | macOS、iOS | Android | GTK3、GTK4 | 浏览器 |
|---|---|---|---|---|---|
| PNG、JPEG、BMP、GIF、ICO | 支持 | 支持 | 支持 | 支持 | 支持 |
| WebP | 需要系统的 WebP 扩展，Windows 11 自带 | 支持 | 支持 | 需要 WebP 加载模块 | 支持 |
| TIFF | 支持 | 支持 | 不支持 | 支持 | 只有 Safari |
| HEIC、AVIF | 需要安装系统扩展 | 取决于系统版本 | 取决于设备 | 需要加载模块 | AVIF 取决于浏览器，HEIC 只有 Safari |

这和控件背景使用的 `ImageSource` 不同：后者可以表示一次性流并由各桥维护缓存，不能作为
跨帧即时绘制资源直接借用。

图片绘制通过可选 `IImageDrawingContext` 查询。源矩形以图像物理像素表示，目标矩形以逻辑像素
表示，并受当前变换、裁剪和 source-over 合成影响；源矩形必须落在图像边界内。八个内置后端均
声明该能力。原生后端在每个绘图会话内缓存转换后的位图；Wasm 在每次绘制时建立临时 Canvas2D
图像面。WinUI 的 `WriteableBitmap` 随发布后的 XAML Canvas 保留到下一帧替换，随后与旧 Canvas
一同释放；其余后端的中间图像资源不跨越会话；
调用方不持有任何原生句柄，也不应缓存会话上下文。
各平台缓存键、异常清理和释放时机见
[`IMAGE_RESOURCE_LIFETIME.md`](IMAGE_RESOURCE_LIFETIME.md)。

原 `IImageDrawingContext.DrawImage` 保持默认线性采样。需要显式模式时查询
`IImageSamplingDrawingContext`，像素画可以请求 `Nearest`。WinUI XAML 当前无法保证最近邻，因此明确
抛出 `NotSupportedException`；其余七个内置后端支持两档。图片画笔使用同一个采样枚举，完整平台映射
和验收容差见 `IMAGE_SAMPLING.md`。

```csharp
var image = DrawingImage.Decode(encodedPng);
if (context is IImageDrawingContext images)
    images.DrawImage(image, new Rect(0, 0, image.PixelWidth, image.PixelHeight), new Rect(20, 20, 160, 90));
```

WinUI 也声明该能力：会话内 `WriteableBitmap` 经 XAML `Image` 呈现，源区域由嵌套 Canvas 的
矩形裁剪和矩阵映射实现。它仍不声明路径裁剪能力；不要用图像元素假装完成路径裁剪。

### 单行文字（首轮）

`ITextDrawingContext` 是可选的单行文字能力。`DrawText` 的 `origin` 是文字布局框左上角，
使用逻辑像素；当前变换、裁剪和 source-over 合成同样生效。`FontDescriptor` 只包含可移植的
字体首选项：族名（null 表示系统 UI 默认字体）、逻辑像素字号、Normal/Bold 和 Normal/Italic。
它属于 Core 的 `MicroSugar.Mxui.Typography` 命名空间，可供自绘和 Native 文本控件共用；
它不嵌入字体文件，缺字与不存在的字体族交由平台原生回退链处理。
Native 控件若要保留平台默认字体，应让未来的字体属性保持 null，而不是下发默认描述符。

```csharp
using MicroSugar.Mxui.Typography;

if (context is ITextDrawingContext text)
    text.DrawText("Ready", new Point(12, 12), MicroSugar.Mxui.Media.Colors.White,
        new FontDescriptor(fontSize: 14, weight: FontWeight.Bold));
```

首轮由 WinForms（GDI+）、GTK3/GTK4（Pango/Cairo）、Wasm（Canvas2D）、Android（Canvas/Paint）、
WinUI（TextBlock）以及 iOS/macOS（CoreText）声明该能力。它们都将原生基线或元素布局语义归一为
左上布局原点。Apple 后端只在文字局部恢复 CoreText 的 y-up 基线坐标，不会再次翻转整帧。
这不是段落排版 API：自动换行、对齐、裁切省略、逐行度量、复杂富文本、字距/行距及嵌入字体将在
后续以显式 `TextLayout` 资源处理，不能由当前接口静默模拟。

Core 现已定义不可变 `TextLayoutRequest`、逐行 `TextLayoutMetrics`、可释放的抽象 `TextLayout` 资源和
可选 `ITextLayoutContext`。Wasm 使用 Canvas2D `measureText` 与 `Intl.Segmenter`；WinForms 使用 GDI+
原生行拟合和持久 Font 资源；GTK3/GTK4 使用彼此独立的 Pango/PangoCairo 绑定；Android 使用
`StaticLayout`/`TextPaint`；WinUI 使用 Win2D `CanvasTextLayout`/DirectWrite；iOS/macOS 使用 CoreText。
Wasm 已通过浏览器与完整 .NET
生命周期验收，WinForms 已通过 42 项离屏测试；GTK 两个后端已接入原生换行、方向、对齐、基线、UTF-8 到
UTF-16 范围换算和宿主/generation 隔离，仍待 Linux 离屏与窗口执行。Pango 只有一种末尾省略策略，因此 GTK
当前不区分字符省略和严格单词边界省略。Android 已接入逐段方向、RTL Start/End、基线和仅包含可见原文的
UTF-16 行范围；NoWrap 省略号使用 LRM/RLM 固定视觉末端，Wrap 使用 `StaticLayout` 原生方向感知省略。
其两种省略仍共用末尾省略模式，设备显示与资源验收仍待完成。WinUI 已接入原生
逐行 UTF-16 指标、字符/单词省略、行高和宿主/generation 隔离，运行探针已通过，真实 XAML 窗口仍待验收。
iOS/macOS 已接入换行、方向、对齐、显式行高、最大行数、UTF-16 行范围、裁剪绘制和资源隔离；字符省略
使用 CoreText 字形簇边界，单词省略使用 Unicode 行断点（不可断开的超长运行仍可能按字形簇回退），且仍待
Apple 设备/窗口运行验收。
约束、UTF-16 范围、缓存键和原生资源所有权见
[TEXT_LAYOUT.md](TEXT_LAYOUT.md)。

### 非纯色画笔（设计起点）

控件背景已经使用不可变的 `Brush`、`LinearGradientBrush` 与 `RadialGradientBrush`；Render 不会重建
另一套渐变数据模型。新增的可选 `IBrushDrawingContext` 规定画笔相对坐标以本次填充 bounds 为局部盒子，
再由当前变换处理。后端只能声明它实际支持的画笔类型；无法表达的径向焦点、色标或几何必须抛出
`NotSupportedException`，不能静默取首末色或降级为纯色。首轮后端实现与像素验收尚未开始。
详细的坐标、资源和后端实施顺序见 [BRUSH_RENDERING.md](BRUSH_RENDERING.md)。

### 不可变路径与填充、描边

Geometry 的完整 Core/后端矩阵、异常规则、资源所有权和高级能力顺序见
[GEOMETRY_CAPABILITIES.md](GEOMETRY_CAPABILITIES.md)。

`DrawingPathBuilder` 提供 `MoveTo`、`LineTo`、`QuadraticTo`、`ArcTo`、`EllipticalArcTo`、`CubicTo` 和
`Close`；`Build()` 复制出
不持有原生资源的 `DrawingPath`，可跨帧复用，后续修改 builder 不影响已有快照。
builder 本身不支持并发修改。坐标必须有限；每个子路径以 MoveTo 开始，Close 后需重新 MoveTo。
`QuadraticTo(controlX, controlY, x, y)` 在构建时按当前点转换为数学上等价的 `CubicTo`：两个三次控制点分别为
`start / 3 + control * 2 / 3` 与 `end / 3 + control * 2 / 3`。因此路径命令枚举、后端回放、展平和序列化均无需
增加二次曲线分支，生成后的 `Commands` 会看到 `CubicTo`。
`ArcTo` 和 `EllipticalArcTo` 使用中心、半径、起始角及 sweep；Y 向下坐标中正 sweep 为顺时针。它们按最多
四个 90° 区间生成三次曲线近似，支持正负整圆，拒绝非正半径和多圈 sweep。当前点不在弧起点时先生成
`LineTo`。完整参数及误差契约见 [PATH_ARCS.md](PATH_ARCS.md)。
`AddRectangle`、`AddEllipse` 和 `AddRoundedRectangle` 追加独立闭合 figure。圆角支持统一或逐角半径，负值归零，
相邻半径超过边长时按统一比例缩小；详细规则见 [PATH_SHAPE_HELPERS.md](PATH_SHAPE_HELPERS.md)。
`DrawingPath.Bounds` 在快照创建时计算路径自身逻辑坐标中的精确轴对齐边界；空路径返回 `null`，
只有一个点或一条水平/垂直线的退化路径返回零宽或零高矩形。三次贝塞尔使用曲线内部导数极值，
不会把未被曲线触及的控制点直接算入边界。该值是填充几何边界，不含描边宽度、端点或连接扩张，
也不替代 `IBrushDrawingContext.FillPath` 显式传入的画笔坐标盒。

`IDrawingContext.FillPath(path, color, rule)` 支持 NonZero（默认）与 EvenOdd；填充隐式闭合开放子路径。

`DrawingPath.FillContains(point, rule, flatteningTolerance)` 提供平台无关的填充区域命中。开放子路径同样隐式闭合，
NonZero 与 EvenOdd 使用对应绕数规则，边界点算命中；只有点或共线边的退化子路径没有填充区域，也不会命中。
三次曲线按逻辑坐标自适应展平，默认容差为 0.25；容差只控制曲线近似精度，不作为扩大命中区域的半径。

`DrawingPath.StrokeContains(point, style, flatteningTolerance)` 使用同一套纯托管曲线展平结果测试居中描边。
实线与虚线遵守 Flat/Round/Square 端点和 Round/Bevel/Miter 连接；虚线按每个子路径重置 `DashOffset`，并只在相邻可见片段连续经过顶点时应用连接。描边只闭合显式调用 `Close()` 的子路径。

`DrawingPath.GetLength(flatteningTolerance)` 返回所有实际路径段的累计长度，`MoveTo` 的跨越不计入，只有显式
`Close()` 才加入闭合边。`GetPointAtDistance(distance, flatteningTolerance)` 返回位置、单位切线、累计距离和
子路径索引；段或子路径边界采用进入该边界的切线，距离零采用首个有效段的离开切线。三次曲线长度与采样均
基于同一逻辑像素展平容差，因此调用方需要为同一用途保持一致容差。

需要在交互或动画中反复查询同一路径时，`DrawingPath.CreateGeometrySnapshot(flatteningTolerance, maximumSegments)` 只展平一次，
随后通过 `DrawingPathGeometrySnapshot` 复用填充/描边命中、总长度和沿路径采样。快照记录固定容差、精确源路径
Bounds、非退化展平段数和长度；它只拥有不可变托管数据，不实现 `IDisposable`，可跨线程并发读取。框架不建立
隐式全局缓存，快照的保存和释放由调用方通过普通托管引用控制。详见
[PATH_GEOMETRY_SNAPSHOT.md](PATH_GEOMETRY_SNAPSHOT.md)。
默认段数预算为 65536，直线、曲线细分段、零长度段和显式闭合边均计入；超限会在建立查询缓存前明确失败。

`DrawingPath.Flatten(flatteningTolerance, maximumSegments)` 返回独立的确定性线段路径，将每个 CubicTo 替换为
自适应 LineTo 序列，并保留子路径顺序、开放/闭合状态和零长度直线命令。输出路径的 Bounds 属于近似折线，
不再是源三次曲线的解析极值。该方法只负责曲线近似，不删除重复点或共线点；拓扑简化由独立 API 处理。

`DrawingPath.Simplify(topologyTolerance, maximumSegments)` 只接受线段路径；包含 CubicTo 时明确要求先调用
`Flatten`。它保留每个子路径的起点、开放/闭合状态、开放路径端点和折返拐点，删除容差内的连续重复中间点、
位于相邻端点之间的共线中间点，以及闭合接缝前的冗余点。简化可能在 topologyTolerance 范围内改变折线，
不会解析自交或改变填充规则；输入段数（包括显式闭合边）受 maximumSegments 限制。

`DrawingPath.Transform(transform)` 将仿射矩阵应用到所有端点和三次曲线控制点，返回独立的不可变路径并重新
计算精确 Bounds；原路径不变，命令种类和显式闭合结构保持不变。变换结果若产生 NaN 或 Infinity 会被拒绝。
路径只保存目标坐标中的几何，不保存绘制状态或线宽：非均匀缩放路径后再以宽度 W 描边，得到的是目标坐标中
宽度恒为 W 的描边，并不等价于在源坐标中描边后把像素结果做非均匀缩放。

`DrawingPath.Combine` 已加入纯托管路径布尔运算，支持 Union、Intersect、Difference 与 Xor，并将
两个输入的填充规则、曲线展平容差与拓扑归并容差分开。矩形、孔洞、共边、相切、T 形接触、自相交、
开放及退化子路径、曲线组合和确定性输出均已有契约覆盖。输出是规范化的确定性线段轮廓。详见
[PATH_BOOLEAN_OPERATIONS.md](PATH_BOOLEAN_OPERATIONS.md)。
默认复杂度预算限制为 2048 条展平输入边和 100000 个交点切分事件；超限会在继续扩大内存和 O(n²) 工作前
明确失败。调用方可提高预算，或增大曲线展平容差、预先简化路径来降低计算量。

`DrawingPath.StrokeToPath(style, ...)` 将实线或虚线描边转换为普通填充路径。它覆盖 Flat/Round/Square
开放端点、Round/Bevel 连接、每个子路径独立重置的虚线相位、闭合接缝和自交中心线；结果经 Union
归一化，只包含确定的闭合线段轮廓，使用 NonZero 或 EvenOdd 填充得到相同区域。默认预算分别限制 2048 条
展平中心线段、8192 条面积图元边和 100000 个交点切分事件。完整契约见
[STROKE_TO_PATH.md](STROKE_TO_PATH.md)。轮廓应在源路径或样式变化时生成并缓存，
绘制帧中直接传给 `FillPath`。

共享后端场景会实际绘制 Union、Difference、Xor、`StrokeToPath` 及路径便利命令结果；WinForms 完整离屏
测试 42/42 已通过。像素覆盖 Square 端点、连接、虚线间隙、闭合孔洞、二次曲线拱形、圆弧扇形、椭圆和
圆角裁切。GTK3/GTK4 桥及相同测试源码编译通过，当前 Windows 主机不把该编译结果记为 Linux Cairo 像素执行。
`StrokePath(path, color, width)` 仅闭合显式 Close 的子路径，使用居中实线、平端点、圆连接，线宽必须有限且大于零。
空路径不绘制。两者均遵守当前变换、裁剪与会话生命周期；后端可以拒绝超出其原生数值范围的坐标。
暂不提供圆弧，不保证不同光栅器的边缘像素完全一致。
可选端点/连接样式见下节的样式化描边能力。
路径裁剪作为可选能力提供，见下节。

八个平台均已接入路径回放，WinUI 使用 XAML PathGeometry，其他平台使用各自原生路径。
这是 IDrawingContext 的接口扩展，自定义实现需要增加 FillPath/StrokePath 两个方法。
Wasm 示例复用一个带三次曲线、EvenOdd 孔洞和描边的路径，不逐帧重建业务路径数据。
当前后端仍逐次创建原生路径，尚未引入路径缓存和性能保证。

路径绘制阶段回归：Core 165、WinForms 11、GTK3 9、GTK4 10、JavaScript 15 项通过。
原生像素测试覆盖两种填充规则、曲线、开放描边及变换裁剪组合；
WinUI、Apple 的构建通过不代表原生窗口验收，Android 仍受本机 SDK 缺失限制。

### 样式化描边

`IStyledStrokeDrawingContext` 是会话上下文的可选能力，当前八个内置后端均已实现。
新增不可变 `DrawingStrokeStyle(width, cap, join)`，宽度使用逻辑像素，必须有限且大于零。
端点支持 Flat / Round / Square，两端使用相同样式；连接支持 Round / Bevel。
默认值为宽 1、Flat、Round，与原有 StrokePath 一致。Miter 通过 MiterLimit 限制；暂不包含独立首尾端点。
未知枚举值在样式构造时拒绝，样式可跨帧复用，不持有原生资源。
描边面积可通过公开 `DrawingPath.StrokeToPath` 转换为规范填充轮廓；端点、连接、虚线、输出规则和复杂度预算见
[STROKE_TO_PATH.md](STROKE_TO_PATH.md)。

```csharp
var style = new DrawingStrokeStyle(4, DrawingLineCap.Round, DrawingLineJoin.Bevel);
if (context is IStyledStrokeDrawingContext styled)
    styled.StrokePath(path, color, style);
```

样式仅影响本次调用，不改变后续普通 DrawLine 或 StrokePath 的默认端点/连接。
裁剪、变换和会话线程/生命周期规则保持不变。基础 IDrawingContext 不增加成员，外部后端可按需实现扩展接口。
不保证零长度轮廓和光栅边缘的跨后端像素完全相同。

本阶段：Core 211、WinForms 18、GTK3 16、GTK4 17、JavaScript 17 项测试通过。
像素回归覆盖三种端点、圆/斜切连接及样式不污染后续默认绘制；Core 测试替身补齐近期新增的 IButton.Foreground。
WinUI、Wasm 示例、iOS、macOS 已构建；Android 仅引用程序集编译（含既有 CS1701 警告）。
本阶段未进行浏览器或移动端/WinUI 原生窗口验收。

#### 虚线与相位

`DrawingStrokeStyle` 新增 `dashPattern` 和 `dashOffset` 构造参数。
数组交替表示可见段和空白段，单位均为逻辑像素，不是线宽倍数；缩放与普通几何一致。
null/空数组表示实线，每项必须有限且严格大于零，周期总和必须有限。
奇数项数组复制一遍形成偶数周期。输入数组被复制，DashPattern 为只读快照，CopyDashPattern 返回独立副本。
偏移必须有限；正偏移表示从周期内部向前开始，负偏移按完整周期归一化。
每个子路径从相同相位开始；实线忽略有限偏移并归一为零。

```csharp
var dashed = new DrawingStrokeStyle(4, dashPattern: new[] { 12d, 8d }, dashOffset: -4);
if (context is IStyledStrokeDrawingContext styled)
    styled.StrokePath(path, color, dashed);
```

虚线支持 Flat/Round/Square 端点；新端点及 Miter 通过共享描边轮廓填充实现，
不静默退化。原因是各原生后端的虚线端帽能力不同，特别是 GDI+ 的 DashCap 不具备相同的方端点能力。
WinForms 和 WinUI 内部转换成线宽倍数，其余后端传逻辑长度。
超过原生数值范围的参数仍可能被后端拒绝。后续默认 StrokePath/DrawLine 显式恢复实线，避免状态泄漏。

虚线阶段回归：Core 213、WinForms 22、GTK3 20、GTK4 21、JavaScript 18 项通过。
原生像素覆盖正/负相位、不同宽度、多个子路径和虚线后实线；Wasm 示例增加可复用的虚线路径。
WinUI、Wasm、iOS、macOS 构建通过；Android 仅引用程序集编译通过（既有 CS1701 警告）。
本阶段尚未做浏览器视觉检查或移动端/WinUI 原生窗口验收；闭合路径接缝、曲线虚线及极端缩放仍需专项测试。

### 路径裁剪能力与使用

通过 `context is IPathClipDrawingContext` 查询当前会话是否支持路径裁剪；
不改变 IDrawingContext 的基础接口，自定义后端无需被迫实现不支持的能力。
`ClipPath(path, fillRule)` 使用 NonZero（默认）或 EvenOdd 填充区域与当前裁剪取交集。
开放子路径隐式闭合，空路径裁掉所有后续绘制，不等于清除裁剪。
裁剪按调用时的变换固定，后续变换不会移动它；Save 作用域恢复原裁剪，不能突破宿主原始裁剪。
路径数据不变，null 和非法填充规则在修改裁剪前被拒绝。

```csharp
if (context is IPathClipDrawingContext clip)
{
    using (context.Save())
    {
        clip.ClipPath(path, DrawingFillRule.EvenOdd);
        context.FillRectangle(bounds, color);
    }
}
// 不支持时由业务选择替代展示或明确报错；不得假装完成了路径裁剪。
```

WinForms、GTK3、GTK4、Wasm、Android、iOS、macOS 后端已实现此能力。
当前 WinUI XAML 后端不声明该能力：UIElement.Clip 使用 RectangleGeometry，
不能直接放入 PathGeometry；后续需单独实现 Composition 几何裁剪或图像合成后端。
不将路径退化为包围矩形，也不为此引入新的图形引擎。

裁剪阶段回归：Core 165、WinForms 13、GTK3 11、GTK4 12、JavaScript 16 项通过。
三套原生像素测试覆盖填充规则、开放子路径、矩形交集、变换固定、空裁剪和嵌套恢复，
并检查参数失败后仍可绘制及会话结束后拒绝使用。
Wasm 示例已在真实浏览器验证曲线与孔洞内的条纹裁剪。
WinUI（兼容性）、Wasm、iOS、macOS 构建零警告零错误；Android 引用程序集编译通过，
仍有 Java.Interop/System.Runtime 版本匹配警告，不等于完整 SDK 构建或真机验收。

### 绘图状态、变换与裁剪

`IDrawingContext` 新增 `Save()`、`ConcatTransform(DrawingTransform)` 和 `ClipRectangle(Rect)`。
这是接口扩展，自定义 IDrawingContext 实现需同步实现这三个成员，不能将其默认为无操作。
绘图单位仍为逻辑像素，不要将 DPI 加入业务变换。

```csharp
using (context.Save())
{
    context.ConcatTransform(DrawingTransform.Translation(20, 30));
    context.ConcatTransform(DrawingTransform.Rotation(Math.PI / 12));
    context.ClipRectangle(new Rect(0, 0, 160, 100));
    context.FillEllipse(new Rect(-10, -10, 80, 80), color);
}
// 此处已恢复进入作用域前的变换和裁剪。
```

`DrawingTransform` 是独立 Render 类型，六个分量按以下规则解释：
`x' = M11*x + M21*y + OffsetX`，`y' = M12*x + M22*y + OffsetY`。
组合为“当前 × 新变换”：先调用 Translation(10,20)，再调用 Scaling(2,3)，
点 (1,2) 得到 (12,26)，不是 (22,66)。Rotation 使用弧度，默认 Y 向下时正角度顺时针。
显式使用 Identity；default(DrawingTransform) 是零矩阵，不是单位矩阵。
首版拒绝非有限分量、奇异矩阵以及数值溢出/下溢导致不可逆的组合；允许负缩放镜像。
后端还可拒绝超出原生数值范围的变换。不要用零缩放隐藏图形，可使用空裁剪。

Save 返回 IDrawingState，仅保存状态，不回滚像素；作用域必须在绘图线程按 LIFO 顺序释放。
乱序释放抛异常且不消耗该作用域；正确释放可以重试。重复释放无操作。
会话结束时按逆序清理未释放作用域，即使某次恢复失败也尝试其余作用域；
随后状态 token 的 Dispose 无操作，但绘图上下文已失效。

ClipRectangle 与已有裁剪取交集，零尺寸裁剪禁止绘制；不接受负尺寸或非有限边界。
裁剪固定在调用时的变换下，后续变换不会移动已有裁剪，也无法解除宿主边界和脏区裁剪。
WinUI 通过嵌套 Canvas 节点表达后续变换/裁剪，不改变之前的图元；其他后端使用原生状态栈。
状态管理逻辑位于 Bridges/Shared，以源码链接供八个后端共用，不在通用 Render 暴露原生句柄。

验证：通用 162、WinForms 9、GTK3 7、GTK4 8 项 C# 测试及 14 项 JS 测试通过。
真实 GDI+/Cairo 像素测试覆盖组合顺序、固定裁剪、空裁剪和恢复；通用测试覆盖异常清理及 LIFO。
Wasm 示例加入旋转裁剪演示，真实浏览器验证了模块封送、显示和连续帧不累积状态。
iOS/macOS/WinUI 库编译通过但新增功能尚未原生运行验收；Android 仅通过引用程序集 C# 编译，
仍缺 SDK，且存在 Java.Interop 引用版本提示。不将这些编译检查当作跨平台像素一致性验收。

验证：通用契约测试覆盖会话释放、异常、重入和重新附着；
`dotnet test Source/Tests/WinForms.Render.Tests/WinForms.Render.Tests.csproj`
使用实际 GDI+ 离屏 Bitmap 验证双轴缩放、脏区裁剪、状态恢复和线程约束。
WinForms 示例已编译通过；这些测试不替代原生窗口的显示和 DPI 切换验收。

Wasm 使用显式启用的 Canvas2D 后端：

```csharp
await WasmRenderSurfaceHost.InitializeAsync();
await WasmRenderSurfaceHost.InitializeDrawingAsync();
provider.RegisterRenderSurfaces(() => new WasmRenderSurfaceHost(enableDrawing: true));
```

两个初始化方法都接受自定义模块 URL，子路径部署时分别指定 `render.js` 和 `drawing.js` 的地址。
默认构造函数不暴露 `IDrawingSurfaceFeature`；启用后第一次 BeginDraw 才调用 getContext('2d')。
同一 Canvas 已选择不兼容 context 时明确失败；此时不能靠 RetryRendering 切换 context 类型，需新建宿主。
选择 WebGL/WebGPU 的应用应继续使用默认宿主和自己的 renderer。

Canvas2D 会话保存/恢复状态、恢复双轴逻辑缩放和 source-over，清除阴影/滤镜/虚线影响，
用独立 Path2D 绘制与裁剪，不污染当前路径。颜色按 CSS RGBA 输出，不直接复用 Core 的 ARGB 十六进制文本。
帧返回时兜底结束会话；不能缓存上下文、嵌套会话或在绘制期间销毁宿主。
不允许外部代码在会话间遗留裁剪或在会话内混用原生 Canvas2D 状态操作。
当前每条指令跨一次 .NET↔JS 边界，尚未做命令批处理，不能据此推断复杂场景性能。

### Wasm / 浏览器

独立工程 `Source/Bridges/Mxui.Wasm.Render`，只依赖通用 Render，使用独立的 JavaScript 静态资源。
必须在创建控件前完成模块导入，再注册宿主：

```csharp
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering;

await WasmRenderSurfaceHost.InitializeAsync();
provider.RegisterRenderSurfaces(() => new WasmRenderSurfaceHost());
```

默认资源 URL 是 `/Mxui.Wasm.Render/render.js`；应用部署在子路径时显式传入正确 URL。
现有 Wasm ApplicationLifeCycle 仍负责导入普通 DOM 桥模块。只支持浏览器主线程，不支持 Worker/OffscreenCanvas。

`IWasmCanvasFeature.Canvas` 是借用的 HTMLCanvasElement JS 代理，默认宿主不调用 getContext；显式启用的 2D 后端会选择 Canvas2D。
renderer 自行选择 Canvas2D/WebGL/WebGPU 并提交；同一 Canvas 不能切换不兼容的 context 类型，切换引擎模式需创建新宿主。
不得 Dispose 借用代理、移除 Canvas、直接修改其 width/height 或转移为 OffscreenCanvas。
CSS 宽高保持逻辑像素，Canvas width/height 使用逻辑尺寸乘 DPR 向上取整；仅在实际变化时写入，
因为即使写入相同 width 也会清空绘图状态。renderer 必须在 Resize/Render 后恢复自己需要的 context 状态。

帧通过 requestAnimationFrame 请求并合并；document 隐藏、零尺寸、上下文丢失或 Dispose 时取消。
ResizeObserver、DOM MutationObserver、窗口 resize 和 DPR media query 跟踪布局与可见性。
外部 CSSOM 修改、未触发 DOM/resize 的媒体条件变化可显式调用 RefreshState；不检测所有视觉遮挡、
CSS 动画中的逐帧可见性或跨 shadow root 的祖先。当前每个宿主有一个文档级 mutation observer，
大量表面时应评估成本并考虑共享观察器。

DOM 移除是观察器异步检测，但 DOM 对象仍存活；Dispose 会先通知 Detach，再移除节点和释放代理。
WebGL/Canvas2D contextlost 会暂停并通知，恢复后增加 Generation；WebGL loss 会 preventDefault 允许恢复。
这不覆盖 WebGPU 的 device.lost，后者由具体 renderer 处理。丢失通知并不保证 GPU 资源在 Detach 时仍有效。

#### 浏览器示例

`Source/Samples/Render/RenderSurface.Wasm` 展示原生按钮、DrawingSurface 与 Viewport3D 的混排。
DrawingSurface 使用统一 DrawingRenderer 绘制基础图形、路径/图片画笔、单行 Unicode 文字、线性渐变与径向 R1/R2；
Viewport3D 保留直接 Canvas2D 诊断绘图，不代表实际三维场景。
按钮可以切换连续绘制、请求单次重绘、隐藏/移除表面并读取资源计数；两个画布用 DOM 诊断属性记录像素尺寸、DPR、Generation 和帧序号。

```shell
dotnet run --project Source/Samples/Render/RenderSurface.Wasm/RenderSurface.Wasm.csproj
```

StackPanel 尊重子视图的 DesiredSize，示例显式设置画布期望宽度 640，测量时受窗口宽度约束；
不设置宽度的表面没有固有内容宽度，会得到零宽度，不能依赖 StackPanel 自动拉伸。

未配置 HTTPS 开发证书时，可使用仅限本机的 HTTP 测试地址（PowerShell）：

```powershell
$env:ASPNETCORE_URLS = 'http://localhost:61582'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --no-launch-profile --project Source/Samples/Render/RenderSurface.Wasm/RenderSurface.Wasm.csproj
```

重新构建后应重启开发服务器并刷新页面；若浏览器仍请求旧指纹的程序集资源，清除该本地站点缓存，
或切换新的本地测试端口后重试。

2026-09-16 已完成内置 Chromium 浏览器中的 .NET↔JS 联调：模块加载、双画布首帧、
单次重绘、连续绘制启停及停止后帧数稳定、900/480 逻辑像素窗口重排。
默认 DPR 1.5 与视口覆盖后的约 1.0 均观察到像素缓冲区更新；像素尺寸采用向上取整，
浏览器返回略大于 1 的 DPR 时可能比逻辑尺寸多 1 像素。
后台标签页恢复、真实浏览器缩放、DOM 移除/重挂仍待专项实测。
Canvas2D 示例不验证 WebGL/WebGPU 设备和交换链，也不代表其他平台已完成运行验收。

统一 2D 后端也已在真实浏览器验证模块加载、基础图形、半透明色块及连续绘制启停。
新增 drawing.test.mjs 验证会话状态、双轴变换、独立路径、初始化失败恢复及 context 不兼容处理。

JS 逻辑回归测试：`node --test Source/Tests/Wasm.Render.Tests/render.test.mjs Source/Tests/Wasm.Render.Tests/drawing.test.mjs`。
这里使用 DOM/RAF 测试替身，验证合并、尺寸写入、取消、可见性、上下文恢复和资源清理；两个模块的
`getDiagnostics()` 还提供活动宿主、观察器、监听器、RAF、drawing session、staging Canvas 与 ImageData
计数。示例中的 “Snapshot resource diagnostics” 按钮用于浏览器压力检查。
它们不替代浏览器渲染、JSImport 封送与资源 URL 的实际访问验收。
Canvas 行为参考：[width 重置语义](https://developer.mozilla.org/en-US/docs/Web/API/HTMLCanvasElement/width)、
[上下文类型限制](https://developer.mozilla.org/en-US/docs/Web/API/HTMLCanvasElement/getContext)。

### GTK4

独立工程 `Source/Bridges/Mxui.GTK4.Render`，net10.0，通过现有 GTK4 桥使用 GirCore 0.8.1。

```csharp
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.GTK4.Rendering;

provider.RegisterRenderSurfaces(() => new Gtk4RenderSurfaceHost());
```

在 GTK 初始化后的 UI-loop 线程构造、操作及释放。与 GTK3 工程分开，不混用 GtkSharp/CairoSharp 类型。
首版为 DrawingArea 软件绘制目标，`IGtk4CairoFeature.Context` 只在 Render 期间借用，不得缓存或 Dispose。
GTK 已设置绘图坐标、缩放和裁剪；renderer 不再乘 Scale 或另行 Present。此宿主不提供 GL/GPU 上下文。

GTK4 宿主现已提供 `IDrawingSurfaceFeature`，可直接使用统一 `DrawingRenderer` 绘制实色矩形、
椭圆、线段和透明色。会话沿用 GTK 的逻辑变换及脏区裁剪，设置 source-over，
结束时恢复绘图状态和当前路径。GirCore 的路径副本通过 `Path.Handle.Dispose()` 释放，
不混用 GTK3 CairoSharp 类型，也不释放借用的 Context。
BeginDraw 只允许在 Render 内调用，禁止嵌套；原生回调退出时兜底释放遗漏的会话。
统一会话内不得混用原生 Cairo 操作，原有 GTK4 绘制阶段禁止修改 widget 的规则仍然有效。

`Source/Tests/GTK4.Render.Tests` 在测试入口调用 `Cairo.Module.Initialize()` 设置 GirCore 原生库解析，
无需启动 GTK 窗口。执行 `dotnet test Source/Tests/GTK4.Render.Tests/GTK4.Render.Tests.csproj`。
本机已通过真实 ImageSurface 离屏测试，覆盖双轴变换不重复缩放、裁剪、基本图形、透明合成、
路径/状态恢复、失效会话、参数与线程约束。测试仍需要可加载的原生 Cairo；
它不替代 Linux 桌面窗口、GTK4 draw_func 时序或 HiDPI 切换验收。

RequestFrame 注册一次性 widget tick，tick 仅 QueueDraw；原生 SetDrawFunc 回调兑现 Render。
空闲时不保留 tick，Map/Unmap 与 Realize/Unrealize 管理暂停及代次，resize/scale-factor 等状态变化更新尺寸。
布局通过 GTK4 桥的 `GtkViewLayout.ApplyFrame` 转交现有父容器能力登记表，尺寸仍为逻辑单位。
目标像素尺寸为实际 GetWidth/GetHeight 乘整数 ScaleFactor；不承诺它代表已分配 GPU 缓冲区，亦不检测窗口遮挡。

**GTK4 绘制阶段不能修改任何 widget 属性或触发布局。** renderer 生命周期/失败事件若在绘制回调中发生，
同样必须遵守此规则；需要修改 UI 时投递到后续主循环。宿主拒绝绘制期间 SetFrame/Dispose，
Render 内可 InvalidateVisual 请求下一帧。调用方仍需避免通过其他原生引用绕开这些限制。
Dispose 取消 tick、清除 draw_func，并使用保存的原始信号委托退订，最后卸下并释放 DrawingArea。

本机托管编译已通过；仍需 GTK4 原生环境验收：布局容器混排、HiDPI、隐藏/恢复、重新 realize、
按需 expose、连续重绘及释放后无回调。现有通用契约测试不等价于原生信号时序验证。
平台参考：[set_draw_func 的绘制限制](https://docs.gtk.org/gtk4/method.DrawingArea.set_draw_func.html)、
[tick 与重绘的关系](https://docs.gtk.org/gtk4/method.Widget.add_tick_callback.html)。

### GTK3

独立工程 `Source/Bridges/Mxui.GTK.Render`，netstandard2.0，依赖通用 Render 和现有 GTK 桥。

```csharp
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.GTK.Rendering;

// Gtk.Application.Init 之后，在运行 GTK 主循环的线程上注册和创建控件。
provider.RegisterRenderSurfaces(() => new GtkRenderSurfaceHost());
```

首版为 DrawingArea/Cairo 软件绘制宿主。`IGtkCairoFeature.Context` 只在 Render 内借用，
不得缓存或 Dispose；GTK 提供 dirty clip，宿主在 Windows 分数缩放下把 Core DIP 到 GTK
应用像素的变换应用一次，renderer 不应再次乘 Scale 或重置 clip。

GTK3 宿主同时提供 `IDrawingSurfaceFeature`，可以直接绑定统一 `DrawingRenderer`，
无需额外初始化或选择引擎。矩形、椭圆、实线和透明色使用 Cairo source-over；
保留宿主的坐标变换与 GTK 脏区裁剪，不重复乘 DPI。会话除了 Save/Restore，
还单独 CopyPath/AppendPath 恢复调用前路径，并释放自己的路径副本，不释放借用的 Context。
绘制期间禁止 SetFrame/Dispose，禁止嵌套会话；原生 Draw 返回时兜底结束遗漏的会话。
不要在统一绘图会话内混用原生 Cairo 操作。

新增 `Source/Tests/GTK.Render.Tests` 使用真实 Cairo ImageSurface 离屏测试：

```shell
dotnet test Source/Tests/GTK.Render.Tests/GTK.Render.Tests.csproj -p:SkipGtkInstall=true
```

本机已执行通过离屏测试，覆盖已有双轴变换、脏区裁剪、图形/透明合成、路径与状态恢复、
释放后访问和无效参数。这不等于 GTK 原生窗口、Linux 桌面及 HiDPI 切换已验收。
测试需要可加载的原生 Cairo；SkipGtkInstall 仅禁止自动下载 GTK，不提供原生库。
GTK4 使用独立的 GirCore Cairo 会话实现，同样支持统一 2D 接口，但不能复用 GTK3 原生类型。

宿主保存/恢复 Cairo 状态，GTK 负责最终呈现，renderer 不额外 Present。
Viewport3D 可以使用同一个叶子控件宿主，但此 feature 不提供 GPU/GL 上下文，不能直接绑定三维引擎。

SetFrame 通过 GTK 桥新增的 `GtkViewLayout.ApplyFrame` 转发给父容器的内部 GtkFrameHosts 登记表，
不公开内部容器接口，也不枚举 Fixed/Layout 类型。尺寸请求来自 Core DIP，GTK 桥换算成应用像素；
RenderSurfaceInfo 的 LogicalSize 与输入坐标反向换算为 DIP，目标物理像素由 Allocation × ScaleFactor 得到。
Realize 增加 Generation，Unrealize 的原生默认处理前同步 Detach。
Map/Unmap 控制暂停/恢复；scale-factor 通知与分配变化触发 Resize。窗口完全被其他窗口遮挡不作为暂停条件。

帧请求通过一次性 16ms GLib timeout 触发 QueueDraw，再在原生 Draw 内兑现。
原生 expose 也会重绘按需表面；该 Draw 消费尚未到期的定时请求，避免按需模式自行进入循环。
不承诺固定帧率或 vsync。Dispose 会取消 timeout、移除缩放通知并 Destroy/Dispose 原生控件。

本机使用以下命令验证托管编译，避免 GtkSharp 构建脚本自动下载安装原生运行库：

```shell
dotnet build Source/Bridges/Mxui.GTK.Render/Mxui.GTK.Render.csproj -p:SkipGtkInstall=true
```

仍需安装 GTK3/Cairo 的环境验收：Panel/StackPanel/Grid/Canvas 中的坐标、按需重绘与 expose、
隐藏/显示、realize/unrealize、HiDPI、连续帧退出和控件销毁。现有纯托管契约测试不替代这些原生验证。
平台绘制语义见 [Gtk.DrawingArea](https://docs.gtk.org/gtk3/class.DrawingArea.html) 与
[draw 信号](https://docs.gtk.org/gtk3/signal.Widget.draw.html)。

### macOS

独立工程 `Source/Bridges/Mxui.macOS.Render`，net10.0-macos，单向依赖通用 Render。

```csharp
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.macOS.Rendering;

provider.RegisterRenderSurfaces(() => new MacOSRenderSurfaceHost());
```

统一 2D 使用显式启用的 CoreGraphics 软件位图后端：

```csharp
provider.RegisterRenderSurfaces(() => new MacOSRenderSurfaceHost(enableDrawing: true));
var view = new DrawingSurface
{
    Width = 320, Height = 180,
    Renderer = new DrawingRenderer((context, info, frame) =>
    {
        context.FillRectangle(new Rect(info.LogicalSize), MicroSugar.Mxui.Media.Colors.White);
        // 非对称标记：红色应在左上，蓝色应在右下，用于真机确认方向。
        context.FillRectangle(new Rect(8, 8, 24, 12), MicroSugar.Mxui.Media.Colors.Red);
        context.FillEllipse(new Rect(info.LogicalSize.Width - 40, info.LogicalSize.Height - 32, 32, 24),
            MicroSugar.Mxui.Media.Colors.Blue);
    })
};
```

默认宿主不暴露 `IDrawingSurfaceFeature`，不会自行分配位图或 GPU 设备。
启用后每个会话创建透明的 sRGB 预乘 alpha RGBA 位图，支持实色矩形、椭圆、平端实线和 source-over 合成。
位图按 Info 的目标像素尺寸分配，绘图坐标在 bitmap context 内进行一次 Y 翻转和双轴缩放；
不额外修改 AppKit backing layer 或专用子图层的 GeometryFlipped。
会话结束生成 CGImage 快照，关闭隐式动画后更新专用子图层 Contents，图层持有显示图像；
位图上下文、临时颜色和图像代理由会话释放，失去 Surface 时清除 Contents，宿主销毁时卸下专用层。
应用不得移除或修改后端的专用子图层，也不应再次 Present。

BeginDraw 仅限 Render 回调，禁止嵌套会话、绘制中布局修改或销毁；帧退出时兜底结束遗漏会话。
每帧从透明开始，不保留上帧内容；异常退出可能提交部分内容，不提供回滚。
逐帧位图和快照分配有明显内存成本（基础位图约宽 × 高 × 4 字节），尚未实现缓冲复用或性能保证。
同 iOS 后端保持独立的平台编译类型，不增加通用 Render 对 Apple API 的依赖。

Windows 上已完成 macOS 库构建（零警告、零错误），尚未在 AppKit/CoreGraphics 原生环境运行。
Mac 验收需确认上述四角方向、Retina 缩放、透明叠加、隐藏恢复、关闭后重新显示、
跨窗口/跨屏重挂、绘图异常后的重试，以及连续渲染内存和销毁后图像释放。
构建通过和通用契约测试不能计作 macOS 原生绘图测试。

宿主是 IsFlipped=true 的 layer-backed NSView，与现有 AppKit 容器的左上原点坐标一致。
SetFrame 直接使用 points，不再次做 Y 轴换算；内部子层也不再额外设置 GeometryFlipped。
`IMacOSLayerFeature.ContainerLayer` 提供 renderer 专用的容器层；renderer 自行创建并管理子层、
设备、drawable 及 Present，Detach 时撤销其子层，不得删除或释放容器。
普通 CALayer 不等于 CAMetalLayer，不会自动创建 GPU 缓冲区或显示内容。

逻辑尺寸来自 Bounds，目标像素尺寸按所在窗口 BackingScaleFactor 向上取整。
跨屏 backing 变化触发 Resize；移出窗口前 Detach，重新挂载递增 Generation。
窗口关闭通知也会 Detach，因为关闭窗口不一定使它的 NSView 立即离开窗口。
保留的窗口再次显示时，在可见的 occlusion 通知中恢复表面；应用需显式 Dispose 不再使用的宿主。

帧时钟为主 run loop Common 模式的单次 NSTimer，间隔约 1/60 秒；
空闲、隐藏、最小化、完全遮挡或销毁时不保留定时请求。**这不是垂直同步，也不保证 60fps**。
不因窗口失去键盘焦点而停画，窗口可见性与焦点是两个不同状态。
宿主监听窗口通知和 ViewDidHide/ViewDidUnhide；外部修改祖先 AlphaValue 等不触发布局/通知的状态时，
需调用 RefreshState()，尤其是恢复显示时；不为此保留后台轮询。

Mac 验收项目：与原生控件混排、四角标记确认坐标方向、跨 Retina/非 Retina 屏幕、
最小化/还原与遮挡恢复、关闭后重新显示保留窗口、转移到其他窗口、连续渲染后 Dispose。
Windows 上已完成库工程编译；Objective-C 注册与实际图层显示仍需 Mac 验证。

平台参考：[窗口变更回调](https://developer.apple.com/documentation/appkit/nsview/viewwillmove(towindow:))、
[窗口遮挡状态通知](https://developer.apple.com/documentation/appkit/nswindow/didchangeocclusionstatenotification)。

### iOS

独立工程 `Source/Bridges/Mxui.iOS.Render`，net10.0-ios，最低 iOS 13，单向依赖通用 Render。

```csharp
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.iOS.Rendering;

provider.RegisterRenderSurfaces(() => new IOSRenderSurfaceHost());
```

统一 2D 软件位图后端通过 `new IOSRenderSurfaceHost(enableDrawing: true)` 显式启用，
随后可以使用通用 `DrawingRenderer`。默认构造不暴露 `IDrawingSurfaceFeature`，继续保留引擎中立的图层接入点。

首版使用 sRGB、预乘 alpha 的 CoreGraphics RGBA 位图；按 Info.PixelWidth/PixelHeight 分配，
使用双轴缩放并翻转一次 Y 轴，将统一接口的左上角逻辑坐标映射到位图。
每个会话从透明画面开始，不保留上一帧；支持矩形、椭圆、平端实线和 source-over 透明合成。
会话结束时生成 CGImage 快照，关闭隐式动画后写入专用子图层 Contents；图层保留图像，
会话释放自己的上下文、颜色及图像代理，失去 Surface 时清除旧 Contents。
宿主的原生容器层不转交给会话释放，应用也不得修改或移除软件后端的专用子图层。

仅能在 Render 内开始会话，禁止嵌套、绘制中 SetFrame/Dispose；回调退出时兜底结束遗漏的会话。
绘制异常仍可能提交部分图像，不是事务回滚；不要额外 Present。
每帧位图和快照会带来内存与复制成本，位图约为宽 × 高 × 4 字节，快照和合成可能增加峰值占用。
已检查分配尺寸算术溢出，但不承诺大表面或连续模式性能；缓存复用和 GPU 后端不在首版范围内。

本机 Windows 已完成 iOS 库构建（零警告、零错误），通用契约测试通过；
尚未在 CoreGraphics/UIKit 原生运行时执行绘图测试。
Mac/Xcode 验收需检查非对称四角标记确认 Y 方向、Retina/非整数逻辑尺寸、透明叠加、
连续模式内存稳定性、旋转、移除/重挂、异常恢复和销毁后旧图像释放。

在 UIKit 主线程创建及释放。原生目标为 UIView 中独立的 CALayer 容器，通过 `IIOSLayerFeature` 获取。
renderer 可以创建自己的图层（例如 CAMetalLayer）放入该容器，负责设备、drawable 尺寸、提交和 Present，
并在 Detach 中移除其图层、释放代次相关资源。容器本身不可释放或替换；普通 CALayer 不是 Metal drawable。
没有 renderer 时为空白表面，不会自动产生 2D/3D 图像。启用软件后端时，其专用子图层由宿主管理。

SetFrame 使用 UIKit points；窗口现有 `SafeAreaContentHost` 已处理安全区，宿主不重复扣减或平移。
像素目标为 Bounds 乘 TraitCollection.DisplayScale 向上取整；它是目标尺寸，并非已分配的 GPU 缓冲区。
iOS 17+ 使用 trait 注册监听缩放，较老版本通过 TraitCollectionDidChange 更新。
切换窗口前同步 Detach，再次挂载递增 Generation。隐藏和应用/所属场景失活只暂停帧请求，不主动释放设备。

CADisplayLink 在第一次请求时加入主 run loop 的 Common 模式，每次消费后暂停，下一次请求恢复同一个；取消、隐藏、换屏和释放时作废。
不保证固定帧率，也不强制选择刷新率或图形引擎。
自身 Hidden/Alpha、窗口显隐、布局及应用/场景通知会更新可见性。
**外部直接修改祖先 Hidden/Alpha 且不触发布局时，需在主线程调用宿主 RefreshState()**，
尤其是隐藏后恢复。按需模式不保留轮询；不检测窗口遮挡或最终合成后的像素可见性。

验收：直接作为 Window.Content 与嵌套 Panel 的安全区布局、旋转及缩放变化、
窗口移除/重挂、应用前后台与场景失活/激活、祖先隐藏恢复、Continuous 后销毁。
核对空闲时无帧回调、Detach 先于原生资源释放，以及重挂后 Generation 增加。
本机 Windows 已完成库工程编译；Objective-C 注册、模拟器/真机显示与 Metal 接入需要 Mac/Xcode 验证。

平台依据：[CADisplayLink](https://developer.apple.com/documentation/quartzcore/cadisplaylink)，
[UIView](https://developer.apple.com/documentation/uikit/uiview)。

### Android

独立工程 `Source/Bridges/Mxui.Android.Render`，目标 net10.0-android，最低 API 24，
依赖通用 Render 和现有 Android 桥，复用后者的布局与 DPI 规则；两者均不反向依赖 Android.Render。
公开类型命名空间为 `MicroSugar.Mxui.Android.Rendering`。
在 Activity 的 UI 线程上注册，显式传入当前 Activity，避免桥内部持有静态 Activity：

```csharp
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Android.Rendering;

provider.RegisterRenderSurfaces(() => new AndroidRenderSurfaceHost(this));
```

统一 2D 的软件 Canvas 后端需显式启用：

```csharp
provider.RegisterRenderSurfaces(() => new AndroidRenderSurfaceHost(this, enableDrawing: true));
var view = new DrawingSurface
{
    Width = 320, Height = 180,
    Renderer = new DrawingRenderer((context, info, frame) =>
    {
        // 必须每帧覆盖整个目标，不依赖上一帧缓冲区内容。
        context.FillRectangle(new Rect(info.LogicalSize), MicroSugar.Mxui.Media.Colors.White);
        context.FillEllipse(new Rect(20, 20, 80, 80), MicroSugar.Mxui.Media.Colors.Red);
    })
};
```

默认构造不暴露 `IDrawingSurfaceFeature`，保留原有 EGL/Vulkan 接入点；
显式启用后会话在 Render 内调用 Holder.LockCanvas，并在 Dispose 中 UnlockCanvasAndPost。
成功锁定后，即使初始化或业务绘制失败，也尝试解锁提交；这不是失败帧回滚，可能显示部分内容。
不释放借用的 Holder/Canvas。会话负责释放自己的 Paint，帧退出时兜底结束遗漏的会话。
禁止嵌套会话、绘制中修改布局或销毁宿主；业务不得额外锁定/提交或混用 GPU 生产者。

锁定使用全帧模式，不承诺缓冲内容保留，需每帧绘制完整不透明背景；透明色支持帧内 source-over，
不表示 SurfaceView 可与其他原生 View 任意透明混合。矩形、椭圆、线段采用逻辑坐标，
按实际锁定 Canvas 的宽高与逻辑尺寸之比映射，避免把 View density 当成实际缓冲区尺寸。
此实现是主线程同步软件绘制，不是 GPU 后端；锁定和提交可能阻塞 UI，尚未做性能保证。

当前已使用固定的 .NET 10 SDK 和 Android 引用程序集，对 Android Render 的宿主、会话、共享状态及文字布局
全部源文件完成独立 C# 编译，结果为零警告、零错误；仓库工程图构建仍会无诊断退出，不能据此记为完整 APK 构建。
尚未验证 Java 包装生成、APK 打包、JNI 调用和设备呈现。
设备验收还需覆盖首帧/连续帧、旋转与缓冲区尺寸变化、Surface 重建、绘图异常后的解锁、
后台恢复、透明色以及 Dispose 后无提交；不能将其他平台的离屏测试计作 Android 测试。

启用软件 Canvas 后，会话还提供 `ITextLayoutContext`。`Wrap` 由 `StaticLayout` 排版，`NoWrap` 保留显式段落；
行范围采用 .NET/Android 共同的 UTF-16 索引，布局可在同一宿主同一 Surface generation 的后续帧复用。
布局拥有并释放 `TextPaint`、`Typeface` 和 `StaticLayout`，外来宿主、过期 generation、错误后端和释放后绘制
都会明确抛出异常。Android 的字符省略与单词省略当前都映射为 `TextUtils.TruncateAt.End`，严格单词边界语义
属于部分支持；这些行为仍需设备或模拟器验证。

SetFrame 与普通控件共用 `MxuiPlatformCommands.ApplyFrame`，density 来自 `Dpi.Of`。
只有主 Activity 的内容根会平移 SafeAreaLeft/Top；普通容器内的子表面、Dialog、其他 Activity 不套用该偏移。
客户区尺寸已扣除系统栏，宿主只移动起点，不再次缩小尺寸；每次从 Core 原始矩形计算，不累加旧 margin。
同一逻辑矩形也会重新下发 LayoutParams，以反映新的 insets。窗口现有的 insets 回调仍负责触发重新布局。
原生 SurfaceChanged 的缓冲区像素尺寸保持独立，不能用安全区或 DPI 推算值覆盖。

安全区验收需分别将 DrawingSurface 直接作为 Window.Content、放入 Panel 内、以及放入 Dialog；
旋转或改变系统栏后检查仅第一种按所属主窗口偏移，且三者均没有重复缩小或累加偏移。

宿主使用 SurfaceView，renderer 在 Attach 中查询 `IAndroidSurfaceFeature`，从 Holder 获取 Surface。
SurfaceCreated 增加 Generation；随后 SurfaceChanged 提供实际缓冲区像素尺寸，非零后才附着 renderer。
逻辑尺寸来自 View 的布局像素除以 density，缓冲区尺寸来自 SurfaceChanged，不能用布局尺寸替代。
SurfaceDestroyed 返回前同步通知 Detach；renderer 必须在其中释放当前代次的 EGLSurface、Vulkan surface 等资源。
不要释放框架持有的 Java Surface，也不要把 Java Handle 当作 ANativeWindow 指针。

帧请求使用 Choreographer 的一次性回调；隐藏、窗口不可见或销毁时取消。
Callback2.SurfaceRedrawNeeded 会同步消费一次重绘，满足原生回调完成前更新内容的要求。
renderer 必须同步完成该次提交，不能把实际提交留到回调返回后；失败则按现有 RenderFailed/RetryRendering 契约处理。
默认宿主不创建 EGL/Vulkan 设备、不调用交换缓冲，也不锁定 Canvas；显式启用的统一 2D 会话会锁定软件 Canvas。
同一 Surface 只能有一个生产者，不能混用 Canvas 与 GPU 提交。

SurfaceView 是独立合成表面，不承诺与原生子控件任意交错排序、透明、裁剪或变换；
需要这些能力时另行实现 TextureView 宿主，不修改当前宿主的隐含行为。
Activity 暂停不等于窗口不可见（例如多窗口模式）；当前按 View/窗口可见性调度，而不是按焦点或 OnPause 停止。
需在 Activity 销毁前的主线程显式 Dispose 控件，并在 Activity 重建时重新注册使用新 Activity 的工厂。

验收：首次显示、旋转/重建、前后台切换、祖先 Gone/Visible、移除再挂载、连续重绘后销毁，
核对 Attach/Resize/Render/Detach 顺序、Generation、像素尺寸及销毁后无回调。
这些场景需 Android SDK 和设备/模拟器；仅使用 Mono.Android 引用程序集通过 C# 编译并不能验证 Java 包装生成、APK 构建或设备行为。

平台契约参考：[SurfaceHolder.Callback](https://developer.android.com/reference/android/view/SurfaceHolder.Callback)、
[Choreographer](https://developer.android.com/reference/android/view/Choreographer)。

### WinUI 验收步骤

统一 2D 的 WinUI 后端以原生 XAML 图形记录矩形、路径、图片和单行文字；段落 `TextLayout` 单独使用
Win2D `CanvasTextLayout` 对接 DirectWrite，以取得 XAML `TextBlock` 不公开的逐行 UTF-16 范围与基线：

```csharp
provider.RegisterRenderSurfaces(() => new WinUIRenderSurfaceHost(enableDrawing: true));
var view = new DrawingSurface
{
    Width = 320, Height = 180,
    Renderer = new DrawingRenderer((context, info, frame) =>
    {
        context.FillRectangle(new Rect(info.LogicalSize), MicroSugar.Mxui.Media.Colors.White);
        context.FillEllipse(new Rect(20, 20, 80, 60), MicroSugar.Mxui.Media.Colors.Red);
        context.DrawLine(new Point(140, 20), new Point(240, 100), MicroSugar.Mxui.Media.Colors.Blue, 4);
    })
};
```

默认构造仍仅提供原有交换链接入能力，不暴露 `IDrawingSurfaceFeature`。
启用 2D 的宿主在 `DrawingContentView` 没有显式渲染器装饰时默认使用原生 Win2D 整帧光栅路径，
以支持 blur/shadow 等整子树像素效果；应用显式传入的装饰优先，直接附着自建 renderer 时
仍需自行调用 `UseWin2DRender()`。下述 XAML Shape 会话能力描述适用于直接使用 `DrawingSurface`
或应用显式选择原会话的情况，其本身不支持整子树像素效果。
显式启用后每帧创建 Canvas 和 Rectangle/Ellipse/Line，保持指令顺序和 source-over 透明叠加，
通过逻辑边界裁剪，XAML 自行完成 DPI 缩放；不再次乘 CompositionScale。
线段使用平端点，端点转换到非负局部坐标后再定位图元，以支持负坐标与边缘裁剪。
这是一套立即式 API 到保留式 XAML 图形树的适配，不是 Direct2D/GPU 交换链实现。

`ITextLayoutContext` 创建的布局可以在同一宿主、同一 generation 的后续会话复用。宿主持有 `CanvasDevice`，
布局持有并释放 `CanvasTextLayout`；每次绘制按当前 CompositionScale 创建对应 DPI 的 `CanvasImageSource`，再作为
本帧 XAML `Image` 加入现有变换和裁剪作用域。字符与单词省略使用 DirectWrite 的不同 trimming 粒度。外来宿主、
过期 generation、错误后端、跨线程访问和释放后访问均明确拒绝。

会话结束将新 Canvas 加入 SwapChainPanel 并移除上一帧 Canvas；每帧从空图形树开始，不保留旧指令。
帧 Canvas 和图元不参与命中测试，宿主卸载或销毁时移除自己的 Canvas，不清空其他所有者的内容。
禁止嵌套会话、绘制中 SetFrame/Dispose；回调退出会结束遗漏会话。
异常退出可能显示部分指令，不提供回滚；应用不得修改后端 Canvas，也不要在此模式绑定交换链混合提交。
大量图元、每帧分配和 XAML 布局成本仍需性能评估；不承诺高频复杂场景表现。

本机已使用真实 WinUI/Win2D 引用程序集完成 WinUI Render 全部源文件编译，并运行逐段方向、补充平面 RTL、
Start/End 与方向固定省略的 DirectWrite 指标探针；
仓库工程图仍会无诊断退出，且尚未运行 WinUI 原生窗口验收。
需要在 XAML Application 中验证图形/透明度、水平/垂直/斜向与负坐标线段、逻辑边界裁剪、
不同 DPI、单次与连续重绘、文字布局、卸载重挂及旧帧/CanvasImageSource 回收。普通控制台不能直接替代 XAML 初始化环境。

需要在正常启动的 WinUI 应用中注册宿主并挂载控件；单独构造 XAML 控件的普通控制台不等价于 WinUI 运行环境。
使用记录 Attach / Resize / Render / Detach 的诊断 renderer（Attach 中查询 Panel feature）检查：

1. 首次挂载：Attach、Resize、Render；按需模式随后不持续调用 Render。
2. 改变窗口尺寸及跨不同 DPI 屏幕：Resize 得到新的逻辑尺寸、双轴缩放与像素尺寸。
3. 将祖先 Visibility 切换为 Collapsed 再恢复：隐藏时停止帧请求，恢复后重绘。
4. 移除控件再挂回：先 Detach，再以更大的 Generation 重新 Attach。
5. 切换 Continuous 并反复挂载/卸载，最后在 UI 线程 Dispose：不应残留帧回调。

无引擎时面板空白是预期结果；宿主编译和 Core 契约测试不能替代上述真实窗口与交换链验收。

平台契约参考：[CompositionTarget.Rendering](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.media.compositiontarget.rendering)、
[SwapChainPanel.CompositionScaleChanged](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.controls.swapchainpanel.compositionscalechanged)。

## 生命周期约定

所有表面、控制器与渲染器操作必须在宿主 UI 线程串行执行，不提供后台渲染线程。
不要从渲染器生命周期回调重入替换、销毁或重试；Render 内允许 InvalidateVisual 请求下一帧。
所有权为：Handler 拥有 Controller 和 Host，Host 拥有原生控件，调用方拥有 Renderer。

宿主必须异步兑现 RequestFrame，不得在该方法内同步触发 Frame；重复请求应合并。
StateChanged 包括尺寸、可见性、资源丢失和原生内容需要重画。
资源重建必须递增 Generation，旧代次能力不得继续使用。
尺寸快照包含逻辑尺寸、物理像素和缩放；同一状态复用 Info 实例，变化时替换。
隐藏与零像素尺寸停止帧请求但保留附着资源；表面失效或换代触发 Detach。

Attach 抛异常时由 renderer 清理部分初始化资源；后续 Resize/Render 异常会尝试 Detach，
记录 LastRenderError 并触发 RenderFailed。页面布局或绘制回调失败后，场景有新变化时才重试，同一帧的变化合并为一次。成功绘制后清空错误；窗口中没有故障表面且可见表面均已就绪时，窗口恢复为 Ready。设备丢失沿用有限次数的设备恢复流程，原生表面失败或窗口恢复失败时仍需显式调用 RetryRendering。
例外是显卡设备丢失（系统移除或重置设备）：窗口会自动重建设备并重画，不作为渲染错误上报；
30 秒内连续丢失超过 3 次才停止重试并照常上报。
失败事件处理器不应抛异常。应在 UI 生命周期中显式释放控件，不能依赖终结器清理原生资源。

## 后续边界

### 一致性回归（首批）

`Source/Tests/Shared/DrawingContextAssertions.cs` 以源码链接方式由 WinForms、GTK3、GTK4 测试共同使用，
针对真实绘图上下文执行相同的 NaN/Infinity、负尺寸、矩形边界溢出、非法线宽和零尺寸检查，
并确认参数异常后仍可继续绘制。WinForms 另验证无法表示的缩放值在修改 Graphics 前被拒绝。
这组测试检查 API 行为，不要求三个光栅器的抗锯齿像素完全一致。

`DrawingRenderer` 在绘图和会话 Dispose/提交同时失败时，以 AggregateException 保留两个异常，
InnerExceptions 顺序为绘图、结束会话；仅一个阶段失败时保留原异常，不重试 Dispose，以免重复提交。

跨平台业务应完整重画每一帧，不依赖上一帧的缓冲区内容；部分后端从透明画面开始，
软件 Surface 可能轮换缓冲区，而原生 Paint 后端还可能只收到脏区。
透明色表示帧内 source-over，不表示所有宿主都支持与原生控件任意透明混合。

本轮执行结果：通用 111、WinForms 7、GTK3 5、GTK4 6 项测试通过；
Apple、Android 和 WinUI 的原生窗口验收边界仍以各平台章节为准。

GPU 后端应新增类型化 feature 和相应平台宿主，明确设备、目标、同步及 Present 的唯一所有者。
当前软件 Paint 宿主不保证可直接替换成任意 GPU 引擎，也不保证原生控件与自绘内容可任意交错裁剪、透明合成或变换。

## GPU 字形布局的绘制校验

原生字形提供者通过可选 `IDrawingGlyphLayoutValidator.ValidateTextLayout` 校验后端、宿主、
surface generation、线程及释放状态。GL/GLES、Skia GPU 和 Metal 每次绘制（包括缓存命中与
不可见剔除）都会先校验；不能用编辑用的空选区查询替代绘制校验。省略号或部分可见行盒可正常
绘制，caret/range 几何仍允许按原有规则明确拒绝。这不会把软件绘制和 GPU 提交混在一起。
现有第三方 `IDrawingGlyphRasterizer` 不增加必需成员；没有实现新接口时保留旧的空范围校验。
需要支持独立于编辑几何的截断绘制时，提供者应实现该可选接口。

WinUI 与 WinUI Skia 示例的 `--gallery-startup-smoke` 可与已有 `--mode=...` 组合，验证完整应用
初始化、系统偏好、Typography/Input 原生导航调用、右侧自绘按钮响应及关闭。结果写入临时目录
`mxui-winui-gallery-startup-smoke.log`；必须有本次启动产生的 PASS，不能仅以进程退出 0 判断。
本轮 Windows GTK 窗口与 GL/Skia 像素回归已通过；完整 WinUI XAML 启动入口仍待运行确认，
详见 BACKLOG.md。
