# 注册绘制与 3D 后端

应用在平台入口用 `Use…` 选择绘制方式和 3D 后端，选择结果对整个应用生效。
Application 构造函数只负责业务初始化，不接收平台宿主、绘制装饰器或 3D Session 工厂。

## 使用方式

在平台入口引用需要的桥包，并导入该平台 Rendering / Rendering.Skia / GPU 桥命名空间。
以 WinForms 为例：

```csharp
using MicroSugar.Mxui;
using MicroSugar.Mxui.WinForms;
using MicroSugar.Mxui.WinForms.Rendering;
using MicroSugar.Mxui.WinForms.Rendering.Skia;

var builder = ApplicationBuilder.UseMxuiApp<App>()
    .UseWinForms() // UseWinform() 是同义入口：原生能力默认全部注册
    .UseRender();

// 根据应用配置选择；这些调用只声明，不创建 GPU 设备。
if (gpu) builder.UseNativeGPURender();
if (skia) builder.UseSkiaRender();
await builder.Build().RunAsync();
```

| NativeGPU | Skia | 选择 |
|---|---|---|
| 否 | 否 | 平台默认 2D |
| 是 | 否 | 原生 GPU 2D |
| 否 | 是 | Skia 软件绘制 |
| 是 | 是 | Skia GPU 绘制 |

`UseRender()` 只登记平台默认路线，不清除之前的 Skia/GPU 选择。
`UseSkiaRender().UseNativeGPURender()` 和反向调用选择同一路线。
仅引用 Skia 桥时，也可通过其 GPU 选择重载组合 UseNativeGPURender 与 UseSkiaRender，
无需为了选中 Skia GPU 而额外引用原生 2D 桥。
切换模式需要重启应用，不支持为已挂载的视图更换设备。

## 原生平台组合入口

`UseWinForms()`（兼容拼写 `UseWinform()`）、`UseWinUI()`、`UseGTK()`、`UseGTK4()`、
`UseAndroid()`、`UseIOS()`、`UseMacOS()`、`UseWasm()` 和 `UseHarmonyOS()` 默认注册本平台主桥提供的全部原生能力：
生命周期、原生控件 Handler、Dispatcher、屏幕、剪贴板、拖放、系统主题、系统 UI 偏好、
键盘、指针监控、外部打开、文件访问书签、原生文本和图片测量，以及正确的单／多窗口策略。
Wasm 没有文件访问书签实现，相关调用返回“不支持”；其他受系统限制的能力也会如实返回不支持。

“默认全部注册”不表示提前创建窗口、启动所有监听器或请求操作系统权限；各服务在需要时才启动。
Render、Skia、Vulkan、WebView、Media、打印、HotReload 等独立扩展要各自 Use，不由主桥引入可选库。

相同平台组合入口重复调用幂等。可以在它后面调用单项 Use 覆盖实现；再次调用相同组合入口不会覆盖该自定义实现。
同一 Builder 同时登记两个不同平台组合会明确报错。
如果只需要一部分能力，不调用组合入口，单独配置即可：

```csharp
builder.Use(() => new ApplicationLifeCycle())
    .UseViewHandler(() => new ViewHandlerProvider())
    .UseDispatcher<MxuiDispatcher>()
    .UseClipboard<ClipboardPlatform>();
```

浏览器精简接入使用 `UseWasmCore()` 注册 DOM 生命周期与主控件映射，再单独添加需要的能力。
绘制偏好策略（例如是否应用系统的减少动画偏好）由应用显式选择，组合入口只提供系统偏好的读取。

## 平台桥

- WinForms：Mxui.WinForms.Render / Render.Direct2D / Render.Win2D / Render.Skia。Direct2D 和 Win2D 都提供 `UseNativeGPURender()`，选用其中一个；`Mxui.Sdk` 单工程使用 Direct2D。
- WinUI：Mxui.WinUI.Render / Render.Win2D / Render.Skia。
- GTK3、GTK4：各自 Render / Render.OpenGL / Render.Skia，不能混用 GTK 主版本。
- Android：Render / Render.OpenGLES / Render.Skia。普通 NativeGPU 是 GLES；`UseHwuiRender()` 显式选择 HWUI，不能同时再选择 GLES。
- iOS、macOS：各自 Render / Render.Metal / Render.Skia。
- Wasm：Render / Render.WebGL2 / Render.Skia。`UseNativeGPURender()` 选择 WebGL2；两者组合选择 CanvasKit GPU。不提供 CanvasKit 软件路线，单独 UseSkiaRender 在 Build 报错，不会改用 Canvas2D。需要 CPU Skia 时使用扩展仓库的 Mxui.Wasm.Render.SkiaSoftware 和 `UseWasmSkiaSoftwareDrawing()`。DOM 呈现使用 Mxui.Wasm.Render.Dom 和 `UseDomRender()`，不能与 GPU 或 Skia 同时选择。
- HarmonyOS：Render / Render.OpenGLES，没有 Skia 桥。

