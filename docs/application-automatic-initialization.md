# 应用启动与自动初始化

`Use…` 声明功能及其环境依赖，`Build()` 装配并验证，`RunAsync()` 自动等待初始化。
应用不需要另外调用各功能的 `init` 方法。

初始化发生在 RunAsync 内、首个视图与原生消息循环之前，不在同步的 Use/Build 内执行异步加载。
没有独立的 PrepareAsync/BuildAsync；Build 之后仍不能提前创建依赖平台环境的控件。

## 启动顺序

1. Use 收集工厂与任务；包括 LifeCycle 的工厂，不在 Use 时构造它。
2. Build 创建无原生副作用的组件，收集 `IApplicationInitializationProvider`，验证依赖图，
   装配成功后才发布 SharedApplication。Application、LifeCycle、Handler Provider、Dispatcher、
   系统服务与控件能力实现均可声明初始化。被替换的控件能力工厂不构造、不初始化。
3. 执行 `BeforePlatform` 任务。
4. 执行 `LifeCycle.OnStarting()`，完成 DPI/GTK 等平台准备。
5. 执行 `AfterPlatform` 任务。
6. 按订阅需求启用平台服务监听，再调用应用 OnStarting、OnCreating。
7. 进入平台的 Blocking/Hosted 生命周期并调用 OnRunning。

AfterPlatform 不表示已创建窗口、已挂载 DOM 或已具备 GPU surface；依赖这些条件的工作
属于宿主创建/Attach 生命周期。文件对话框、消息框和窗口操作由 ViewHandler 处理。

## 扩展契约

Core 提供不可变的 `ApplicationInitialization`：Key、Stage、Dependencies、ConfigurationKey
以及延迟执行的异步委托。组件可实现可选 `IApplicationInitializationProvider`；Builder 通过
接口判断收集，不反射、不扫描程序集。

通常功能包的 Use 扩展在内部注册任务。必要时应用可直接注册：

```csharp
builder.UseInitialization(new ApplicationInitialization(
    "MyFeature.Environment",
    async (context, cancellation) =>
    {
        // 分配后及时 RegisterCleanup(lease)，再执行可能失败的步骤。
        await PrepareFeatureAsync(cancellation);
    },
    configurationKey: "my-feature-v1"));
```

同一阶段按依赖拓扑排序，独立任务保持声明顺序。缺依赖、环和跨阶段反向依赖在 Build 报错。
同一描述对象去重；不同对象只有在提供相同的非 null ConfigurationKey、阶段和依赖清单时
才视作等价。ConfigurationKey 是功能包对“配置相同、执行语义等价”的承诺，不是随意的标签。
不同配置同键不覆盖，直接报错；未提供等价标识的不同任务同键也报错。

请传入委托，不要传入已经创建的 Task：已有 Task 可能已经开始执行，不能当作延迟启动的任务。

## 线程、取消与资源归属

- 阻塞式平台的初始化、平台／应用 OnStarting、OnCreating，以及原生循环退出后的停止回调，
  使用内部临时托管续体队列，让 await 返回调用线程，保持 STA/UI 线程归属。队列自身不创建
  窗口、不运行原生 DoEvents，也不启动平台消息循环；退出该阶段时恢复原
  SynchronizationContext。通用 Dispatcher 不会把这个临时队列缓存成永久上下文。
- 原生循环外的初始化和生命周期回调不能等待原生 Dispatcher、窗口 Shown、用户点击或
  需要运行中消息循环的 GPU 操作。不得用 async void/未等待的后台任务逃离临时队列；
  依赖常驻消息循环的后台工作放在 OnRunning／运行中的显式异步操作内。
- Hosted 平台沿用宿主异步上下文；浏览器绝不使用同步等待。任务完成时校验线程归属；
  自行 ConfigureAwait(false) 后触碰 UI/JS 是实现方错误，不能把跨线程访问伪装为成功。
- Application 构造、Use 工厂和 GetInitializations 只装配/声明，不查询原生资源、不加载 JS、
  不创建窗口、不起监听。业务 OnStarting/OnCreating 要遵守平台的 UI 线程约束。
- `MxuiApplication.RunAsync(CancellationToken)` 可取消启动任务。
  进入消息循环后的取消不是退出请求，也不强杀忽略取消的初始化任务。
- `ApplicationInitializationContext.RegisterCleanup(IDisposable)` 纳管一次运行的资源。执行失败、
  取消、启动被拒、视图缺失和平台启动失败都会逆序释放；当前失败任务已登记的资源也释放。
  清理一个租期失败不会阻断其余清理，也不会替代最初的启动异常。
- 正常关闭时先停平台服务监听，再释放初始化租期，随后进行平台停止；Hosted 停止回调在
  第一个 await 前释放。重复或迟到的关闭回调不能释放下一次运行的资源。
- 租期清理为同步 IDisposable，兼容 netstandard2.0 与浏览器文档丢弃回调。共享 JS 模块不
  在应用停止时卸载，窗口/GPU 资源仍归对应宿主；不用模块初始化替代其 Dispose。

