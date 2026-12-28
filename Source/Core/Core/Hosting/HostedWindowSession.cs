using System;

namespace MicroSugar.Mxui.Hosting;

/// <summary>
/// 一次嵌挂的会话。会话由<b>实现桥</b>在 attach 时创建，
/// 生命周期与宿主视图绑定（R-3：宿主视图拆卸即解挂）。
///
/// <para>
/// <b>本类型刻意不包装 guest 的任何操控</b> —— 不发消息、不搬窗口、不杀进程（R-5）。
/// 它只回答两件事：这扇窗还挂在吗（<see cref="State"/>）、它属于哪个进程（<see cref="GuestProcessId"/>）。
/// 要操控 guest，应用拿 <see cref="GuestWindowHandle"/> 自己去 —— 框架不替应用表达对别人窗口的意图。
/// </para>
///
/// <para>
/// <b>为什么构造收的是委托而不是状态本身</b>（与 <c>PickedFile</c> 收
/// <c>Func&lt;Task&lt;Stream?&gt;</c> 同一手法）：会话是<b>只读事实的封装</b>，
/// 权威状态机在实现桥的 handler 里 —— 会话不可能持有它（那会把 Core 反向耦合到桥）。
/// 于是这里收"读状态的委托"与"动作的委托"，实现桥用闭包把自己内部的事实投影过来；
/// 失联的旧会话因此天然冻结在 <see cref="HostedWindowState.Lost"/>，不会被新会话的更新污染。
/// </para>
/// </summary>
public sealed class HostedWindowSession
{
    /// <param name="guestWindowHandle">被嵌挂的 guest 顶层窗口句柄，见 <see cref="GuestWindowHandle"/>。</param>
    /// <param name="stateReader">读会话状态，见 <see cref="State"/>。实现桥须保证它在 UI 线程上无副作用。</param>
    /// <param name="processIdReader">读 guest 进程 ID，见 <see cref="GuestProcessId"/>。</param>
    /// <param name="detach">解挂动作，见 <see cref="Detach"/>。</param>
    /// <param name="winEventSink">窗口销毁 / 被抢挂事件的封送入口（实现桥的登记表调用），见 <see cref="NotifyWinEvent"/>。</param>
    /// <param name="processExitedSink">进程退出事件的封送入口，见 <see cref="NotifyProcessExited"/>。</param>
    /// <exception cref="ArgumentNullException">任一委托为 <c>null</c>。</exception>
    public HostedWindowSession(
        IntPtr guestWindowHandle,
        Func<HostedWindowState> stateReader,
        Func<uint> processIdReader,
        Action detach,
        Action<uint> winEventSink,
        Action processExitedSink)
    {
        if (stateReader is null) throw new ArgumentNullException(nameof(stateReader));
        if (processIdReader is null) throw new ArgumentNullException(nameof(processIdReader));
        if (detach is null) throw new ArgumentNullException(nameof(detach));
        if (winEventSink is null) throw new ArgumentNullException(nameof(winEventSink));
        if (processExitedSink is null) throw new ArgumentNullException(nameof(processExitedSink));

        GuestWindowHandle = guestWindowHandle;
        _stateReader = stateReader;
        _processIdReader = processIdReader;
        _detach = detach;
        _winEventSink = winEventSink;
        _processExitedSink = processExitedSink;
    }

    readonly Func<HostedWindowState> _stateReader;
    readonly Func<uint> _processIdReader;
    readonly Action _detach;
    readonly Action<uint> _winEventSink;
    readonly Action _processExitedSink;

    /// <summary>被嵌挂的 guest 顶层窗口句柄。</summary>
    public IntPtr GuestWindowHandle { get; }

    /// <summary>会话状态。这里只读事实；变更通知走 <see cref="IForeignWindowHost.SessionStateChanged"/>。</summary>
    public HostedWindowState State => _stateReader();

    /// <summary>
    /// guest 所属进程 ID（attach 时由实现桥取自窗口归属查询）。
    /// 前置校验失败的会话为 0 —— 那时还不知道 guest 是谁。
    /// </summary>
    public uint GuestProcessId => _processIdReader();

    /// <summary>
    /// 解挂并尽力还原（R-4：<b>保证 guest 存活</b>——摘出父子关系、还原样式与可见性，
    /// 尽力还原位置；不保证 guest 内部状态）。
    /// 对 <see cref="HostedWindowState.Lost"/> 的会话实现桥应作<b>无操作</b>处理
    /// —— 窗口已经不在（或归了别人），无从还原。
    /// </summary>
    public void Detach() => _detach();

    /// <summary>
    /// 窗口销毁 / 被抢挂事件的上报入口。<b>由实现桥的会话登记表调用，应用不要调</b>
    /// —— 实现桥内部会把事件封送回 UI 线程后才真正进状态机。
    /// </summary>
    public void NotifyWinEvent(uint winEvent) => _winEventSink(winEvent);

    /// <summary>
    /// 进程退出事件的上报入口。约束同 <see cref="NotifyWinEvent"/>。
    /// </summary>
    public void NotifyProcessExited() => _processExitedSink();
}
