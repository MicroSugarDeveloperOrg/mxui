using System.Diagnostics;
using System.Globalization;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Localization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
namespace ApplicationServices.Tests;


public sealed partial class SystemLanguageControlTextTests
{
    internal sealed class UiContext : SynchronizationContext
    {
        private readonly Queue<(SendOrPostCallback Callback,object? State)> _queue=new();
        public readonly int ThreadId=Environment.CurrentManagedThreadId;
        public override void Post(SendOrPostCallback callback,object? state){lock(_queue){_queue.Enqueue((callback,state));Monitor.PulseAll(_queue);}}
        public void Run(Func<Task> action)
        {
            var previous=Current;SetSynchronizationContext(this);
            try
            {
                var task=action();task.ConfigureAwait(false).GetAwaiter().OnCompleted(()=>Post(_=>{},null));
                while(!task.IsCompleted)
                {
                    (SendOrPostCallback Callback,object? State) work;
                    lock(_queue){while(_queue.Count==0&&!task.IsCompleted)if(!Monitor.Wait(_queue,10000))throw new TimeoutException("UI test queue timed out.");if(task.IsCompleted)break;work=_queue.Dequeue();}
                    SetSynchronizationContext(this);work.Callback(work.State);
                }
                task.GetAwaiter().GetResult();
            }
            finally{SetSynchronizationContext(previous);}
        }
    }
    internal sealed class Dispatcher : IMxuiDispatcher
    {
        public UiContext? Context;
        public bool IsInvokeRequired => Context is { } context&&Environment.CurrentManagedThreadId!=context.ThreadId;
        public void Invoke(Action action){if(IsInvokeRequired)_=InvokeAsync(action);else action();}
        public Task InvokeAsync(Action action,CancellationToken token=default)=>InvokeAsync(()=>{action();return true;},token);
        public Task<T> InvokeAsync<T>(Func<T> action,CancellationToken token=default)
        {
            token.ThrowIfCancellationRequested();if(!IsInvokeRequired)return Task.FromResult(action());
            var completion=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            Context!.Post(_=>{try{token.ThrowIfCancellationRequested();completion.TrySetResult(action());}catch(Exception error){completion.TrySetException(error);}},null);return completion.Task;
        }
        public async Task<T> InvokeAsync<T>(Func<Task<T>> action,CancellationToken token=default)=>await(await InvokeAsync<Task<T>>(action,token));
    }
    private sealed class TestRoot : IVirtualView
    {
        public IViewHandler? Handler { get; set; }
        public IVirtualView? Parent { get; set; }
    }

    internal sealed class Life : IBlockingLifeCycle
    {
        public Task<bool> OnStarting()=>Task.FromResult(true);
        public Task<bool> OnStopping()=>Task.FromResult(true);
        public Task<bool> OnStopped()=>Task.FromResult(true);
        public void RequestShutdown() { }
        public Func<Task>? RunBody { get; set; }
        public async Task<bool> RunMessageLoop(IVirtualView view, Action? running = null)
        {
            if (RunBody is { } body)
            {
                running?.Invoke();
                await body();
            }
            return false;
        }
    }
    internal sealed class App : MxuiApplication
    {
        public Action<ApplicationBuilder>? Configure = default;
        protected override void OnConfigureApplication(ApplicationBuilder builder) => Configure?.Invoke(builder);
        public Func<Task>? Creating;
        public Dispatcher TestDispatcher=new();
        public List<Exception> Errors=new();
        protected override void OnError(Exception error)=>Errors.Add(error);
        protected override Task<bool> OnStarting()=>Task.FromResult(true);
        protected override Task<bool> OnStopping()=>Task.FromResult(true);
        protected override Task<bool> OnStopped()=>Task.FromResult(true);
        protected override async Task<IVirtualView?> OnCreating()
        {
            if (Creating is not null) await Creating();
            return LifeCycle is Life { RunBody: not null } ? new TestRoot() : null;
        }
    }
    internal static Task Run(App app, Func<Task> body, bool runInMessageLoop = false)
    {
        var context=new UiContext();app.TestDispatcher.Context=context;
        context.Run(async () =>
        {
            if (runInMessageLoop) ((Life)app.LifeCycle).RunBody = body;
            else app.Creating = body;
            Assert.IsFalse(await app.RunAsync());
            Assert.AreEqual(0, app.Errors.Count, string.Join("\n", app.Errors));
        });
        return Task.CompletedTask;
    }
}
