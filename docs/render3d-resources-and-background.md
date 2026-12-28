# 3D 资源、后台绘制与透明拾取

本文说明 3D 网格和图片怎样驻留在 GPU、怎样更新，透明材质和拾取的规则，以及怎样把 3D 绘制放到后台。

3D 会话默认在 UI 线程按顺序绘制。后台绘制要显式选择，不可用时抛出异常，不会自动退回前台。普通 2D 绘制与软件模式不使用这些原生缓存。

`DrawingViewport3D`、Skia 后端和 `RenderSample.3D.*` 示例在 [mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions) 仓库。

## 各后端的后台绘制方式

所有后端都支持不可变网格与图片的驻留、动态替换和透明材质。后台绘制的方式不同：

| 后端／宿主 | 后台绘制 |
|---|---|
| D3D11／Windows | 同设备的 deferred context 录制，UI 的 immediate context 执行。不是第二条硬件队列 |
| WinUI／Win2D D3D11 | 借用 CanvasDevice，后台录制，在 UI 的 CanvasDevice lock 内执行 |
| 原生 GL／GLES（GTK3、GTK4、Android） | `TriangleSurfaceSession`：WGL、EGL 或 GLX 共享 context，worker 有独立的 drawable／FBO／VAO，双向 GLsync。GLX 使用 surfaceless worker |
| Skia GL／GLES | WGL、原生 EGL、GLX 可用。ANGLE 只在 WinUI 的 Skia GPU 宿主上可用。UI 的 GRContext 不进入 worker |
| Metal／Skia Metal（iOS、macOS） | `TriangleSurfaceSession`：同设备的独立 worker 队列，用 shared event 双向依赖 |
| Wasm 原生 3D／WebGL2 | Worker 独占 OffscreenCanvas、绘制目标及呈现，单 worker 有序队列 |
| Wasm GPU 2D／CanvasKit 混合 3D | Worker 有独立 context，生成 ImageBitmap 快照，UI 导入有界的 3D 区域。不传递 WebGL texture |

## 资源身份与更新

`GpuTextureData.ResourceId` 与 `GpuTriangleBatch.GeometryId` 标识构造时拷贝的不可变数据。改变姿态和纹理保留几何身份；替换几何获得新身份。**不要绕过只读内存契约修改底层数组**，要更新就创建新对象。

```csharp
var posed = mesh.WithWorld(newWorld);      // 同一 GeometryId，不重复上传顶点／索引
var textured = posed.WithTexture(image);  // 只上传新的 ResourceId
var updated = textured.WithGeometry(vertices, indices); // 新几何身份，纹理仍可复用
```

GPU 资源属于其 pipeline，不属于 CPU model。不可变资源可以在原生命令仍引用它时退出缓存；原生 API 负责已提交命令的引用存活，不会覆盖仍在使用的旧 buffer。上传失败时回滚部分分配，不计为成功上传。

### 缓存预算

- 几何和图片各用一个 LRU 缓存：每类最多 1024 个资源、32 MiB，合计最多 64 MiB。默认白图片也计入图片缓存。
- color＋depth 输出目标另外受宿主与 viewport 预算约束。
- 预算不包括驱动内部、managed 对象、Skia 自身缓存与常量上传的开销。
- 缓存按 pipeline、实际 device generation 或 WebGL context 隔离。同设备的尺寸变化可保留 pipeline；换设备、脱离或销毁时释放缓存。丢失的 GL context 只放弃旧名字，不对新 context 删除旧对象。

### 诊断

`IRender3DSession.Diagnostics.MeshUploads`／`IGpuMeshDiagnosticsFeature.MeshDiagnostics` 提供几何与图片上传次数、payload 字节、命中、逐出和驻留量，以及 CPU decode／upload／encode 耗时。后台 session 发布一份 worker 指标快照。

原生 typed batch 没有解码阶段。浏览器的 decode 包含数据解析、校验与排序，upload 包含 typed array／图片解码和原生上传调用。这些都不是 GPU 完成时间，不能由 CPU encode 推断硬件耗时。

### 浏览器的数据传递

缓存只减少重复的 GPU 上传，不减少 .NET 到 JS 的数据传递。基础网格的顶点、索引和 base64 图片每次随 JSON 发送，身份字段用十进制字符串，避免 JavaScript 数字精度丢失。JS 检查缓存及同包内的身份冲突。没有身份的数据包走 streaming 路径。场景提交（`GpuScene3DSubmission`）使用二进制数据包 `GpuScene3DBinaryPacket`。

## 透明绘制

`GpuMeshAlphaMode.Opaque` 是不透明绘制。`Blend` 允许 tint.W 为 0..1，存活 fragment 的 alpha 为纹理 alpha × 顶点 alpha × tint alpha，按 premultiplied 输出混合。

