namespace MicroSugar.Mxui.Hosting;

/// <summary>
/// 一次嵌挂会话的状态。
/// 变更统一经 <see cref="IForeignWindowHost.SessionStateChanged"/> 通知。
/// </summary>
public enum HostedWindowState
{
    /// <summary>尚未嵌挂，或已解挂还原（R-4）。</summary>
    Detached,

    /// <summary>
    /// 嵌挂流程进行中。本流程是<b>同步</b>的（SetParent 是一次跨进程调用），
    /// 所以这是转瞬态 —— 事件里可见它，但应用不应依赖"停在 Attaching"的任何时序。
    /// </summary>
    Attaching,

    /// <summary>guest 已成为宿主控件的子窗口。</summary>
    Attached,

    /// <summary>
    /// guest 已不可用（被销毁 / 进程退出 / 被抢挂 / 校验失败）。终态：
    /// 本会话不可复用，重新嵌挂会产生一个新会话。
    /// Lost 与 Detached 是两种不同结局 —— 前者没有"还原"可言（R-4 只对 Detach 承诺）。
    /// </summary>
    Lost,
}
