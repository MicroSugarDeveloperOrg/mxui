namespace MicroSugar.Mxui;

/// <summary>平台 dispatcher 的公共异步实现；派生类只需提供 UI 线程判断与投递方式。</summary>
/// <remarks>
/// <b>命名约定</b>：各平台桥接中的派生类一律命名为 <c>MxuiDispatcher</c>，
/// 由所在命名空间区分平台（<c>MicroSugar.Mxui.WinForms</c>、<c>MicroSugar.Mxui.WinUI</c>、
/// <c>MicroSugar.Mxui.Android</c>、<c>MicroSugar.Mxui.iOS</c>、<c>MicroSugar.Mxui.macOS</c>、
/// <c>MicroSugar.Mxui.GTK</c>、<c>MicroSugar.Mxui.Wasm</c>）。
/// 每个桥接是独立程序集且命名空间互不相同，故同名不会冲突。
/// 代价是类型名本身不再体现平台，因此异常消息等需要定位平台的场合必须显式写明平台名。
/// </remarks>
public abstract class MxuiDispatcherBase : IMxuiDispatcher
{
    public abstract bool IsInvokeRequired { get; }

    protected abstract void Post(Action action);

    // One slice per turn. Platforms where normal Post is inline or precedes input/paint
    // override this independently of the public Invoke and await-continuation contracts.
    internal virtual void PostBackground(Action action) => Post(action);

    /// <summary>Whether <see cref="RunFrame"/> is implemented.</summary>
    protected internal virtual bool CanPushFrame => false;

    /// <summary>
    /// Processes the platform's messages until <see cref="DispatcherFrame.Continue"/> is false. <see cref="WakeFrame"/>
    /// runs when that happens, so an implementation may block while it waits for a message. Called on the UI thread.
    /// </summary>
    /// <remarks>A request to end the application must end this loop and stay in force for the loops around it.</remarks>
    protected virtual void RunFrame(DispatcherFrame frame) => throw new NotSupportedException();

    /// <summary>Makes a loop that waits for a message look at its frame again. Called on any thread.</summary>
    protected virtual void WakeFrame() => Post(static () => { });

    private readonly List<DispatcherFrame> _frames = new();

    internal void Enqueue(Action action) => Post(action);

    internal void Push(DispatcherFrame frame)
    {
        if (IsInvokeRequired) throw new InvalidOperationException("Wait on the UI thread.");
        if (!CanPushFrame) throw new NotSupportedException("This platform cannot process messages inside an event. Use an asynchronous operation.");
        if (DispatcherProcessing.IsDisabled) throw new InvalidOperationException("Messages cannot be processed while a frame is being drawn. Start the wait with Post, or await instead.");
        frame.Enter(Wake);
        var previous = SynchronizationContext.Current;
        _frames.Add(frame);
        try
        {
            if (!frame.Continue) return;
            using var suspended = DispatcherNestedWait.Suspend();
            RunFrame(frame);
        }
        finally
        {
            _frames.Remove(frame);
            frame.Leave();
            if (!ReferenceEquals(SynchronizationContext.Current, previous)) SynchronizationContext.SetSynchronizationContext(previous);
        }

        // Any thread may end the frame, also while the platform is already shutting its queue down.
        void Wake() { try { WakeFrame(); } catch (Exception error) { System.Diagnostics.Trace.TraceError(error.ToString()); } }
    }

    internal void EndFrames() { foreach (var frame in _frames.ToArray()) frame.Continue = false; }

    internal static Action<Action>? CaptureBackgroundPost(IMxuiDispatcher? dispatcher)
    {
        if (dispatcher is Contexts.MxuiDispatcherService service) dispatcher = service.ConfiguredDispatcher;
        var context = SynchronizationContext.Current;
        if (dispatcher is SynchronizationContextDispatcher adapter)
        {
            if (!IsUiContext(context)) context = adapter.Current;
            dispatcher = null;
        }
        // Prefer platform priority even when the toolkit installed its own await context.
        if (dispatcher is MxuiDispatcherBase native)
        {
            if (!IsUiContext(context) || context is NativeContext) return native.PostBackground;
            return action =>
            {
                // An inline host can still have an independently queued UI context.
                bool posting = true;
                native.PostBackground(() =>
                {
                    if (posting) context!.Post(Run, action);
                    else action();
                });
                posting = false;
            };
        }
        if (context is NativeContext owner) return owner.PostBackground;
        return IsUiContext(context) ? action => context!.Post(Run, action) : null;

        // Plain SynchronizationContext posts to the pool. Never enumerate UI models there.
        static bool IsUiContext(SynchronizationContext? value) => value is not null &&
            value.GetType() != typeof(SynchronizationContext) && value is not Contexts.MxuiSynchronizationContext;
        static void Run(object? state) => ((Action)state!).Invoke();
    }

