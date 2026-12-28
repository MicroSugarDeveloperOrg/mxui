# 示例使用边界检查

示例工程的正常构建会自动运行构建宿主工具 `Mxui.SampleBoundary.Check`。它读取该工程的 C# 源码、实际引用和条件编译符号，通过 Roslyn 语义检查；工具不成为应用运行时依赖，也不影响 NativeAOT。

- `MXUISAMPLE001`：主动初始化批次、样式批次、生成元素所有权和 `DisposeTree`。
- `MXUISAMPLE002`：主动释放页面、控件、场景、窗口；包括 using、转换为 IDisposable、空条件调用和 Dispose 委托。
- `MXUISAMPLE003`：示例主动初始化、应用模板、强制布局或刷新框架 UI。

正常声明布局、绑定、命令、业务交互和释放文件/取消令牌等业务资源不受限制。自定义控件的布局重写、Presenter 接口实现、自定义绘制/编辑协议内部的自身失效，以及 RenderSurfaceView 的帧请求 API 属于实现职责，不等同于页面主动维护框架。不提供按文件名忽略的名单。

在已构建框架的工作区运行全仓审核：

```powershell
./Scripts/verify-samples.ps1 -Configuration Debug
```

首次使用先构建 `Source/Core/DrawControls/DrawControls.csproj`。审核模式使用 `Binary/library/DrawControls/<Configuration>/netstandard2.0` 中的框架元数据；它用于快速检查当前活动源码，不替代各平台/配置的工程构建。实际工程构建使用完整引用和该配置的条件编译符号。动态调用、反射以及无法静态确定的外部包装器不属于静态检查保证范围。

CI 在框架及 Render 验证后运行此脚本。有限生命周期的后端/窗口验证位于 `Source/Tests/Shared/RenderSmoke`，原宿主通过编译链接保留显式 opt-in 验证入口；普通应用启动不执行这些验证。
