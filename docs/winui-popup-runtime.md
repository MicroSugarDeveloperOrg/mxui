# WinUI Popup 运行条件与诊断

本文说明 WinUI 应用中的菜单、下拉框和 Flyout 正常工作需要什么条件，以及出现问题时怎样定位。

## 接入

WinUI 应用使用原生 `Microsoft.UI.Xaml.Application` 入口，在 `OnLaunched` 的 WinUI UI 线程注册并运行：

```csharp
await ApplicationBuilder.UseMxuiApp<MyMxuiApplication>()
    .UseRender()
    .UseWinUI()
    .Build()
    .RunAsync();
```

平台入口导入 `MicroSugar.Mxui.WinUI`、`MicroSugar.Mxui.WinUI.Rendering`；共享 Application 声明主题、页面和业务服务。`UseWinUI()` 注册原生 Handler、Popup 映射和 Dispatcher，`UseRender()` 注册选定的绘制路线。示例见 [Gallery WinUI 入口](../Source/Samples/Gallery/GallerySample.WinUI/App.cs)，模式组合见 [Render 注册说明](render-registration.md)。

普通页面按正常方式把 `DrawingScene`／`DrawingContentView` 放入窗口，再声明菜单、下拉框或 Flyout，用绑定或命令控制打开和关闭。**不需要在业务代码中手动 Focus、强制布局、主动刷新、转发事件、调用 DisposeTree 或维护弹层资源。**

## 宿主条件

| 条件 | 含义 |
| --- | --- |
| 真实 WinUI UI 线程与 Dispatcher | 原生对象的创建、布局、焦点和销毁都在 WinUI Dispatcher 上执行；不能在 Task.Run 中创建或操作 XAML Popup。 |
| 存活的窗口和 XAML 消息泵 | 弹层所属窗口、XamlRoot 与 Dispatcher 必须存活。最后一个原生窗口关闭后，不能假定还可以新建或关闭其他窗口；自动化测试要在整轮测试期间保持消息泵。 |
| 已挂载的来源内容 | Native 模式需要实际的 DrawingContentView 和原生 Popup 映射。纯离屏场景没有窗口承载；需要场景内弹层时选择 Scene。 |
| 实际加载与输入就绪 | `IsOpen=true` 只表示逻辑上已打开，不等于子元素已经 Loaded、ActualSize 有效或已有首帧。异步的焦点交接、输入就绪和定位由框架等待和核对。 |

## 焦点和键盘

- 悬停打开子菜单不会抢走当前输入焦点。点击或键盘激活后，方向键由活动菜单处理。
- 鼠标仍停在父标题上时，键盘可以接管菜单，不会因为旧的悬停计时而关闭。
- Tab 退出整个菜单族，Escape 逐级返回。
- WinUI 在主窗口和 Popup 子根分别接收 PreviewKeyDown／PreviewKeyUp，并按 OriginalSource 的归属过滤，同一个原生事件不会重复进入 Core。

自动化测试 owned Popup 时，先激活主窗口可能改变键盘的接收者。要结合原生焦点和实际命令结果判断，不能把发到主窗口的按键当作子菜单测试。

## 关闭和生命周期

关闭、焦点、状态通知及命令回调都可能同步重入并断开当前视图。框架在回调后核对会话和宿主是否仍有效；应用可以在命令中关闭弹层或切换页面。

弹层借用业务自绘内容，关闭时撤销会话、平台承载和订阅。同一个视觉元素不能同时属于两个普通容器。`Close`／`IsOpen=false` 是可以重新打开的正常交互。`Dispose` 是可选的永久释放，不是每次关闭的必要步骤；窗口和页面的正常生命周期由框架自动清理。

## 绘制模式与透明度

- 默认的 Software 配置在 WinUI 上由 Win2D 绘制。名称中的 “Software” 不表示最终图像必须经过 CPU 回读。
- 图像呈现使用 CompositionDrawingSurface，与原生 Canvas GPU 路径共用。显式选择的 GPU 或 Skia 模式按各自的注册与资源所有权工作，失败时不自动降级，也不做 GPU 回读。
- `DrawingPopup.IsEnableTransparent` 默认为 true，内容背景、圆角和箭头由主题负责。仅把内容的 Background 设为 Transparent，不等于平台承载窗口已经透明。各平台的支持情况见 [Popup 能力矩阵](popup-capability-matrix.md)。

## 编译和运行 Gallery

在仓库根目录执行普通的 Debug 非 AOT 构建。不要只重编宿主工程，否则可能运行旧的依赖：

```powershell
dotnet build Source/Samples/Gallery/GallerySample.WinUI/GallerySample.WinUI.csproj -c Debug -p:Platform=x64 -p:PlatformTarget=x64 -r win-x64 -m:1
& .\Binary\Gallery\net10.0-windows10.0.19041.0\win-x64\GallerySample.WinUI.exe
```

在 Visual Studio 中将 `GallerySample.WinUI` 设为启动项目。Configuration、Platform、PlatformTarget 与 RID 必须匹配：x64 对应 win-x64，x86 对应 win-x86，ARM64 对应 win-arm64。运行相应 RID 子目录中同一次构建的产物，不要混拷其他架构的 Windows App Runtime DLL。

入口只解析 `--compact`，传入 `--mode=skia` 之类的参数不会切换后端。输出目录不含 Configuration 层级，不能仅凭路径判断运行的是 Debug 还是 Release。

## 定位问题

记录绘制模式、架构、实际输出路径、操作顺序和异常全文，并区分这些不同的事实：

- 逻辑上的 `IsOpen`；
- 子元素的 Loaded 和 ActualSize；
- 实际的原生焦点；
- 第一个实际的 Frame；
- 窗口是否正常退出。

原生访问冲突或堆损坏、stowed 异常和普通托管异常要分开保存。不要用吞掉异常或切换后端来掩盖问题。