先画 opaque／cutout 并写深度，再按模型包围盒中心的投影深度，稳定地从远到近画 Blend：深度测试保留，深度写入关闭。`AlphaCutoff` 对两种模式都有效。

模型中心排序不保证交叉模型、凹透明面或单网格内部三角形的正确顺序。不支持顺序无关透明（OIT）或逐三角形透明排序。

## 拾取

`ModelGeometry3D.TryPick(..., MeshPickOptions, ...)` 返回最近的双面三角形，包括模型、对象／三角形编号、距离、世界位置、法线、重心和 UV。

- **材质过滤**：默认启用，Blend 的最小可拾取 alpha 为 0.01。`evaluateMaterial: false` 获取纯几何命中。alpha 按源 RGBA8 top-left UV、bilinear clamp-to-edge 采样，与基础 shader 对齐，不模拟 mipmap 或自定义 shader。
- **裁剪**：传入 ViewProjection 时按标准 clip volume 过滤命中点：W>0、-W≤X/Y≤W、0≤Z≤W。`MaximumDistance` 限制沿世界单位射线的距离。`DrawingViewport3D` 传入当前相机矩阵，点击透明孔洞可命中后方模型。
- **含义**：结果是最近的可拾取表面，不是多个半透明 fragment 混合后唯一的视觉贡献者。
- **非均匀缩放**：保持世界距离参数，不把变换后的局部方向再次归一化。

拾取使用几何空间 BVH，按 GeometryId 复用，姿态和材质更新不重建。全局 LRU 最多 32 棵树、32 MiB（包含保留的源顶点／索引数据），超预算的树只用于当前查询。叶子最多 8 个三角形。首次拾取可能有 CPU 构树成本。

## 启用后台绘制

构造会话时传入把回调投递到所属 UI／surface 线程的 `postToUi`。**不能在 worker 中直接执行这个回调。**

| 平台 | 写法 |
|---|---|
| Windows D3D11 | `new Direct3D11Session(dispatchToOwner: postToUi)` |
| WinUI | `new WinUIDirect3D11Session(dispatchToOwner: postToUi)` |
| GL、Metal 和 Skia 的 GPU 2D 宿主 | `new TriangleSurfaceSession(dispatchToOwner: postToUi)` |
| Wasm 原生 3D | `.UseWasmWorkerWebGl3D()` 配合 `WasmWebGl3DSession` |
| Wasm GPU 2D／CanvasKit | `new TriangleSurfaceSession(postToUi, GpuTriangleBackgroundTransport.CopiedFrame)` |

宿主没有 `IGpuBackgroundTriangleSurfaceFeature` 时抛出 `NotSupportedException`。复制式传输要求宿主实现 `IGpuTriangleTransferSurfaceFeature`。不传 dispatcher 的构造函数保持前台执行。

### 共同规则

- Task 完成只表示 CPU 录制或提交结束，不代表 GPU 完成，也不授权 worker 发布结果。
- 最多持有两份尚未释放的录制结果。忙时保留最后一帧，场景和相机变化合并到下一次提交。
- 旧 generation、其他设备、其他目标及重复执行的结果都会被拒绝。
- 正常 Render 不等待 GPU fence。设备和队列的 owner 必须晚于相应 session 释放。

`IDeferredGpuSurfaceInteropFeature` 是宿主声明的能力，表示 native producer 的挂载、resize 和换设备必须在实际 GPU drawing callback 内进行。`GpuSurfaceRenderer` 在该回调内查询真实设备，同时检查包装器引用与 DeviceId。仅有 GPU 2D 绘图能力不代表支持纹理 interop。Metal、Android 和 GTK3／GTK4 的 GPU 2D 宿主，以及 WinForms 的 Skia GPU 宿主声明了这个能力。

### D3D11

worker 拥有同设备的 deferred context、pipeline 和缓存，只传递已 AddRef 的原生 texture 与不可变场景快照。UI 持有原 write scope，通过目标和 generation 校验后执行 command list，再 Publish。worker 不访问 UI 的 immediate context 或 `GpuSurfaceLease`。原生 COM 引用允许直接取消 UI 目标，由 worker 清理旧结果。

### Metal