## Wasm 接入

```csharp
await ApplicationBuilder.UseMxuiApp<MyApp>()
    .UseWasm()
    .UseWasmDrawing()
    .UseViewHandler(() => new WebViewHandlerProvider()) // 可选 WebView，自动等待其模块
    .UseDispatcher<MxuiDispatcher>()
    .Build()
    .RunAsync();
```

上述示例需要相应 Wasm/Rendering 命名空间。模块 URL 参数可配置，用于非根路径部署。

| 入口 | 自动准备与映射 |
|---|---|
| UseWasm / Use(() => new Wasm.ApplicationLifeCycle()) | 基础 mxui.js；UseWasm 还装配 DOM Provider/单窗口声明 |
| UseWasmDrawing | render.js + Canvas2D drawing.js，注册 Render Handler |
| UseWasmWebGl2Drawing | render.js + WebGL2 gpu2d.js，GPU 绘制宿主 |
| UseWasmSkiaDrawing | render.js + skia-gpu.js，等待 CanvasKit initialize，Skia GPU 宿主 |
| UseWasmWebGl3D | render.js + webgl3d.js，只注册 Viewport3D Handler |
| UseWasmRenderModule / UseWasmRenderSurface | 仅公共模块 / 公共模块加自定义宿主映射 |
| Wasm WebViewHandlerProvider | mxui-webview.js |

三个 2D 后端的 Use 入口可以同时注册，启动时按选定的绘制模式使用其中一个。同一种模式注册了两个不同的后端时，Build 报错。
自定义多后端宿主应显式配置映射/任务。依赖基础 Wasm 的任务缺少该声明时在 Build 报错。
公开的 InitializeAsync 供非 Application 宿主使用，普通应用不需要手动调用。

## CanvasKit 构建依赖

构建 `Mxui.Wasm.Render.Skia` 不需要安装 Node/npm。
普通构建使用仅构建期的 Roslyn MSBuild 任务，读取 `package-lock.json` 的精确版本及
官方 registry URL，下载归档并核对 SHA-512 后，只解包 `canvaskit.js`、`canvaskit.wasm`
和 LICENSE 三个指定文件，再交给 StaticWebAssets 流程。构建任务不进入运行时程序集，
也不增加运行期/AOT 动态代码生成。

归档缓存保存在 IntermediateOutputPath 内，生成的 wwwroot/canvaskit 资源不提交到仓库。
缺失资源时自动恢复；已有有效增量输出时无需重复下载。设计时构建不执行恢复、不要求
生成的资源存在，避免资源工具失败连带影响 IntelliSense 的 Skia 命名空间与扩展方法。
首次普通构建需要访问官方 registry。离线环境可显式提供同一锁定版本的归档，校验要求相同：

```powershell
dotnet build Source/Bridges/Mxui.Wasm.Render.Skia/Mxui.Wasm.Render.Skia.csproj -p:CanvasKitPackageArchive="D:\packages\canvaskit-wasm-0.42.0.tgz"
```

恢复失败明确报告 MXUIWASM001，不静默跳过资源构建。离线/缓存包也必须满足同一 SHA-512；
路径穿越、链接冒充资源、重复资源和缺少必需文件均不得生成不完整资源集合。

## Wasm 开发宿主首页返回 404

应用的 runtimeconfig.template.json 缺少 `wasmHostProperties.mainAssembly`，而输出目录又含有
桥接程序集的静态资源清单时，开发宿主可能选中其他清单。这时服务已成功监听，但首页及脚本
全部返回 404。这不是 Use 初始化失败，浏览器还没有加载到入口脚本。
原因见 [.NET BrowserHost 源码](https://github.com/dotnet/runtime/blob/v10.0.0/src/mono/wasm/host/BrowserHost.cs#L118-L170)。

请在该文件中显式声明入口程序集：

```json
{
  "wasmHostProperties": {
    "mainAssembly": "RenderSample.Skia.Wasm.dll",
    "perHostConfig": [{ "name": "browser", "host": "browser" }]
  }
}
```

多个 Wasm 应用不要共用同一个输出目录，否则 boot 配置、`_framework` 和 runArgs 会互相覆盖。
修改后停止旧的调试会话，重新生成再启动。

## 在启动回调中使用 await

OnStarting、OnCreating 和消息循环退出后的关闭回调与初始化任务一样，由临时托管续体队列保护。
因此入口同步等待 RunAsync 时，这些回调里仍可以 `await` 文件读写等异步操作，续体会回到原来的 UI 线程。
例如在 OnCreating 创建窗口后调用 `await app.GetPersistence().CheckpointAsync()`。

进入原生消息循环前会恢复原来的 SynchronizationContext。运行中的 UI 调度以及 Hosted／浏览器的异步行为不受影响。

## 相关文档

登录窗口切换到主窗口、移动端和 Wasm 更换根内容，见 [应用级主窗口交接](application-main-view-navigation.md)。
