namespace MicroSugar.Mxui.Hosting;

/// <summary>
/// 会话进入 <see cref="HostedWindowState.Lost"/> 的原因。
/// 经 <see cref="IForeignWindowHost.HostLost"/> 上报，绝不以异常形态出现（R-1）。
/// </summary>
public enum HostLostReason
{
    /// <summary>guest 窗口被销毁（含 guest 进程自行关闭窗口）。</summary>
    GuestWindowClosed,

    /// <summary>guest 进程终止（<see cref="HostedWindowSession.GuestProcessId"/> 的进程已退出）。</summary>
    GuestProcessExited,

    /// <summary>
    /// 系统拒绝了嵌挂。最常见的原因是完整性级别不足：
    /// 低完整性（非提权）宿主嵌挂不了高完整性（提权）guest —— Windows 的硬边界（A7）。
    /// </summary>
    AccessDenied,

    /// <summary>目标不是顶层窗口（它自己已有父窗口）。</summary>
    NotTopLevel,

    /// <summary>句柄无效（窗口已不存在）。这是 attach 前置校验里最早的失败档 —— 应用侧常见于
    /// "拿到句柄时进程还没把窗口建出来"，重试用 <see cref="IForeignWindowHost.TryAttach"/>。</summary>
    GuestWindowInvalid,

    /// <summary>
    /// 同一个 HWND 被另一个宿主抢挂了（R-2：一窗一挂被抢占不是未定义行为，是明确的失联原因）。
    /// 此时 guest 归新宿主所有，本侧<b>不做任何还原动作</b>。
    /// </summary>
    ReattachedElsewhere,
}