- **同步顺序**：消费队列 signal 先前的读取完成，worker wait 后写入并 signal 写入完成，消费队列再 wait 后采样。
- **提交门控**：原生 Metal 2D frame 尚未 commit 时，依赖放入该 command buffer。后台命令只有在消费 frame 实际提交后才 commit；frame 丢弃时取消后台命令，并使对应输出失效。`GpuDeferredSubmissionGate` 覆盖 CPU 录制和 frame 提交的两种先后顺序。
- **Skia Metal**：先提交已有 Skia 命令，再插入依赖，worker 不使用 UI 的 Skia context。
- **容量**：最多两份结果和两条 GPU 未完成命令，completion handler 释放容量。原生 GPU 错误反馈到 session。
- **尺寸变化和脱离**：只排空有界的 CPU 录制，确保借用的 managed texture wrapper 尚未释放。
- 首次设备创建、3D session 挂载和纹理分配推迟到 MTKView 绘制回调。完成回调经平台 dispatcher 投递到 UI 线程。

### GL／GLES

`OpenGlDrawingBackend` 与 `SkiaGlDrawingBackend` 实现 `IGpuBackgroundTriangleSurfaceFeature`。第一次提交必须在 consumer context 为 current 的 UI 回调中发生。

- **同步**：consumer 先 flush 自己的采样命令，再 FenceSync + Flush；producer WaitSync 后向共享颜色纹理绘制，并 FenceSync + Flush；`Complete` 在原 consumer context、原 write scope 上 WaitSync 后才允许 Publish。两端都用服务器等待，没有 CPU fence wait、glFinish 或逐帧回读。参见 [Khronos 同步规则](https://wikis.khronos.org/opengl/Sync_Object)与 [WGL share-context 契约](https://registry.khronos.org/OpenGL/extensions/ARB/WGL_ARB_create_context.txt)。
- **所有权**：VAO／FBO 属于 context，不能交给另一个 context。FBO 按任务创建、在 worker 删除，VAO 由 worker pipeline 独占，共享颜色纹理和深度 renderbuffer 由 consumer lease 所有。
- **释放**：结果可跨 CPU 线程 Dispose，GLsync 由 worker 删除。关闭时先结束并等待有界的 CPU 录制，再释放 consumer targets/context，不等待 GPU 完成。窗口 resize／detach 前先按 `TriangleSurfaceSession` 的 Clear 契约排空 CPU 任务。
- **没有 GPU 未完成数量的上限**，只限制 CPU 录制与持有的结果数量。

### Linux GLX

优先检查当前的 `libGLX.so.0`，兼容旧的 `libGL.so.1`。没有 GLX context 时走 EGL／Wayland 路径。

- 框架读取当前的 Display、context、screen 和 FBConfig ID，以该 context 创建直接共享的 peer。peer 在 UI 捕获时创建，worker 首次绑定后拥有它。
- worker 使用 surfaceless context，只操作自己的 FBO／VAO，不改变 GTK 的默认 framebuffer。这依赖 GLX_ARB_create_context 在 GL 3.0+ 允许 draw/read 均为 None；GLES profile 另要求 GLX_EXT_create_context_es2_profile。参见 [GLX_ARB_create_context](https://registry.khronos.org/OpenGL/extensions/ARB/GLX_ARB_create_context.txt) 和 [GLX ES profile](https://registry.khronos.org/OpenGL/extensions/EXT/GLX_EXT_create_context_es2_profile.txt)。
- 创建和绑定时锁住 Display 并同步检查 X error，把本线程、本 Display 的失败转换为异常，其他错误交给原 toolkit handler。XSetErrorHandler 是进程全局的，**GTK 或应用不得在这段时间内并发替换 X error handler**。
- worker 只删除自己的 context 和库引用，不调用 XCloseDisplay，不销毁 source context。
- GTK3／GTK4 的 `ApplicationLifeCycle` 在进入 GTK 前调用 XInitThreads。失败时 GLX 后台明确拒绝，软件和默认前台仍可启动。没有 X11 的 Wayland 环境不受影响。
- **自己提前初始化 GTK／Xlib 的宿主**，必须保证 XInitThreads 是首次 Xlib 调用，框架无法事后补救。要求见 [Xlib 线程规范](https://xorg.freedesktop.org/archive/current/doc/libX11/libX11/libX11.html#Using_Xlib_with_Threads)。

缺少 GLX profile、直接 context 或 Xlib 线程支持时明确失败，不会更改 GTK 的显示系统、驱动或绘制模式。

### ANGLE

ANGLE 默认拒绝后台绘制，抛出 `NotSupportedException`，消息包含 ANGLE 的 vendor／version 和原因。拒绝时不创建 worker，也不影响当前 context 和前台绘制。

只有宿主在第一次后台提交前通过 `SkiaGlDrawingBackend.ConfigureBackgroundContext` 提供 `IGlWorkerContext` 时才能使用。WinUI 的 Skia GPU 宿主提供了它：worker 与 UI 轮流占用 ANGLE，两边的 context 不会同时为 current。

原因：[EGL_ANGLE_context_virtualization](https://chromium.googlesource.com/experimental/angle/angle/+/a913c254758f584bf7ad876407acc861ec790592/extensions/EGL_ANGLE_context_virtualization.txt) 把不同线程同时 current 同一 virtualization group 列为未定义行为，也不能对已有 context 查询该属性。**不要只检查扩展字符串或添加 GLsync 就解除这个限制**，并发的共享 context 会使原生绘制崩溃。

### Wasm Worker

这是 JavaScript module Worker，不要求 .NET 多线程、SharedArrayBuffer 或 AOT。普通 `.UseWasmWebGl3D()` 不受影响。

- **分工**：一个 DOM canvas 只转移一次。Worker 独占一个 WebGL2 context、所有纹理／FBO／VAO、缓存与呈现队列，并修改 OffscreenCanvas 的宽高。主线程处理布局、输入、相机与场景序列化，计算 CSS size、DPR 和可用性。
- **代理身份**：`WasmWebGlSurfaceResource.Target` 在此模式是代理身份，不能作为 WebGLTexture 导入其他 canvas 或 CanvasKit。
- **切换模式**：软件、前台 WebGL 和 Worker 之间切换必须新建 host／canvas。已转移的 canvas 不能再选择另一种 context，也不能在 placeholder canvas 上重设尺寸，见 [HTML 转移契约](https://html.spec.whatwg.org/multipage/canvas.html#dom-canvas-transfercontroltooffscreen-dev)。
- **发布**：主线程仅在原 host、原目标、原 epoch 仍存活时发布，呈现发送到同一 Worker 队列。这是单 context 的有序队列，不是跨 WebGL context 的 fence 或共享 texture。
- **尺寸变化和脱离**：取消 CPU write scope，后续释放命令排在已发送的 draw 后面。旧回复只清理、不发布，不阻塞 UI。
- **输出预算**：默认两张输出目标，最多三张，RGBA＋depth 合计 64 MiB。没有 GPU 未完成数量的上限。
- **隐藏或脱离**：释放所有输出与 pipeline，保留一个空闲 Worker/context，以便复用已转移的 canvas。没有计时器或持续的 RAF。
- **context loss**：Worker 通知 DOM 宿主，丢弃旧代，恢复后新建逻辑设备。
- **关闭**：Worker 清理原生对象后应答，再 terminate；Worker 没有响应时 5 秒后强制终止。模块、驱动或能力失败时明确报错。

复制式传输只复制有界的 3D 输出区域，但生成和导入 ImageBitmap 可能产生浏览器内部的复制或同步，没有零复制或独立硬件队列的保证。

## 示例的启动参数

| 示例 | 参数 | 执行路径 |
| --- | --- | --- |
| `RenderSample.3D.WinForms`、`RenderSample.3D.WinUI` | `--background3d` | D3D11 后台录制 |
| `RenderSample.3D.WinUI` | `--skia-background3d` | Skia ANGLE 后台 |
| `RenderSample.3D.GTK`、`RenderSample.3D.GTK4` | `--background3d` | 原生 GL 后台 |
| 同上 | `--skia-background3d` | Skia GL 后台 |
| `RenderSample.3D.iOS`、`RenderSample.3D.macOS` | `--background3d` | 原生 Metal GPU 2D 宿主，采样独立 worker 队列的输出 |
| 同上 | `--skia-background3d` | Skia Metal GPU 2D 宿主，采样独立 worker 队列的输出 |
| `RenderSample.3D.Wasm` | `?background3d=worker` | Worker 独占原生 3D 视口 |
| 同上 | `?mxuiDrawing=webgl2&background3d=worker` | Worker 生成快照，主线程 WebGL2 合成 |
| 同上 | `?mxuiDrawing=skia-gpu&background3d=worker` | Worker 生成快照，主线程 CanvasKit 合成 |
| `RenderSample.3D.Android` | Intent boolean extra `mxui.background3d=true` | EGL 后台 |

不带参数时在前台绘制。Apple 示例同时传入两个后台参数会拒绝启动；macOS 从 Main 参数读取，iOS 从 `NSProcessInfo.ProcessInfo.Arguments` 读取。Android 切换模式要重建 Activity：

```sh
adb shell am start -n com.microsugar.mxui.native3d/crc64f694315b94457392.MainActivity --ez mxui.background3d true
```

## 参考

- [GTK 线程规则](https://docs.gtk.org/gtk4/section-threading.html)和 [GDK 的资源共享检查](https://docs.gtk.org/gdk4/method.GLContext.is_shared.html)。共享能力检查不能代替线程归属设计：不要在 worker 调用 UI widget 或借用 UI 的 GL context。
- [OffscreenCanvas 控制权转移](https://developer.mozilla.org/en-US/docs/Web/API/HTMLCanvasElement/transferControlToOffscreen)。
