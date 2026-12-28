# DrawingImageView 图片控件

`DrawingImageView` 是自绘图片控件，没有 `IViewHandler`；它的 `IDrawingImageView` 接口在 Core。
来源、缩放与采样分别使用 Core 的 `ImageSource`、`ImageStretch`、`ImageSampling`。解码后的不可变 RGBA 图 `DrawingImage`、`IDrawingImageSourceLoader` 和绘制会话位于 Render，Core 不包含像素资源。

## 加载器

场景默认使用应用注册的加载器；没有注册时，用系统的解码器。可用 `DrawingScene.ImageSourceLoader` 为整个场景更换，也可用控件的 `SourceLoader` 单独更换。

- 可选的 `Mxui.Imaging.SimdCodecs` 提供托管解码器，在应用配置中调用 `UseSimdCodecsImaging()`。格式、AOT、尺寸与动画边界见[适配说明](https://github.com/MicroSugarDeveloperOrg/mxui-extensions/blob/main/Source/Core/Mxui.Imaging.SimdCodecs/README.md)。
- 可选的 `SkiaRender` 提供 `SkiaDrawingImageSourceLoader`，可用于 AOT，不需要让 Skia 常驻默认 Render。
- `AssetDrawingImageSourceLoader` 包裹任意编码图解码器，由平台桥提供资产流，不接触 Native 控件映射。

各平台的资产加载器从下列入口获取，再设置给场景：

| 平台 | 入口 | 资产位置 |
| --- | --- | --- |
| Android | `AndroidDrawingAssetLoader.Create(context, decoder)` | APK 的 `AssetManager`，去掉资源名首段 |
| iOS | `IOSDrawingAssetLoader.Create(decoder)` | `NSBundle.MainBundle.ResourcePath` |
| macOS | `MacOSDrawingAssetLoader.Create(decoder)` | `NSBundle.MainBundle.ResourcePath` |
| Wasm | `WasmDrawingAssetLoader.Create(decoder)` | 按站点根 URL 异步获取，仅支持异步模式 |

资源名须是工程 `Link` 的相对名，不接受绝对路径或 `..` 跳转。
资产适配层拥有并释放它打开的资产流，但不拥有传入的来源流或解码器。加载器和来源流均由调用方拥有，控件不 Dispose 它们。

## 来源的声明

`ImageSource.FromBytes` 在入口复制编码字节，`Bytes` 只返回副本。调用方随后修改输入数组或读取到的副本不会影响缓存，代价是每次多一次拷贝。

XAML 源值写 `asset:assets/photo.png` 或 `file:/path/photo.png`；CSS 写 `source: asset("assets/photo.png")` 或 `source: file("/path/photo.png")`。
编译器生成静态 `ImageSource.FromAsset/FromFile` 调用，不在运行时解析 XAML/CSS，也不隐式下载 URL。

加载器不属于样式值：XAML 可将 `DrawingScene.ImageSourceLoader` 注册为对象属性，通过 `{BorrowedObject imageLoader}` 显式注入宿主提供的 `IDrawingImageSourceLoader`；CSS 不设置加载服务。

## 同步与异步加载

默认在首次测量时同步加载，并按解码后的像素自然尺寸确定期望大小；来源或有效加载器变化会重新测量、重新解码，`Stretch`/`Sampling` 变化不重新解码。
同步加载失败不缓存失败结果，可修复后重试。`ReleaseDrawingResources()` 不清掉解码图；卸载后重新挂到同一加载器时也复用已完成的图，各平台会话自行管理短期原生纹理缓存。

`LoadAsynchronously=true` 是非阻塞模式，默认 `false`。它要求加载器实现 `IAsyncDrawingImageSourceLoader.LoadAsync(ImageSource, CancellationToken)`。

- 异步请求进行时控件按空图测量/绘制；完成后经 `LoadDispatcher` 或应用的 UI dispatcher 提交并重新测量。独立于应用创建控件时必须显式提供 UI dispatcher。
- `LoadTask` 在 UI 状态提交后完成且不以异常结束；失败保存在 `LoadError`。同一来源/加载器不自动重试，调用 `RetryLoad()` 可重试。
- `LoadState`（Empty/Loading/Ready/Failed）、`LoadStateChanged`、`LoadError` 可供显示加载/失败 UI，异步状态只在 UI dispatcher 提交。
- 取消、来源或加载器切换、场景更换、离树及销毁都会使旧请求失效；即使加载器不及时响应取消，迟到的结果也不能覆盖新来源。
- 离树会取消进行中的请求，但保留已经解码的不可变像素；重新挂入时按来源与加载器身份决定复用或重载。
- 取消是协作式的，已开始的解码可能仍会结束。**读取期间不要修改或复用同一来源流。** 流是一次性来源；失败后重试流时，应先将其位置复位或换新流。

小图可以使用默认的同步加载；大图应设置 `LoadAsynchronously=true`。
`SynchronousDecodeLimitBytes` 设置同步编码字节上限，默认 0 表示不限制；开启上限时，未知长度的流拒绝同步加载。它不会在 `Measure` 时改用后台线程。

## 解码尺寸

`DecodePixelWidth/DecodePixelHeight` 限制解码尺寸，0 表示该轴无限制，需要加载器支持 `ISizedDrawingImageSourceLoader`。
尺寸限制保持长宽比并减少最终驻留像素，但解码器仍可能临时分配完整源帧，不保证降低峰值解码内存。

Skia 的限尺寸读取先向 `SKCodec` 查询支持的较小尺寸，再尝试直接解码到该尺寸；仅当尺寸不小于目标时使用，之后按需做一次余量缩放。
JPEG 等格式不必先分配完整像素位图；不能缩放的编码器（可能包括 PNG）仍先完整解码再缩图。

## 场景缓存

每个 `DrawingScene` 提供默认 64 MiB 的 `ImageCache`，多个图片控件可按“加载器身份、`ImageSource` 值、解码尺寸上限”共享不可变 RGBA。
预算统计解码 RGBA 及字节源键的编码字节，按 FIFO 驱逐，场景销毁时清空；不缓存一次性 `Stream`。

缓存也按上述键合并进行中的异步加载：等价字节源、同一加载器和尺寸上限只调用一次加载器。每个控件持有独立订阅；
一个控件改源、离树或销毁只释放自己的订阅，最后一个订阅释放才向加载器请求取消。失败不会缓存，可明确重试。`Stream` 不参与共享。

**文件或资产原位变更后**，由宿主调用 `ImageCache.Clear()`，框架不监视文件。`Clear()` 使旧请求不能回填缓存，但不会强制取消仍在等待的控件；
已经持有旧图像的控件还需调用 `RetryLoad()`。

`IDrawingImageResourceHost` 位于 Render 层，继承 Core 的 `IDrawingScene`，约定场景级加载器、共享缓存和加载器变更通知。`DrawingScene` 实现它，`DrawingImageView` 通过此接口获取服务。
具有本地加载器的图片也可能借用场景缓存的异步加载租约，换场景时会释放旧租约。

## 绘制

绘制使用 Core `ImageProjection` 的 `None`/`Fill`/`Uniform`/`UniformToFill` 几何，始终裁到图片控件盒内。
默认线性采样；请求最近邻而后端不具备 `IImageSamplingDrawingContext` 时抛出错误。所有内置 2D 会话均支持图像采样。

## 无障碍

`DrawingImageView.AlternativeText` 是信息性图片的无障碍名称；没有非空替代文字的图片默认不进入语义树，`IsDecorative=true` 则即使设置了文字也明确隐藏。
出现于语义树中的图片角色为 Image，没有按钮点击动作或键盘焦点。各平台的语义桥将它映射为该平台的图片角色。

## 默认手势、命令、交互、请求事件

图片聚焦时 Enter／Space 触发 ShowPreview。预览视口可分别修改 DrawingControlDrag 平移和 ZoomWheel 滚轮缩放。详见[常规控件输入清单和替换示例](control-gestures.md)。

## 限制

控件不支持 URL/网络图片下载、GIF/视频动画帧、色彩管理。图片管线及动画控件见[图片、应用操作历史与国际化](application-services.md)。
