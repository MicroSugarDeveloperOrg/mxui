namespace MicroSugar.Mxui;

/// <summary>
/// "虚拟视图类型 → Handler"的解析契约。
///
/// <para>
/// <b>这里刻意没有 <c>AppendViewHandlerProvider</c></b>（2026-09-23 重构）：
/// 能挂接子 Provider 的只有主容器 <c>ViewHandlerService</c> 一个类型。
/// 八个桥与其它扩展 Provider 因此结构上不可能持有子链，也就不可能把一次解析
/// 变成无限递归（环 → <c>StackOverflowException</c>，进程被直接带走）。
/// 装配子链的入口是 <c>ViewHandlerService.AppendViewHandlerProvider</c>，
/// 应用侧由 <c>ApplicationBuilder.UseViewHandler&lt;T&gt;()</c> 暴露给使用者。
/// </para>
///
/// <para>
/// 而 <see cref="AppendViewHandler{T}(Func{IViewHandler})"/> 保留在接口上：
/// 它是"外部想自己接管某个类型"的<b>动态登记</b>能力，属性类型是接口的地方
/// （如 <c>MxuiApplication.ViewHandlerProvider</c>）也得够得着它。
/// 扩展方法 <c>RegisterDrawingContentViews</c> / <c>RegisterRenderSurfaceViews</c>
/// 就建立在这条通道上。
/// </para>
/// </summary>
public interface IViewHandlerProvider
{
    bool AppendViewHandler<TVirtualView, TPlatformView>(Func<IViewHandler<TVirtualView, TPlatformView>>? viewHandlerFactory) where TVirtualView : IVirtualView where TPlatformView : IPlatformView;
    bool AppendViewHandler<T>(Func<IViewHandler>? viewHandlerFactory) where T : IVirtualView;

    IViewHandler? CreateViewHandler<T>() where T : IVirtualView;
    IViewHandler? CreateViewHandler(Type virtualViewType);
}
