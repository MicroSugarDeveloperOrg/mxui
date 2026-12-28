using System.Diagnostics;

namespace MicroSugar.Mxui.GTK4;

/// <summary>
/// GTK4 平台 Dispatcher：以主循环线程号作为判据，通过 GLib 主上下文投递。
/// <para>
/// <b>为什么可以用 <c>GLib.MainContext.IsOwner()</c> 却仍然选择线程号：</b>
/// GTK4 的 <c>GLib.MainContext</c>（GirCore 绑定）确实暴露了 <c>IsOwner()</c>，
/// 但它判断的是"当前线程是否持有该上下文的锁"，而主上下文在 <c>InvokeFull</c> 期间会被
/// 临时 <c>Acquire</c>，用它做判据会偶发地把 UI 线程判成"需要投递"。
/// 线程号比较只依赖"主循环由唯一线程驱动"这一事实，语义更直接，也与其它平台桥接的写法一致。
/// </para>
/// <para>
/// <b>必须在 UI 线程上构造</b>（即即将执行 <c>Gtk.Application.Run()</c> 的线程），
/// 否则记录的线程号没有意义 —— 本类的判据完全依赖构造线程。
/// </para>
/// </summary>
public sealed class MxuiDispatcher : MxuiDispatcherBase
{
    private const int CallbacksPerTurn = 64;
    private static readonly TimeSpan TurnBudget = TimeSpan.FromMilliseconds(2);
    private readonly int _uiThreadId;
    private readonly Queue<Action> _pending = new();
    private bool _sourceScheduled;

    public MxuiDispatcher()
    {
        _uiThreadId = Environment.CurrentManagedThreadId;
    }

    /// <inheritdoc />
    public override bool IsInvokeRequired => Environment.CurrentManagedThreadId != _uiThreadId;

    /// <inheritdoc />
    protected override void Post(Action action)
    {
        lock (_pending)
        {
            _pending.Enqueue(action);
            if (_sourceScheduled) return;

            try { ScheduleNext(); }
            catch
            {
                // No source accepted this post. Keep any earlier accepted work.
                var count = _pending.Count - 1;
                for (var i = 0; i < count; i++) _pending.Enqueue(_pending.Dequeue());
                _pending.Dequeue();
                throw;
            }
        }
    }

    private void ScheduleNext()
    {
        Gtk4MainLoopWork.Post(DispatchBatch);
        _sourceScheduled = true;
    }

    private void DispatchBatch()
    {
        lock (_pending) _sourceScheduled = false;

        var started = Stopwatch.GetTimestamp();
        for (var i = 0; i < CallbacksPerTurn; i++)
        {
            if (!DispatchNext() || Stopwatch.GetElapsedTime(started) >= TurnBudget) break;
        }
    }

    private bool DispatchNext()
    {
        Action? action = null;
        try
        {
            lock (_pending)
            {
                if (_pending.Count == 0) return false;
                action = _pending.Dequeue();

                // Arm one successor before user code so a native modal loop
                // nested inside the callback can still service queued work.
                if (!_sourceScheduled && _pending.Count != 0) ScheduleNext();
            }
        }
        finally { action?.Invoke(); }
        return true;
    }

    protected internal override bool CanPushFrame => true;

    // Iterate the application's existing context without owning its run loop.
    // Core ends all frames on exit.
    protected override void RunFrame(DispatcherFrame frame)
    {
        var context = GLib.MainContext.Default();
        while (frame.Continue) context.Iteration(true);
    }

    // G_PRIORITY_DEFAULT_IDLE, below normal input and GDK redraw.
    internal override void PostBackground(Action action)
    {
        if (GLib.Functions.IdleAdd(200, () => { action(); return false; }) == 0)
            throw new InvalidOperationException("GLib could not queue idle work.");
    }
}
