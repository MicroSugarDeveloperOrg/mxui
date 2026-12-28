using CoreFoundation;
using Foundation;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// iOS 平台 Dispatcher：基于主线程判断 + 主调度队列投递。
/// <para>
/// UI 线程判据取 <c>NSThread.IsMain</c>（对应原生的 <c>[NSThread isMainThread]</c>），
/// 是线程身份的权威判断，不依赖 <c>SynchronizationContext.Current</c>，因此不受上下文被替换影响。
/// </para>
/// <para>
/// 本类无构造约束，可在任意线程上创建实例。
/// </para>
/// </summary>
public sealed class MxuiDispatcher : MxuiDispatcherBase
{
    /// <inheritdoc />
    public override bool IsInvokeRequired => !NSThread.IsMain;

    /// <inheritdoc />
    /// <remarks>
    /// 使用 <c>DispatchQueue.MainQueue.DispatchAsync</c> 而非 <c>NSRunLoop</c>：
    /// GCD 主队列由 UIKit 在主线程上驱动，即使当前处于嵌套的 run loop 模式也能正确投递。
    /// 注意 DispatchAsync 没有返回值，无法像 WinUI/Android 那样在队列拒绝工作时显式失败；
    /// 若主队列已不可用，操作会被静默丢弃。
    /// </remarks>
    protected override void Post(Action action) => DispatchQueue.MainQueue.DispatchAsync(action);
}
