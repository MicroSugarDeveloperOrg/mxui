using System.Runtime.InteropServices.JavaScript;

namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// WASM（浏览器）平台 Dispatcher。
/// <para>
/// 单线程模型下的退化实现：浏览器端的 .NET 运行在唯一线程上，C# 代码与 JS 事件回调
/// 共用这一条线程（参见 mxui.js / DomApiInterop 的互操作说明）。
/// 因此不存在"跨线程访问 UI"的可能：
/// <list type="bullet">
///   <item><description><see cref="IsInvokeRequired"/> 恒为 false；
///   <c>Invoke</c> 始终内联同步执行，<c>InvokeAsync</c> 始终走快路径。</description></item>
///   <item><description><see cref="Post"/> 直接调用委托，不做任何排队。</description></item>
/// </list>
/// </para>
/// <para>
/// <b>前提</b>：本实现假定未启用 WASM 多线程（项目未设置 <c>WasmEnableThreads</c>）。
/// 若将来开启线程化（SharedArrayBuffer + 多 Worker），本类的两个成员都必须改为
/// 基于 SynchronizationContext 的真实投递，否则 <c>IsInvokeRequired</c> 的恒 false
/// 会让后台线程直接触碰 DOM 代理对象。
/// </para>
/// </summary>
public sealed partial class MxuiDispatcher : MxuiDispatcherBase
{
    /// <inheritdoc />
    public override bool IsInvokeRequired => false;

    /// <inheritdoc />
    protected override void Post(Action action) => action();

    internal override void PostBackground(Action action) => QueueBackground(action);

    [JSImport("postBackground", "mxui")]
    private static partial void QueueBackground([JSMarshalAs<JSType.Function>] Action action);
}
