using System.Collections.Concurrent;
using MicroSugar.Mxui;
namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public sealed class DispatcherContinuationContextTests
{
    private sealed class QueueDispatcher : MxuiDispatcherBase
    {
        private readonly int _thread=Environment.CurrentManagedThreadId;
        internal readonly ConcurrentQueue<Action> Queue=new();
        public override bool IsInvokeRequired=>Environment.CurrentManagedThreadId!=_thread;
        protected override void Post(Action action)=>Queue.Enqueue(action);
        internal void PumpOne() { Assert.IsTrue(Queue.TryDequeue(out var action));action!(); }
    }
    private sealed class ToolkitContext : SynchronizationContext { }
    [TestMethod]public void AwaitReturnsToNativeUiAndYieldNeverRunsInline()
    {
        var old=SynchronizationContext.Current;SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            var dispatcher=new QueueDispatcher();using var context=dispatcher.EnterSynchronizationContext();var ui=Environment.CurrentManagedThreadId;
            var pending=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            async Task Work() { await pending.Task;Assert.AreEqual(ui,Environment.CurrentManagedThreadId);await Task.Yield();Assert.AreEqual(ui,Environment.CurrentManagedThreadId); }
            var task=Work();Task.Run(pending.SetResult).GetAwaiter().GetResult();Assert.IsTrue(SpinWait.SpinUntil(()=>!dispatcher.Queue.IsEmpty,5000));
            Assert.IsFalse(task.IsCompleted);dispatcher.PumpOne();Assert.IsFalse(task.IsCompleted,"Task.Yield must enqueue rather than re-enter synchronously.");
            dispatcher.PumpOne();task.GetAwaiter().GetResult();Assert.AreSame(SynchronizationContext.Current,SynchronizationContext.Current!.CreateCopy());
        }
        finally { SynchronizationContext.SetSynchronizationContext(old); }
    }
    [TestMethod]public void ExistingToolkitContextIsPreservedAndScopeRestoresOnException()
    {
        var old=SynchronizationContext.Current;var toolkit=new ToolkitContext();SynchronizationContext.SetSynchronizationContext(toolkit);
        try { var dispatcher=new QueueDispatcher();using(dispatcher.EnterSynchronizationContext())Assert.AreSame(toolkit,SynchronizationContext.Current);Assert.AreSame(toolkit,SynchronizationContext.Current);
            SynchronizationContext.SetSynchronizationContext(null);try { using var scope=dispatcher.EnterSynchronizationContext();throw new IOException(); }catch(IOException) { }
            Assert.IsNull(SynchronizationContext.Current);
        }
        finally { SynchronizationContext.SetSynchronizationContext(old); }
    }
    // A dedicated thread: Task.Run(...).GetAwaiter().GetResult() may run the task inline on the waiting (UI) thread when the
    // pool is busy, which silently turns a cross-thread check into a same-thread one.
    private static void OnOtherThread(Action action)
    {
        System.Exception? failure = null;
        var thread = new System.Threading.Thread(() => { try { action(); } catch (System.Exception error) { failure = error; } });
        thread.Start(); thread.Join();
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
    [TestMethod]public void CrossThreadSendIsExplicitlyRejectedAndEnterRequiresUi()
    {
        var old=SynchronizationContext.Current;SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            var dispatcher=new QueueDispatcher();using var scope=dispatcher.EnterSynchronizationContext();var context=SynchronizationContext.Current!;
            OnOtherThread(()=> { Assert.ThrowsExactly<NotSupportedException>(()=>context.Send(_=>{ },null));Assert.ThrowsExactly<InvalidOperationException>(()=>dispatcher.EnterSynchronizationContext()); });
            var called=false;context.Send(_=>called=true,null);Assert.IsTrue(called);
        }
        finally { SynchronizationContext.SetSynchronizationContext(old); }
    }
    [TestMethod]public void ApplicationDispatcherWrapperInstallsNativeContext()
    {
        var old=SynchronizationContext.Current;SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            var dispatcher=new QueueDispatcher();var service=new MicroSugar.Mxui.Contexts.MxuiDispatcherService();service.Attach(dispatcher);
            using(MxuiDispatcherBase.EnterSynchronizationContext(service))
            {
                Assert.IsNotNull(SynchronizationContext.Current);
                var completed=false;SynchronizationContext.Current.Post(_=>completed=true,null);
                Assert.IsFalse(completed);dispatcher.PumpOne();Assert.IsTrue(completed);
            }
            Assert.IsNull(SynchronizationContext.Current);
        }
        finally { SynchronizationContext.SetSynchronizationContext(old); }
    }
    [TestCategory("Performance")]
    [TestMethod]public void TenThousandQueuedContinuationsHaveBoundedCost()
    {
        var old=SynchronizationContext.Current;SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            var dispatcher=new QueueDispatcher();using var scope=dispatcher.EnterSynchronizationContext();var context=SynchronizationContext.Current!;
            var before=GC.GetAllocatedBytesForCurrentThread();var clock=System.Diagnostics.Stopwatch.StartNew();var count=0;
            for(var i=0;i<10000;i++)context.Post(_=>count++,null);
            while(!dispatcher.Queue.IsEmpty)dispatcher.PumpOne();clock.Stop();var allocated=GC.GetAllocatedBytesForCurrentThread()-before;
            Assert.AreEqual(10000,count);Console.WriteLine($"Native context 10000: {clock.Elapsed.TotalMilliseconds:F3}ms, {allocated}B");
            Assert.IsLessThan(3000d,clock.Elapsed.TotalMilliseconds);Assert.IsLessThan(32000000L,allocated);
        }
        finally { SynchronizationContext.SetSynchronizationContext(old); }
    }
}
