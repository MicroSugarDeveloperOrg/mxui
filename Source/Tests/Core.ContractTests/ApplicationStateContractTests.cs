using MicroSugar.Mxui.Contexts;
using MicroSugar.Mxui.Android;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class ApplicationStateContractTests
{
    static readonly ApplicationStateSnapshot Active = new(ApplicationVisibility.Foreground, ApplicationActivity.Active, ApplicationExecution.Running);
    sealed class Source : ApplicationStateSourceBase, IDisposable
    {
        public int Starts, Stops, Disposals, CallbackErrors;
        public Action? InitialCallback;
        public bool ThrowStart, ThrowStop;
        public ApplicationStateCapabilities Supported = (ApplicationStateCapabilities)7;
        public override ApplicationStateCapabilities Capabilities => Supported;
        public Action<ApplicationStateSnapshot> Emit = _ => { };
        protected override void StartCore(long version)
        {
            Starts++; Emit = state => Publish(version, state);
            InitialCallback?.Invoke();
            if (ThrowStart) throw new InvalidOperationException("start");
            Emit(Active);
        }
        protected override void StopCore() { Stops++; if (ThrowStop) throw new InvalidOperationException("stop"); }
        protected override void OnCallbackError(Exception error) => CallbackErrors++;
        public void Dispose() => Disposals++;
    }
    sealed class RawSource : IApplicationStateSource
    {
        public ApplicationStateCapabilities Capabilities => ApplicationStateCapabilities.Activity;
        public ApplicationStateSnapshot Snapshot = new(activity: ApplicationActivity.Active);
        public ApplicationStateSnapshot Current => Snapshot;
        public Action? Start;
        public int Stops;
        public bool ThrowRemove;
        public EventHandler<ApplicationStateChangedEventArgs>? Listeners;
        public event EventHandler<ApplicationStateChangedEventArgs>? Changed
        { add => Listeners += value; remove { Listeners -= value; if (ThrowRemove) throw new Exception("remove"); } }
        public void StartWatching() => Start?.Invoke();
        public void StopWatching() => Stops++;
        public void Emit() => Listeners?.Invoke(this, new(ApplicationStateSnapshot.Unknown, Current));
        public void EmitSnapshot(ApplicationStateSnapshot previous, ApplicationStateSnapshot current) => Listeners?.Invoke(this, new(previous, current));
    }
    sealed class App : MxuiApplication
    {
        public List<Exception> Errors = new();
        public Action? Starting;
        public bool Reject;
        protected override Task<bool> OnStarting() { Starting?.Invoke(); return Task.FromResult(!Reject); }
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(new Panel());
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
        protected override void OnError(Exception error) => Errors.Add(error);
    }
    sealed class Hosted(Source source) : IHostedLifeCycle, IApplicationStateLifeCycle
    {
        public IApplicationStateSource ApplicationStateSource => source;
        public ApplicationShutdownCallbacks Callbacks = null!;
        public Action? NativeStarting;
        public bool Reject;
        public Task<bool> OnStarting() { NativeStarting?.Invoke(); return Task.FromResult(!Reject); }
        public Task<bool> OnStopping() => Task.FromResult(true);
        public Task<bool> OnStopped() => Task.FromResult(true);
        public void RequestShutdown() { }
        public Task<bool> StartApplication(IVirtualView view, ApplicationShutdownCallbacks callbacks)
        { Callbacks = callbacks; return Task.FromResult(true); }
    }
    static (App, Hosted, Source) Create()
    {
        TestAppContext.EnsureInitialized();
        var source = new Source(); var life = new Hosted(source); var app = new App { LifeCycle = life };
        return (app, life, source);
    }
    [TestMethod]
    public void SnapshotHasValueEqualityAndIndependentAxes()
    {
        Assert.AreEqual(Active, new ApplicationStateSnapshot(ApplicationVisibility.Foreground, ApplicationActivity.Active, ApplicationExecution.Running));
        Assert.AreNotEqual(Active, new ApplicationStateSnapshot(ApplicationVisibility.Background, ApplicationActivity.Active, ApplicationExecution.Running));
        Assert.AreNotEqual(ApplicationStateSnapshot.Unknown, new ApplicationStateSnapshot(activity: ApplicationActivity.Inactive));
        Assert.ThrowsExactly<ArgumentNullException>(() => ApplicationStateExtensions.GetApplicationState(null!));
    }
    [TestMethod]
    public void OptionalContractDoesNotAddMandatoryApplicationMembers()
    {
        Assert.IsNull(typeof(IMxuiApplication).GetProperty("ApplicationState"));
        var app = new App();
        Assert.AreSame(app.ApplicationState, ((IMxuiApplication)app).GetApplicationState());
        Assert.AreEqual(ApplicationStateCapabilities.None, app.ApplicationState.Capabilities);
        Assert.AreEqual(ApplicationStateSnapshot.Unknown, app.ApplicationState.Current);
    }
    [TestMethod]
    public void SourceDeduplicatesAndMasksUnsupportedAxes()
    {
        var source = new Source { Supported = ApplicationStateCapabilities.Activity }; var changes = 0;
        source.Changed += (_, args) => { changes++; Assert.AreEqual(ApplicationVisibility.Unknown, args.Current.Visibility); Assert.AreEqual(ApplicationExecution.Unknown, args.Current.Execution); };
        source.StartWatching(); source.StartWatching(); source.Emit(Active);
        Assert.AreEqual(1, changes); Assert.AreEqual(1, source.Starts);
        Assert.AreEqual(0, source.CallbackErrors);
        source.StopWatching(); source.StopWatching(); Assert.AreEqual(1, source.Stops);
        Assert.AreEqual(ApplicationStateSnapshot.Unknown, source.Current);
    }
    [TestMethod]
    public void NativeCallbacksFromAnOldLeaseCannotAffectRestart()
    {
        var source = new Source(); source.StartWatching(); var old = source.Emit;
        source.StopWatching(); old(new(ApplicationVisibility.Background)); Assert.AreEqual(ApplicationStateSnapshot.Unknown, source.Current);
        source.StartWatching(); old(new(ApplicationVisibility.Background)); Assert.AreEqual(Active, source.Current);
        source.StopWatching();
    }
    [TestMethod]
    public void DirectSourceSubscriberExceptionsAreIsolated()
    {
        var source = new Source(); var calls = 0;
        source.Changed += (_, _) => throw new Exception("subscriber");
        source.Changed += (_, _) => calls++;
        source.StartWatching(); Assert.AreEqual(1, calls); Assert.AreEqual(1, source.CallbackErrors); source.StopWatching();
    }
    [TestMethod]
    public void SourceStartFailureRollsBackWithoutMaskingOriginal()
    {
        var source = new Source { ThrowStart = true, ThrowStop = true };
        Assert.AreEqual("start", Assert.ThrowsExactly<InvalidOperationException>(source.StartWatching).Message);
        Assert.AreEqual(1, source.Stops); Assert.AreEqual(ApplicationStateSnapshot.Unknown, source.Current);
    }
    [TestMethod]
    public void SourceInitializationAllowsSynchronousStopWithoutPublishingInitialState()
    {
        var source = new Source(); var calls = 0;
        source.InitialCallback = source.StopWatching;
        source.Changed += (_, _) => calls++;
        source.StartWatching(); Assert.AreEqual(1, source.Stops); Assert.AreEqual(0, calls);
        Assert.AreEqual(ApplicationStateSnapshot.Unknown, source.Current);
    }
    [TestMethod]
    public void NoCapabilitiesDoesNotStartOrInventState()
    {
        var source = new Source { Supported = ApplicationStateCapabilities.None };
        var service = new ApplicationStateService(_ => { }); service.Attach(source); service.SetListeningEnabled(true);
        Assert.AreEqual(0, source.Starts); Assert.AreEqual(ApplicationStateSnapshot.Unknown, service.Current);
        service.SetListeningEnabled(false); Assert.AreEqual(0, source.Stops);
    }
    [TestMethod]
    public void OptionalSourceCannotAdvertiseUnsupportedAxesThroughFacade()
    {
        var source = new RawSource { Snapshot = Active }; var changes = 0;
        ApplicationStateSnapshot? observed = null;
        var service = new ApplicationStateService(_ => { }); service.Attach(source); service.SetListeningEnabled(true);
        Assert.AreEqual(ApplicationVisibility.Unknown, service.Current.Visibility); Assert.AreEqual(ApplicationExecution.Unknown, service.Current.Execution);
        service.Changed += (_, args) => { changes++; observed = args.Current; };
        source.EmitSnapshot(Active, new(ApplicationVisibility.Background, ApplicationActivity.Active, ApplicationExecution.Suspended));
        Assert.AreEqual(0, changes); source.EmitSnapshot(ApplicationStateSnapshot.Unknown, Active); Assert.AreEqual(1, changes);
        Assert.AreEqual(ApplicationVisibility.Unknown, observed!.Visibility); Assert.AreEqual(ApplicationExecution.Unknown, observed.Execution);
        service.SetListeningEnabled(false);
    }
    [TestMethod]
    public void SourceReplacementAndRawLateCallbacksCannotCrossLeases()
    {
        var old = new RawSource(); var fresh = new RawSource(); var changes = 0;
        var service = new ApplicationStateService(_ => { }); service.Attach(old); service.SetListeningEnabled(true);
        service.Changed += (_, _) => changes++;
        var late = old.Listeners; service.Attach(fresh);
        late!(old, new(ApplicationStateSnapshot.Unknown, Active)); Assert.AreEqual(0, changes);
        fresh.Emit(); Assert.AreEqual(1, changes); Assert.AreEqual(1, old.Stops);
        service.SetListeningEnabled(false); Assert.AreEqual(1, fresh.Stops);
    }
    [TestMethod]
    public async Task NativeInitializationPrecedesStartAndCurrentStaysFreshWithoutSubscribers()
    {
        var (app, life, source) = Create(); Assert.AreEqual(0, source.Starts);
        life.NativeStarting = () => Assert.AreEqual(0, source.Starts);
        app.Starting = () => { Assert.AreEqual(1, source.Starts); Assert.AreEqual(Active, app.ApplicationState.Current); };
        Assert.IsTrue(await app.RunAsync());
        Assert.AreEqual(0, app.Errors.Count);
        source.Emit(new(ApplicationVisibility.Background, ApplicationActivity.Inactive));
        Assert.AreEqual(ApplicationVisibility.Background, app.ApplicationState.Current.Visibility);
        Assert.AreEqual(0, source.Stops); life.Callbacks.OnStopped!();
        Assert.AreEqual(1, source.Stops); Assert.AreEqual(0, source.Disposals);
    }
    [TestMethod]
    public async Task NativeStartupRejectionDoesNotAcquireListener()
    {
        var (app, life, source) = Create(); life.Reject = true;
        Assert.IsFalse(await app.RunAsync()); Assert.AreEqual(0, source.Starts); Assert.AreEqual(0, source.Stops);
    }
    [TestMethod]
    public async Task ApplicationStartupRejectionAndExceptionReleaseListeners()
    {
        var (app, _, source) = Create(); app.Reject = true;
        Assert.IsFalse(await app.RunAsync()); Assert.AreEqual(1, source.Stops);
        var (other, _, failed) = Create(); failed.ThrowStart = true;
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => other.RunAsync()); Assert.AreEqual(1, failed.Stops);
    }
    [TestMethod]
    public async Task BackgroundAndSuspensionNeverInvokeShutdownAndResumeKeepsLease()
    {
        var (app, life, source) = Create(); await app.RunAsync();
        source.Emit(new(ApplicationVisibility.Background, ApplicationActivity.Inactive, ApplicationExecution.Running));
        Assert.AreEqual(ApplicationExecution.Running, app.ApplicationState.Current.Execution);
        source.Emit(new(ApplicationVisibility.Background, ApplicationActivity.Inactive, ApplicationExecution.Suspended));
        Assert.AreEqual(ApplicationExecution.Suspended, app.ApplicationState.Current.Execution);
        source.Emit(Active); Assert.AreEqual(1, source.Starts); Assert.AreEqual(0, source.Stops);
        life.Callbacks.OnStopped!(); Assert.AreEqual(ApplicationStateSnapshot.Unknown, app.ApplicationState.Current);
    }
    [TestMethod]
    public async Task ConsumerErrorsReachOnErrorAndDoNotCrossNativeBoundary()
    {
        var (app, life, source) = Create(); var calls = 0;
        app.ApplicationState.Changed += (_, _) => throw new InvalidOperationException("consumer");
        app.ApplicationState.Changed += (_, _) => calls++;
        await app.RunAsync(); Assert.AreEqual(1, calls); Assert.AreEqual(1, app.Errors.Count);
        Assert.AreEqual(0, source.CallbackErrors); life.Callbacks.OnStopped!();
    }
    [TestMethod]
    public async Task ShutdownWithinNotificationStopsDeliveryAndRejectsStaleCallback()
    {
        var (app, life, source) = Create(); await app.RunAsync(); var late = source.Emit; var calls = 0;
        app.ApplicationState.Changed += (_, _) => life.Callbacks.OnStopped!();
        app.ApplicationState.Changed += (_, _) => calls++;
        source.Emit(new(ApplicationVisibility.Background)); late(Active);
        Assert.AreEqual(0, calls); Assert.AreEqual(1, source.Stops); Assert.AreEqual(ApplicationStateSnapshot.Unknown, app.ApplicationState.Current);
    }
    [TestMethod]
    public void ServiceRollbackAttemptsAllCleanupAndPreservesStartupException()
    {
        var source = new RawSource { ThrowRemove = true, Start = () => throw new InvalidOperationException("start") };
        var service = new ApplicationStateService(_ => { }); service.Attach(source);
        Assert.AreEqual("start", Assert.ThrowsExactly<InvalidOperationException>(() => service.SetListeningEnabled(true)).Message);
        Assert.AreEqual(1, source.Stops); Assert.IsNull(source.Listeners);
    }
    [TestMethod]
    public void ServiceHandlesReentrantStopDuringStartAndStaleRawCallbacks()
    {
        var source = new RawSource(); var service = new ApplicationStateService(_ => { }); var calls = 0;
        service.Attach(source); service.Changed += (_, _) => { calls++; service.SetListeningEnabled(false); };
        source.Start = source.Emit; service.SetListeningEnabled(true);
        Assert.IsNull(source.Listeners); Assert.AreEqual(ApplicationStateSnapshot.Unknown, service.Current);
        source.Start = null; service.SetListeningEnabled(true); var late = source.Listeners;
        service.SetListeningEnabled(false); late!(source, new(ApplicationStateSnapshot.Unknown, source.Current)); Assert.AreEqual(1, calls);
    }
    [TestMethod]
    public async Task ListenerCleanupErrorIsReportedAndLifecycleCannotChangeWhileRunning()
    {
        var (app, life, source) = Create(); await app.RunAsync(); source.ThrowStop = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => app.LifeCycle = new Hosted(new Source()));
        life.Callbacks.OnStopped!(); Assert.AreEqual(1, app.Errors.Count); Assert.IsInstanceOfType<AggregateException>(app.Errors[0]);
        app.LifeCycle = new Hosted(new Source());
    }
    [TestMethod]
    public void AndroidActivityAggregationDoesNotTreatPauseAsBackground()
    {
        var tracker = new ApplicationActivityTracker<string>(); Assert.AreEqual(ApplicationStateSnapshot.Unknown, tracker.Current);
        tracker.Started("A"); tracker.Resumed("A"); tracker.Resumed("A");
        tracker.Paused("A"); Assert.AreEqual(ApplicationVisibility.Foreground, tracker.Current.Visibility); Assert.AreEqual(ApplicationActivity.Inactive, tracker.Current.Activity);
        tracker.Started("B"); tracker.Resumed("B"); tracker.Stopped("A"); tracker.Stopped("A");
        Assert.AreEqual(ApplicationVisibility.Foreground, tracker.Current.Visibility); Assert.AreEqual(ApplicationActivity.Active, tracker.Current.Activity);
        tracker.Stopped("B"); Assert.AreEqual(ApplicationVisibility.Background, tracker.Current.Visibility);
        Assert.AreEqual(ApplicationExecution.Unknown, tracker.Current.Execution);
        tracker.Clear(); Assert.AreEqual(ApplicationStateSnapshot.Unknown, tracker.Current);
    }
    [TestMethod]
    public void AndroidLatePauseStillMeansStartedAndNotSuspended()
    {
        var tracker = new ApplicationActivityTracker<int>(); tracker.Paused(1);
        Assert.AreEqual(ApplicationVisibility.Foreground, tracker.Current.Visibility);
        Assert.AreEqual(ApplicationActivity.Inactive, tracker.Current.Activity);
        Assert.AreEqual(ApplicationExecution.Unknown, tracker.Current.Execution);
    }
}
