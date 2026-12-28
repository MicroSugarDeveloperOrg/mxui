using System.Diagnostics;
using MicroSugar.Mxui.Hosting;

namespace MicroSugar.Mxui.WinForms.Hosting;

/// <summary>
/// 活动嵌挂会话的登记表——
/// 也是两路失联监听的汇聚点：
/// <list type="bullet">
/// <item><b>进程退出</b>：按 PID 缓存 + 引用计数的监听（同进程多窗口共享一份），
/// 进程句柄被系统置信号时广播给该 PID 的全部会话；</item>
/// <item><b>窗口销毁 / 被抢挂</b>：全局单份 WinEvent 钩子（<c>WINEVENT_OUTOFCONTEXT</c>），
/// 按 HWND 过滤分发 —— <b>不是</b>每会话一个钩子。</item>
/// </list>
///
/// <para>
/// 线程约定：Adopt / Release 一律在 UI 线程调用（attach 路径就是 UI 线程，R-7）；
/// 两路监听的原始回调到达在线程池 / 消息循环，统一经 <c>Control.BeginInvoke</c>
/// 封送回 UI 线程后才触碰状态机 —— 状态机永远单线程。
/// </para>
/// </summary>
internal static class ForeignWindowSessionRegistry
{
    static readonly object Gate = new();
    static readonly List<WeakReference<HostedWindowSession>> Sessions = new();

    // —— 进程监听 ——
    sealed class ProcessWatch
    {
        public int RefCount;
        public Process? Process;
        public CancellationTokenSource? Cancellation;
    }

    static readonly Dictionary<uint, ProcessWatch> Watches = new();

    // —— WinEvent 钩子 ——
    static nint _hook;
    static int _hookRefCount;

    // 钩子回调委托必须是根引用：交给 Win32 的函数指针背后就是这个委托，
    // 被 GC 掉了的表现是随机崩溃而不是异常。
    static readonly HostInterop.WinEventProc WinEventCallback = OnWinEvent;

    internal static void Adopt(HostedWindowSession session)
    {
        lock (Gate)
        {
            Prune();
            Sessions.Add(new WeakReference<HostedWindowSession>(session));
            WatchProcess(session.GuestProcessId);
        }
        EnsureHook();
    }

    internal static void Release(HostedWindowSession session)
    {
        lock (Gate)
        {
            RemoveWeak(session);
            UnwatchProcess(session.GuestProcessId);
        }
        MaybeUnhook();
    }

    // —— WinEvent ——

    static void EnsureHook()
    {
        lock (Gate)
        {
            _hookRefCount++;
            if (_hook != 0) return;

            // 安装线程是 UI 线程（Adopt 只在 attach 路径被调，R-7）；
            // 进程/线程参数传 0 = 收全系统事件，靠 HWND 过滤 —— 每会话一个钩子不是本设计。
            _hook = HostInterop.SetWinEventHook(
                HostInterop.EVENT_OBJECT_DESTROY, HostInterop.EVENT_OBJECT_PARENTCHANGE,
                0, WinEventCallback, 0, 0, WINEVENT_OUTOFCONTEXT_FLAG);
        }
    }

    static void MaybeUnhook()
    {
        lock (Gate)
        {
            if (--_hookRefCount > 0) return;
            if (_hook != 0)
            {
                _ = HostInterop.UnhookWinEvent(_hook);
                _hook = 0;
            }
        }
    }

    static void OnWinEvent(nint hook, uint eventId, nint hwnd, int idObject, int idChild, uint threadId, uint time)
    {
        // 这个范围（0x8001..0x800C）里还有我们不关心的事件，先按事件类型过滤；
        // idObject 取 OBJID_WINDOW —— 对子/控件对象的事件（如 caret）不掺和。
        if (hwnd == 0 || idObject != HostInterop.OBJID_WINDOW) return;
        if (eventId != HostInterop.EVENT_OBJECT_DESTROY && eventId != HostInterop.EVENT_OBJECT_PARENTCHANGE) return;

        List<HostedWindowSession> hits;
        lock (Gate)
        {
            hits = [];
            for (var i = Sessions.Count - 1; i >= 0; i--)
            {
                if (!Sessions[i].TryGetTarget(out var session))
                {
                    Sessions.RemoveAt(i);   // 顺手清死亡弱引用
                    continue;
                }
                if (session.GuestWindowHandle == hwnd) hits.Add(session);
            }
        }

        // 即便回调已经在 UI 线程（钩子经安装线程的消息循环送达），
        // 也走 BeginInvoke 把事件分派挪出消息处理的重入现场 ——
        // 状态机变更不应发生在别人窗口的 WM_DESTROY 处理栈里。
        foreach (var session in hits) session.NotifyWinEvent(eventId);
    }

    // —— 进程监听 ——

    static void WatchProcess(uint pid)
    {
        if (Watches.TryGetValue(pid, out var watch))
        {
            watch.RefCount++;
            return;
        }

        watch = new ProcessWatch { RefCount = 1 };
        Watches[pid] = watch;

        try
        {
            var process = Process.GetProcessById(unchecked((int)pid));
            watch.Process = process;
            watch.Cancellation = new CancellationTokenSource();
            var token = watch.Cancellation.Token;

            // 进程句柄在退出时被系统置为有信号；WaitForExitAsync 就是在等它，
            // 比轮询便宜，且天然覆盖"登记时进程已经退了"的竞态（立即完成）。
            _ = Task.Run(async () =>
            {
                try
                {
                    await process.WaitForExitAsync(token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;   // 正常清理，不是失联
                }
                catch
                {
                    return;   // 等待本身失败：交给 WinEvent 的窗口销毁事件兜底
                }
                OnProcessExited(pid);
            });
        }
        catch (Exception)
        {
            // 打不开进程（已退出 / 权限不足）：放弃进程级监听。
            // 窗口销毁事件仍由 WinEvent 钩子兜底 —— 两路监听互为备份是刻意的。
        }
    }

    static void UnwatchProcess(uint pid)
    {
        if (!Watches.TryGetValue(pid, out var watch)) return;
        if (--watch.RefCount > 0) return;
        _ = Watches.Remove(pid);

        try { watch.Cancellation?.Cancel(); } catch { }
        watch.Cancellation?.Dispose();
        watch.Process?.Dispose();
    }

    static void OnProcessExited(uint pid)
    {
        List<HostedWindowSession> hits;
        lock (Gate)
        {
            hits = [];
            for (var i = Sessions.Count - 1; i >= 0; i--)
            {
                if (!Sessions[i].TryGetTarget(out var session))
                {
                    Sessions.RemoveAt(i);
                    continue;
                }
                if (session.GuestProcessId == pid) hits.Add(session);
            }
        }
        foreach (var session in hits) session.NotifyProcessExited();
    }

    // —— 弱引用杂项 ——

    static void RemoveWeak(HostedWindowSession session)
    {
        for (var i = Sessions.Count - 1; i >= 0; i--)
        {
            if (Sessions[i].TryGetTarget(out var target) && ReferenceEquals(target, session))
                Sessions.RemoveAt(i);
        }
    }

    static void Prune()
    {
        for (var i = Sessions.Count - 1; i >= 0; i--)
        {
            if (!Sessions[i].TryGetTarget(out _)) Sessions.RemoveAt(i);
        }
    }

    // SetWinEventHook 的 flags 参数值；起名避开与 EVENT_* 的视觉混淆。
    const uint WINEVENT_OUTOFCONTEXT_FLAG = 0;
}
