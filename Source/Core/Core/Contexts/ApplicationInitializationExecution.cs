namespace MicroSugar.Mxui.Contexts;

/// <summary>Blocking hosts have no running native loop during initialization, startup callbacks or shutdown.
/// Pump only managed await continuations on the calling (STA/UI) thread. The pump itself never creates handles
/// or runs native DoEvents. Operations must not await native dispatcher work before/after the native loop.</summary>
internal static class ApplicationInitializationExecution
{
    internal static bool IsPreparationContext(SynchronizationContext? context) => context is PreparationContext;
    public static Task ExecuteAsync(bool blocking, Func<Task> operation, IMxuiDispatcher? continuationDispatcher = null)
    {
        if (!blocking) return operation(); // Hosted/browser runtimes must never be synchronously blocked.
        var previous = SynchronizationContext.Current;
        using var context = new PreparationContext(continuationDispatcher);
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            var task = operation();
            context.Run(task);
            task.GetAwaiter().GetResult();
            return Task.CompletedTask;
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    public static Task<T> ExecuteResultAsync<T>(bool blocking, Func<Task<T>> operation, IMxuiDispatcher? continuationDispatcher = null)
    {
        if (!blocking) return operation();
        Task<T>? result = null;
        ExecuteAsync(true, () => result = operation(), continuationDispatcher);
        return result!;
    }

    private sealed class PreparationContext(IMxuiDispatcher? continuationDispatcher) : SynchronizationContext, IDisposable
    {
        private readonly Queue<(SendOrPostCallback Callback, object? State)> _queue = new();
        private readonly int _thread = Environment.CurrentManagedThreadId;
        private bool _closed;
        public override SynchronizationContext CreateCopy() => this;
        public override void Post(SendOrPostCallback callback, object? state)
        {
            lock (_queue)
            {
                if (!_closed)
                {
                    _queue.Enqueue((callback, state)); Monitor.PulseAll(_queue); return;
                }
            }
            // Native subscriptions (notably SystemEvents) may retain the context captured
            // while constructing a control. Once preparation ends, use the real UI dispatcher.
            continuationDispatcher?.Invoke(() => callback(state));
        }
        public override void Send(SendOrPostCallback callback, object? state)
        {
            if (Environment.CurrentManagedThreadId == _thread) { callback(state); return; }
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_queue)
            {
                if (!_closed)
                {
                    _queue.Enqueue((_ =>
                    {
                        try { callback(state); completion.TrySetResult(true); }
                        catch (Exception error) { completion.TrySetException(error); }
                    }, null));
                    Monitor.PulseAll(_queue);
                }
                else completion = null!;
            }
            if (completion is not null) completion.Task.GetAwaiter().GetResult();
            else if (continuationDispatcher is not null)
                continuationDispatcher.InvokeAsync(() => callback(state)).GetAwaiter().GetResult();
            else throw new InvalidOperationException("The initialization context has no runtime UI dispatcher.");
        }
        public void Run(Task task)
        {
            task.ConfigureAwait(false).GetAwaiter().OnCompleted(() => { lock (_queue) Monitor.PulseAll(_queue); });
            while (true)
            {
                (SendOrPostCallback Callback, object? State) work;
                lock (_queue)
                {
                    while (_queue.Count == 0 && !task.IsCompleted) Monitor.Wait(_queue);
                    if (task.IsCompleted) return;
                    work = _queue.Dequeue();
                }
                SynchronizationContext.SetSynchronizationContext(this);
                work.Callback(work.State);
            }
        }
        public void Dispose()
        {
            (SendOrPostCallback Callback, object? State)[] pending;
            lock (_queue) { _closed = true; pending = _queue.ToArray(); _queue.Clear(); }
            // A completed operation may race a queued synchronous notification. Complete it
            // on the owning thread rather than abandoning a blocked native event sender.
            foreach (var work in pending) work.Callback(work.State);
        }
    }
}
