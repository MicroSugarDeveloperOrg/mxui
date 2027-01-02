# Mxui 1.0.0-rc.6 发布说明

1.0 的第六个候选版，解决 rc.5 留下的问题。`1.0.0` 从这一版产出。从 rc.5 升级只要改版本号，不需要改代码；用到 3D 金属材质的应用，请看“行为变化”。

## 版本

所有的包都是 `1.0.0-rc.6`，包括鸿蒙的包。

## 新增

- **项目文件里一个开关就能引用 3D**：设置 `<MxuiEnableRender3D>true</MxuiEnableRender3D>`，`Mxui.Sdk` 按平台引用对应的 3D 包，并定义 `MXUI_RENDER_3D`。同时开了 `MxuiEnableVulkan` 时使用 Vulkan，注册方法是 `UseVulkanRender()`，写法见 `Mxui.Sdk` 的说明。没有对应 3D 包的平台和模式，构建时报 `MXUISDK043`。
- **3D 取景时可以不算某些物体**：地面、背景墙这类节点设 `Scene3DNode.IncludeInSceneBounds = false`，`FitToScene` 就不再为了它们把主体缩小。自己计算取景范围时用 `Scene3DGraph.TryGetFitBounds`。
- **3D 透明物体可以指定先后顺序**：`Scene3DNode.RenderOrder`，用在玻璃罩着液体这类中心相同的透明物体上，转动时颜色不再来回跳。普通网格和实例化网格之间不能交错排序。

## 修复

- **3D 场景里用 `Mesh3DContent` 的节点，`Material3D` 的颜色、贴图和透明度现在有效**，以前只看创建网格时给的值。
- **3D 场景超过批次上限后，内容减少到上限以内会自动恢复**，不用再调用 `RetryRendering()`。
- **WinUI 和浏览器的 GPU 渲染下，用 `UseRender3D()` 注册的 `DrawingViewport3D` 现在能画出来**，不用再自己设 `SessionFactory`。
- **安卓的 Release 构建里，3D 的半透明材质不再画成不透明，自发光也正常**。
- **浏览器里使用颜色滤镜**（`DrawingColorMatrixEffect`、`DrawingComponentTransferEffect`）不再让这个元素和它后面的内容消失，Canvas2D、CanvasKit 和 DOM 模式都已支持。DOM 模式下使用 `DrawingPixelEffect` 时照常显示原来的内容，没有特效，不再整页空白。
- **鸿蒙的软件渲染**支持文字描边、边缘模式和文字选项。
- **鸿蒙的 GPU 渲染**使用文字描边时不再出错。
- **OpenGL、OpenGL ES 和 Metal 渲染的文字**，`g`、`j`、`p`、`y` 在某些位置和缩放下不再少最底一行像素。鸿蒙上高度小的输入框里最明显。

## 行为变化

- **3D 的金属材质（`MaterialShadingModel.PbrMetallicRoughness`）默认有内置的环境反射**，金属比以前更亮、更有立体感，不再偏黑。以前为了避免发黑而调低 `MetallicFactor` 或调高 `AmbientIntensity` 的场景，可以改回真实的值。把 `Scene3DGraph.AmbientIntensity` 设为 `0` 就没有反射。`BasicLambert` 和 `Unlit` 材质的画面不变。

## 已知限制

除上面已修复的，与 [1.0.0-rc.5](release-notes-1.0.0-rc.5.md) 相同。蓝牙的包仍然没有与真实的设备连接过。

- **`DrawingViewport3D` 要用 GPU 渲染**（`NativeGpu` 或 `SkiaGpu`）。`Software` 模式下只有 WinUI 能画 3D，其他平台是空白，`RenderError` 也是空的，可以用 `IsGpuPresented` 判断有没有画出来。
- **.NET 10 的 iOS 模拟器 Release 构建**，在较大的 `async` 方法里直接写 `new Camera3D(...)`，视角和距离可能被传错。这是 .NET 10 的问题，.NET 11 没有。把构造放进一个普通方法再调用就正常。