    /// <summary>Platform-host scope for a running native UI loop without its own await context.
    /// Existing toolkit contexts are preserved. The scope must be disposed on the UI thread.</summary>
    public static IDisposable? EnterSynchronizationContext(IMxuiDispatcher? dispatcher)
        => dispatcher switch
        {
            Contexts.MxuiDispatcherService service => EnterSynchronizationContext(service.NativeDispatcher),
            MxuiDispatcherBase native => native.EnterSynchronizationContext(),
            _ => null
        };

    public IDisposable EnterSynchronizationContext()
    {
        if(IsInvokeRequired)throw new InvalidOperationException("Enter the continuation context on its native UI thread.");
        if(this is SynchronizationContextDispatcher)throw new NotSupportedException("A context-based dispatcher must provide its own native context.");
        var previous=SynchronizationContext.Current;
        if(previous is not null && previous.GetType()!=typeof(SynchronizationContext) &&
            previous is not Contexts.MxuiSynchronizationContext && !Contexts.ApplicationInitializationExecution.IsPreparationContext(previous))
            return new ContextScope(null,previous);
        var current=new NativeContext(this);SynchronizationContext.SetSynchronizationContext(current);return new ContextScope(current,previous);
    }
    private sealed class NativeContext(MxuiDispatcherBase owner) : SynchronizationContext
    {
        internal void PostBackground(Action action) => owner.PostBackground(action);
        public override SynchronizationContext CreateCopy()=>this;
        public override void Post(SendOrPostCallback callback,object? state)
        {
            if(callback is null)throw new ArgumentNullException(nameof(callback));
            // Always use the native queue, including a UI-thread Task.Yield; Invoke may run inline.
            owner.Post(()=>
            {
                var previous=Current;SetSynchronizationContext(this);
                try { callback(state); }finally { SetSynchronizationContext(previous); }
            });
        }
        public override void Send(SendOrPostCallback callback,object? state)
        {
            if(callback is null)throw new ArgumentNullException(nameof(callback));
            if(owner.IsInvokeRequired)throw new NotSupportedException("Synchronous cross-thread dispatch is unavailable; use an asynchronous operation.");
            callback(state);
        }
    }
    private sealed class ContextScope(SynchronizationContext? installed,SynchronizationContext? previous) : IDisposable
    {
        private readonly int _thread=Environment.CurrentManagedThreadId;private bool _disposed;
        public void Dispose()
        {
            if(_disposed)return;
            if(Environment.CurrentManagedThreadId!=_thread)throw new InvalidOperationException("Restore the continuation context on its UI thread.");
            _disposed=true;if(installed is not null)SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    public void Invoke(Action action)
    {
        if (action is null) throw new ArgumentNullException(nameof(action));
        if (IsInvokeRequired) Post(action); else action();
    }

    public Task InvokeAsync(Action action, CancellationToken cancellationToken = default)
    {
        if (action is null) throw new ArgumentNullException(nameof(action));
        return InvokeAsync(() => { action(); return true; }, cancellationToken);
    }

    public Task<T> InvokeAsync<T>(Func<T> action, CancellationToken cancellationToken = default)
    {
        if (action is null) throw new ArgumentNullException(nameof(action));
        return InvokeAsync(() => Task.FromResult(action()), cancellationToken);
    }

    public Task<T> InvokeAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken = default)
    {
        if (action is null) throw new ArgumentNullException(nameof(action));
        if (cancellationToken.IsCancellationRequested) return Task.FromCanceled<T>(cancellationToken);

        if (!IsInvokeRequired)
        {
            try { return action(); }
            catch (Exception exception) { return Task.FromException<T>(exception); }
        }

        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationTokenRegistration registration = default;
        if (cancellationToken.CanBeCanceled)
        {
            registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
            _ = completion.Task.ContinueWith(_ => registration.Dispose(),
                CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }

        if (completion.Task.IsCompleted) return completion.Task;
        try
        {
            Post(async () =>
            {
                if (completion.Task.IsCompleted) return;
                try { completion.TrySetResult(await action().ConfigureAwait(true)); }
                catch (OperationCanceledException exception) { completion.TrySetCanceled(exception.CancellationToken); }
                catch (Exception exception) { completion.TrySetException(exception); }
            });
        }
        catch (Exception exception) { completion.TrySetException(exception); }

        return completion.Task;
    }
}