WinUI 的平台默认绘制使用 Win2D，不代表强制 CPU 栅格化。
Skia 与 Vulkan 桥在 [mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions) 仓库；Wasm 的 CanvasKit 桥 Mxui.Wasm.Render.Skia 在本仓库。
GTK 由最终应用按目标 RID 配置 Skia/HarfBuzz 原生资产，框架公共模块不根据构建机器选择 Linux 包。

应用默认宿主只初始化最终被选择的绘制模块；离屏导出等显式注册的独立功能可额外初始化自己的模块、画布与缓存。
静态资源存在不等于创建了该模式的 context。
UseWasmDrawing / UseWasmWebGl2Drawing / UseWasmSkiaDrawing 是同一套注册的兼容入口。
低层 UseWasmRenderSurface 和 RegisterDrawingContentViews 等可用于显式自定义宿主。

## 3D 与 Vulkan

`UseRender3D()` 在对应平台 Render3D 桥中启用原生视口；`UseVulkanRender()` 在 Vulkan 桥中启用原生 Vulkan 视口。
两者同时登记时 Vulkan 胜出，与调用顺序无关。它们不改变 2D 模式。
`UseRender()` 不登记 Viewport3D，2D 和 3D 不会相互覆盖。

原生视口与绘制树内的 3D 合成是不同能力：普通 Vulkan 视口不能伪装成共享纹理 Session。
需要混合 2D/3D、后台队列、跨设备或明确互操作路径时，使用静态类型重载：

```csharp
builder.UseNativeGPURender(); // 已选择的 2D 消费端
builder.UseVulkanRender(new Render3DBackendRegistration(
    "MyApp:VulkanD3D11Composition",
    app => new VulkanD3D11Session(),
    app => RenderApplication.For(app).CreateHost(),
    renderer => renderer.UseGpu2DRender(),
    app => new VulkanD3D11Session()));
```

所需类型来自可选的 Render3D.Vulkan.Direct3D11 包；Skia GL/ANGLE、Metal 等引用相应的互操作包。
所有视口与绘制叶子各自创建 Session，不跨视图复用活跃会话。

原生 Render3D 桥还提供适用于所选原生／Skia GPU 消费端的默认 Session；普通软件绘制没有 GPU 合成能力。

`Render3DApplication.For(app).CreateView()` 为原生视口创建作者状态；
`CreateSession()` 用于纹理合成，未登记该能力时明确抛出 NotSupportedException。
DrawingViewport3D 在构造时捕获所属应用已登记的默认 Session 工厂，也可以通过 SessionFactory 局部覆盖。

## 第三方扩展与生命周期

- Core 的 `UseExtension<T>` 接收静态类型 `IApplicationBuilderExtension`。每次 Build 创建共享 App，调用其 `OnConfigureApplication` 提供默认配置，再依次应用外部入口的 UseExtension 配置回调；Compile 在原生服务／设备创建前验证并冻结配置，返回这次 Build 的注册动作。配置回调延迟到 Build，不能依赖在 Use 调用时立即执行；后端冲突和无效组合在 Build 报错，禁止回退。重复 Build 使用新的配置对象，软件／GPU 选择按应用隔离。
- ApplicationExtensionContext 只在装配期提供应用、Handler 和启动初始化注册入口。原生初始化通过 ApplicationInitialization 和其 cleanup 租期执行。
- Render 的 `UseRender(Action<RenderConfiguration>)` 是第三方桥入口。登记 RenderBackendRegistration，并设置 NativeGpu / Skia 选择即可。
- 同一模式同一稳定 Key 幂等；不同 Key 冲突时报错。自定义桥的 Key 必须包含影响创建行为的配置，不能用同一 Key 隐藏不同配置。
- Build 每次冻结独立快照；后续修改 Builder 不改变已经构建的应用。应用默认通过弱键表关联，不以静态变量保存“当前后端”。
- Host 工厂每次返回新实例，在视图挂载时调用；不能返回跨视图共享的 Host。Host 拥有自己的 native/GPU 资源。
- 默认装饰只在挂载/Renderer 变更时执行，不进入逐帧注册查找；DrawingContentView 的显式 RendererDecorator 优先。
- 软件模式不创建 GPU Host、队列或字形缓存；GPU 路线失败不隐式选择软件模式。可选包依赖由各桥持有，不引入 Core 反向引用、程序集扫描或反射构造。

UsePrinting、UseMedia、UseHotReload、UseFonts 等功能各自注册，服务生命周期互不合并。
