namespace MicroSugar.Mxui;

/// <summary>
/// 应用级全局指针监控上报变化时的事件参数。
///
/// <para>
/// 触发源是<b>操作系统级</b>的（指针动了一下 / 按了一个键），事件也挂在系统级的位置上
///（<see cref="IMxuiApplication.PointerMonitor"/> 的
/// <see cref="IPointerMonitorProvider.Changed"/>，进程一份）—— 与
/// <see cref="ThemeChangedEventArgs"/> 同一条理由：鼠标只有一个，多窗口应用不该收到 N 份重复通知。
/// </para>
///
/// <para>
/// <b>可能从非 UI 线程触发</b>：轮询模式的定时器在 WinUI / macOS 上落在
/// 线程池线程上（只有 WinForms 用 <c>System.Windows.Forms.Timer</c> 才保证 UI 线程）。
/// 要在 UI 上做事的，自己走 <c>IMxuiDispatcher</c> —— 与主题 / 屏幕两类进程级事件同一条纪律。
/// </para>
/// </summary>
public sealed class PointerStateChangedEventArgs : EventArgs
{
    /// <summary>
    /// 变化后的指针快照。<b>携带新值而不是只发"变了"</b>：
    /// 消费方第一件事就是重读当前值，这里直接给省掉一次调用往返 ——
    /// 与 <see cref="ThemeChangedEventArgs.NewTheme"/> 同一条理由。
    ///
    /// <para>
    /// 快照的 <see cref="PointerState.Source"/> 恒为 <see cref="PointerSource.Poll"/> ——
    /// 这条事件只可能来自全局监控通道（<see cref="PointerSource.Event"/> 那条路
    /// 走的是视图路由，不经过这里）。<b>这一位由 Core 的 <c>PointerMonitorService</c> 盖</b>，
    /// 桥接层不用填；盖戳发生在落库之后、分发之前，所以订阅者看到的
    /// <see cref="State"/> 与紧接着读 <see cref="PointerStateService.Current"/> 得到的是同一个 Source。
    /// </para>
    /// </summary>
    public PointerState State { get; }

    public PointerStateChangedEventArgs(PointerState state) => State = state;
}
