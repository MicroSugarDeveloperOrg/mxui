using System.Collections.Concurrent;
using System.Diagnostics;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Runs drawing lifetimes and awaited test continuations on one test-owned UI thread.</summary>
internal static class DrawingUiThreadTest
{
    public static Task Run(Func<IMxuiDispatcher, Task> test)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            Exception? failure = null;
            var previous = SynchronizationContext.Current;
            try
            {
                using var context = new PumpContext();
                SynchronizationContext.SetSynchronizationContext(context);
                var task = test(new SynchronizationContextDispatcher());
                context.RunUntilCompleted(task);
                task.GetAwaiter().GetResult();
            }
            catch (Exception error) { failure = error; }
            finally { SynchronizationContext.SetSynchronizationContext(previous); }
            if (failure is null) completion.SetResult();
            else completion.SetException(failure);
        }) { IsBackground = true, Name = "Drawing contract UI thread" };
        thread.Start();
        return completion.Task;
    }

    private sealed class PumpContext : SynchronizationContext, IDisposable
    {
        private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _pending = new();
        private readonly AutoResetEvent _ready = new(false);
        private readonly object _gate = new();
        private bool _disposed;

        public override SynchronizationContext CreateCopy() => this;
        public override void Post(SendOrPostCallback callback, object? state)
        {
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                _pending.Enqueue((callback, state));
                _ready.Set();
            }
        }

        public void RunUntilCompleted(Task task)
        {
            var elapsed = Stopwatch.StartNew();
            while (!task.IsCompleted)
            {
                if (elapsed.Elapsed > TimeSpan.FromSeconds(30))
                    throw new TimeoutException("Drawing UI test did not complete within 30 seconds.");
                if (_pending.TryDequeue(out var work)) work.Callback(work.State);
                else _ready.WaitOne(10);
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                _disposed = true;
                _ready.Dispose();
            }
        }
    }
}
