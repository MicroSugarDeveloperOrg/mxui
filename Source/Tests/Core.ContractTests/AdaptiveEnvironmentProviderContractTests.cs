namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class AdaptiveEnvironmentProviderContractTests
{
    private sealed class Dispatcher : MxuiDispatcherBase
    {
        private readonly int _thread = Environment.CurrentManagedThreadId;
        internal readonly System.Collections.Concurrent.ConcurrentQueue<Action> Pending = new();
        public override bool IsInvokeRequired => Environment.CurrentManagedThreadId != _thread;
        protected override void Post(Action action) => Pending.Enqueue(action);
        internal void Drain() { while (Pending.TryDequeue(out var action)) action(); }
    }
    private sealed class App : MxuiApplication
    {
        internal App(Dispatcher dispatcher) => AttachDispatcherProvider(dispatcher);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
    private sealed class Source(IMxuiApplication app) : AdaptiveEnvironmentProviderBase(app, "Test.Adaptive",
        new(AdaptivePlatform.Android, host: "Android"))
    {
        internal AdaptiveEnvironmentSnapshot Value = new(AdaptivePlatform.Android, AdaptiveIdiom.Phone, host: "Android");
        internal int Starts, Stops, Reads, Errors;
        internal bool FailStart, FailRead;
        internal Action Callback = () => { };
        protected override AdaptiveEnvironmentSnapshot ReadCurrent()
        { Reads++; if (FailRead) throw new InvalidOperationException("read"); return Value; }
        protected override void StartCore(long version)
        { Starts++; Callback = () => Notify(version); if (FailStart) throw new InvalidOperationException("start"); }
        protected override void StopCore() => Stops++;
        protected override void OnCallbackError(Exception error) => Errors++;
    }
    private static IDisposable Start(Source source, App app)
    {
        var leases = new List<IDisposable>();
        var context = new ApplicationInitializationContext(app, leases.Add);
        source.GetInitializations().Single().Initialize(context, CancellationToken.None).GetAwaiter().GetResult();
        return leases.Single();
    }

    [TestMethod]
    public void NativeWorkIsRunScopedAndStopPublishesTheRestoredSeed()
    {
        var app = new App(new Dispatcher()); var source = new Source(app); var changes = 0;
        app.ConfigureAdaptivePresentation(source, null, null, null);
        source.Changed += (_, _) => changes++;
        Assert.AreEqual(0, source.Reads); Assert.AreEqual(0, source.Starts);
        var lease = Start(source, app);
        Assert.AreEqual(AdaptiveIdiom.Phone, app.AdaptiveEnvironment.Current.Idiom);
        source.Callback(); Assert.AreEqual(1, changes, "Duplicate native state must not emit a second effective change.");
        source.Value = new(AdaptivePlatform.Android, AdaptiveIdiom.Tablet, host: "Android"); source.Callback();
        Assert.AreEqual(AdaptiveIdiom.Tablet, app.AdaptiveEnvironment.Current.Idiom); Assert.AreEqual(2, changes);
        var late = source.Callback; lease.Dispose(); lease.Dispose();
        Assert.AreEqual(1, source.Stops); Assert.AreEqual(3, changes);
        Assert.AreEqual(AdaptiveIdiom.Unknown, app.AdaptiveEnvironment.Current.Idiom);
        var reads = source.Reads; late(); Assert.AreEqual(reads, source.Reads);
        using var next = Start(source, app); late(); Assert.AreEqual(2, source.Starts);
        Assert.AreEqual(AdaptiveIdiom.Tablet, app.AdaptiveEnvironment.Current.Idiom);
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
    [TestMethod]
    public void BackgroundCallbacksDispatchAndQueuedOldGenerationsNeverQueryNativeState()
    {
        var dispatcher = new Dispatcher(); var app = new App(dispatcher); var source = new Source(app);
        var lease = Start(source, app); var reads = source.Reads;
        OnOtherThread(source.Callback); Assert.AreEqual(reads, source.Reads);
        Assert.AreEqual(1, dispatcher.Pending.Count);
        lease.Dispose(); dispatcher.Drain(); Assert.AreEqual(reads, source.Reads);
        using var next = Start(source, app); reads = source.Reads;
        OnOtherThread(source.Callback); dispatcher.Drain(); Assert.AreEqual(reads + 1, source.Reads);
    }

    [TestMethod, DataRow(true), DataRow(false)]
    public void PartialStartupFailuresReleaseOnceAndAllowANewRun(bool failStart)
    {
        var app = new App(new Dispatcher()); var source = new Source(app) { FailStart = failStart, FailRead = !failStart };
        var leases = new List<IDisposable>(); var context = new ApplicationInitializationContext(app, leases.Add);
        Assert.ThrowsExactly<InvalidOperationException>(() => source.GetInitializations().Single().Initialize(context, CancellationToken.None).GetAwaiter().GetResult());
        leases.Single().Dispose(); Assert.AreEqual(1, source.Stops);
        source.FailStart = source.FailRead = false; using var next = Start(source, app);
        Assert.AreEqual(AdaptiveIdiom.Phone, source.Current.Idiom);
    }

    [TestMethod]
    public void CancellationAcquiresNothingAndBadObserversCannotEscapeNativeCallbacks()
    {
        var app = new App(new Dispatcher()); var source = new Source(app);
        var context = new ApplicationInitializationContext(app, _ => Assert.Fail("Cancelled initialization cannot acquire a lease."));
        Assert.ThrowsExactly<OperationCanceledException>(() => source.GetInitializations().Single().Initialize(context, new CancellationToken(true)).GetAwaiter().GetResult());
        Assert.AreEqual(0, source.Starts);
        var notified = 0; source.Changed += (_, _) => throw new InvalidOperationException("observer"); source.Changed += (_, _) => notified++;
        using var lease = Start(source, app); Assert.AreEqual(1, source.Errors); Assert.AreEqual(1, notified);
        source.Value = new(AdaptivePlatform.Android, AdaptiveIdiom.Tablet); source.Callback();
        Assert.AreEqual(2, source.Errors); Assert.AreEqual(2, notified);
    }
}
