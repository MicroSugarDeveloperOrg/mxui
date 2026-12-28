using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui;

/// <summary>
/// 把内容放上剪贴板，再让它在程序退出后仍然可用。这是两件事：放上之后内容就已生效；
/// 第二步可能因为别的程序（例如剪贴板同步工具）正开着剪贴板而失败，不能因此报告写入失败，
/// 也不能释放仍被引用的数据，而是稍后再试。
/// </summary>
/// <param name="flush">持久化一次，返回是否成功；不抛出异常。</param>
/// <param name="schedule">在界面线程上定时重复执行第一个动作，并在该线程的消息循环结束前执行第二个；释放返回值后都停止。没有消息循环时返回 null。</param>
/// <param name="saved">延后的持久化成功后调用；它会改变剪贴板序号。</param>
internal sealed class ClipboardPersistence(Func<bool> flush, Func<Action, Action, IDisposable?> schedule, Action saved) : IDisposable
{
    private IReadOnlyList<IDisposable> _resources = Array.Empty<IDisposable>();
    private IDisposable? _retry;
    private nint _owner;

    [DllImport("user32.dll")] private static extern nint GetClipboardOwner();
    [DllImport("user32.dll")] private static extern uint MsgWaitForMultipleObjectsEx(uint count, nint handles, uint milliseconds, uint wake, uint flags);
    [DllImport("user32.dll")] private static extern unsafe bool PeekMessageW(void* message, nint window, uint first, uint last, uint remove);

    /// <summary>内容还在剪贴板上，但还没有持久化。这期间别的程序读取也会改变剪贴板序号。</summary>
    internal bool IsPending => _owner != 0 && GetClipboardOwner() == _owner;

    /// <summary>执行 <paramref name="publish"/>，成功后接管 <paramref name="resources"/>；它抛出异常时仍由调用方释放。</summary>
    internal void Commit(Action publish, IReadOnlyList<IDisposable> resources)
    {
        publish();
        Forget();
        _resources = resources;
        if (TryFlush(80)) { Forget(); return; } // 多数占用只有几毫秒。
        _owner = GetClipboardOwner();
        _retry = schedule(Retry, Finish);
    }

    private bool TryFlush(int milliseconds)
    {
        var clock = Stopwatch.StartNew();
        while (!flush())
        {
            if (clock.ElapsedMilliseconds >= milliseconds) return false;
            Answer(20);
        }
        return true;
    }

    /// <summary>
    /// 等待，同时响应别的线程发来的消息。占用剪贴板的程序可能正等着本线程交出数据，只睡眠的话双方会一直等到超时。
    /// 只处理发来的消息，不取走排队的输入、定时器和绘制。
    /// </summary>
    private static unsafe void Answer(int milliseconds)
    {
        const uint sent = 0x0040; // QS_SENDMESSAGE
        var message = stackalloc byte[64]; // 比 MSG 大；PM_NOREMOVE 只处理发来的消息，不会真正取出内容。
        var clock = Stopwatch.StartNew();
        for (long left = milliseconds; left > 0; left = milliseconds - clock.ElapsedMilliseconds)
        {
            _ = MsgWaitForMultipleObjectsEx(0, 0, (uint)left, sent, 0);
            _ = PeekMessageW(message, 0, 0, 0, sent << 16);
        }
    }

    private void Retry()
    {
        if (!IsPending) { Forget(); return; }
        if (!flush()) return;
        Forget();
        saved();
    }

    private void Forget()
    {
        _owner = 0;
        _retry?.Dispose();
        _retry = null;
        var resources = _resources;
        _resources = Array.Empty<IDisposable>();
        foreach (var resource in resources) resource.Dispose();
    }

    /// <summary>最后一次机会：线程结束后，没有持久化的内容会随它消失。上限与 WPF 的 Clipboard.Flush 相同，为 1 秒。</summary>
    private void Finish()
    {
        if (IsPending) _ = TryFlush(1000);
        Forget();
    }

    public void Dispose() => Finish();
}
