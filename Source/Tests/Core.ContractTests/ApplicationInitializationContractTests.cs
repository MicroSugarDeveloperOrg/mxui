using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public partial class ApplicationInitializationContractTests
{
    private sealed class Hosted : IHostedLifeCycle
    {
        public bool Result = true;
        public ApplicationShutdownCallbacks Callbacks = null!;
        public Task<bool> OnStarting() => Task.FromResult(true);
        public Task<bool> OnStopping() => Task.FromResult(true);
        public Task<bool> OnStopped() => Task.FromResult(true);
        public void RequestShutdown() { }
        public Task<bool> StartApplication(IVirtualView view, ApplicationShutdownCallbacks callbacks)
        { Callbacks = callbacks; return Task.FromResult(Result); }
    }
    private sealed class Lease : IDisposable
    {
        private readonly Action _dispose;
        public Lease(Action dispose) => _dispose = dispose;
        public void Dispose() => _dispose();
    }
    private sealed class ThemeProvider : ISystemThemeProvider, IApplicationInitializationProvider
    {
        public bool Ready;
        public int Starts, Stops;
        public bool IsSupported => true;
        public SystemTheme? GetCurrentTheme() => SystemTheme.Light;
        public event EventHandler<ThemeChangedEventArgs>? Changed { add { } remove { } }
        public void StartWatching() { Assert.IsTrue(Ready); Starts++; }
        public void StopWatching() => Stops++;
        public IEnumerable<ApplicationInitialization> GetInitializations()
        { yield return Init("theme-ready", () => Ready = true); }
    }
    private sealed class TextMeasurer : IMeasureCapability<TextLayoutRequest>, IApplicationInitializationProvider
    {
        public bool IsSupported => true;
        public int Initializations;
        public Size Measure(TextLayoutRequest request) => Size.Zero;
        public IEnumerable<ApplicationInitialization> GetInitializations()
        { yield return Init("text-measurer", () => Initializations++); }
    }

    [TestMethod] public async Task UseAndBuildOnlyDeclareThenRunOrdersByStageAndDependencies()
    {
        var app = new App(); var constructed = 0;
        var before = Init("before", () => app.Events.Add("before"), ApplicationInitializationStage.BeforePlatform);
        var life = new Blocking { App = app, Initializations = new[] { before } };
        var builder = ApplicationBuilder.UseMxuiApp(() => app).Use(() => { constructed++; return life; })
            .UseInitialization(Init("dependent", () => app.Events.Add("dependent"), dependencies: new[] { "feature" }))
            .UseViewHandler(() => new Provider(Init("feature", () => app.Events.Add("feature"), dependencies: new[] { "before" })))
            .UseViewHandler(() => _previous.ViewHandlerProvider);
        Assert.AreEqual(0, constructed); Assert.AreEqual(0, app.Events.Count);
        builder.Build(); Assert.AreEqual(1, constructed); Assert.AreEqual(0, app.Events.Count);
        Assert.IsTrue(await app.RunAsync());
        CollectionAssert.AreEqual(new[] { "before", "platform-start", "feature", "dependent", "app-start", "create", "loop", "app-stop", "platform-stop", "platform-stopped", "app-stopped" }, app.Events);
    }

    [TestMethod] public async Task EquivalentRegistrationRunsOnceAndSameDescriptorDeduplicates()
    {
        var app = new App(); var calls = 0; var init = Init("same", () => calls++, config: "v1");
        Builder(app, new Blocking()).UseInitialization(init).UseInitialization(init)
            .UseInitialization(Init("same", () => calls++, config: "v1")).Build();
        Assert.IsTrue(await app.RunAsync()); Assert.AreEqual(1, calls);
    }

    [TestMethod] public async Task ServiceUseAutomaticallyWaitsForInitializationBeforeListening()
    {
        var app = new App(); var provider = new ThemeProvider();
        Builder(app, new Blocking()).UseSystemTheme(() => provider).Build();
        app.SystemTheme.Changed += (_, _) => { };
        Assert.IsFalse(provider.Ready); Assert.AreEqual(0, provider.Starts);
        Assert.IsTrue(await app.RunAsync());
        Assert.AreEqual(1, provider.Starts); Assert.AreEqual(1, provider.Stops);
    }

    [TestMethod] public async Task PreCancelledStartupDoesNotRunInitializersOrPlatform()
    {
        var app = new App(); var calls = 0; using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        Builder(app, new Blocking()).UseInitialization(Init("init", () => calls++)).Build();
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => app.RunAsync(cancellation.Token));
        Assert.AreEqual(0, calls); Assert.AreEqual(0, app.Events.Count);
        Assert.IsTrue(await app.RunAsync()); Assert.AreEqual(1, calls);
    }

    [TestMethod] public async Task ReplacedCapabilityDoesNotConstructOrInitializeUnusedProvider()
    {
        var app = new App(); var oldCalls = 0; var current = new TextMeasurer();
        Builder(app, new Blocking()).UseCapability<IMeasureCapability<TextLayoutRequest>>(() => { oldCalls++; return new TextMeasurer(); })
            .UseCapability<IMeasureCapability<TextLayoutRequest>>(() => current).Build();
        Assert.AreEqual(0, oldCalls); Assert.AreEqual(0, current.Initializations);
        Assert.IsTrue(await app.RunAsync()); Assert.AreEqual(1, current.Initializations);
    }

    [TestMethod]
    [DataRow("missing")][DataRow("cycle")][DataRow("stage")][DataRow("configuration")][DataRow("callback")]
    public void InvalidGraphsFailBuildWithoutPublishingPartialApplication(string fault)
    {
        var builder = Builder(new App(), new Blocking());
        if (fault == "missing") builder.UseInitialization(Init("a", () => { }, dependencies: new[] { "absent" }));
        if (fault == "cycle") builder.UseInitialization(Init("a", () => { }, dependencies: new[] { "b" })).UseInitialization(Init("b", () => { }, dependencies: new[] { "a" }));
        if (fault == "stage") builder.UseInitialization(Init("a", () => { }, ApplicationInitializationStage.BeforePlatform, dependencies: new[] { "b" })).UseInitialization(Init("b", () => { }));
        if (fault == "configuration") builder.UseInitialization(Init("a", () => { }, config: "1")).UseInitialization(Init("a", () => { }, config: "2"));
        if (fault == "callback") builder.UseInitialization(Init("a", () => { })).UseInitialization(Init("a", () => { }));
        Assert.ThrowsExactly<InvalidOperationException>(() => builder.Build()); Assert.AreSame(_previous, MxuiApplication.SharedApplication);
    }

    [TestMethod] public async Task FailureReleasesCurrentAndPreviousLeasesInReverseAndPreservesError()
    {
        var app = new App(); var released = new List<int>(); var error = new InvalidOperationException("original");
        Builder(app, new Blocking()).UseInitialization(new("one", (context, _) =>
        { context.RegisterCleanup(new Lease(() => released.Add(1))); return Task.CompletedTask; }))
            .UseInitialization(new("two", (context, _) =>
            {
                context.RegisterCleanup(new Lease(() => released.Add(2)));
                context.RegisterCleanup(new Lease(() => throw new Exception("cleanup")));
                throw error;
            }, dependencies: new[] { "one" })).Build();
        var caught = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => app.RunAsync());
        Assert.AreSame(error, caught); CollectionAssert.AreEqual(new[] { 2, 1 }, released);
        Assert.AreEqual(1, app.Errors.Count); Assert.IsFalse(app.Events.Contains("create"));
    }

    [TestMethod] public async Task CancellationAfterAcquisitionRollsBackBeforeViewCreation()
    {
        var app = new App(); using var cancellation = new CancellationTokenSource(); var released = 0;
        Builder(app, new Blocking()).UseInitialization(new("cancel", (context, _) =>
        { context.RegisterCleanup(new Lease(() => released++)); cancellation.Cancel(); return Task.CompletedTask; })).Build();
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => app.RunAsync(cancellation.Token));
        Assert.AreEqual(1, released); Assert.IsFalse(app.Events.Contains("create"));
    }

    private sealed class DormantContext : SynchronizationContext
    {
        public int Posts;
        public override void Post(SendOrPostCallback callback, object? state) => Interlocked.Increment(ref Posts);
    }
    private sealed class AsyncCallbacksApp : MxuiApplication
    {
        public Func<string, Task> Work = null!;
        protected override async Task<bool> OnStarting() { await Work("app-start"); return true; }
        protected override async Task<IVirtualView?> OnCreating() { await Work("create"); return new Panel(); }
        protected override async Task<bool> OnStopping() { await Work("app-stop"); return true; }
        protected override async Task<bool> OnStopped() { await Work("app-stopped"); return true; }
    }
    private sealed class AsyncCallbacksLife : IBlockingLifeCycle
    {
        public Func<string, Task> Work = null!;
        public SynchronizationContext? ExpectedLoopContext;
        public async Task<bool> OnStarting() { await Work("platform-start"); return true; }
        public async Task<bool> OnStopping() { await Work("platform-stop"); return true; }
        public async Task<bool> OnStopped() { await Work("platform-stopped"); return true; }
        public void RequestShutdown() { }
        public Task<bool> RunMessageLoop(IVirtualView view, Action? running)
        { Assert.AreSame(ExpectedLoopContext, SynchronizationContext.Current); running?.Invoke(); return Task.FromResult(true); }
    }
    [TestMethod, DataRow(false), DataRow(true)]
    public void AsyncLifecycleCallbacksCompleteOnUiThreadWithoutNativeLoopPumping(bool hasDormantContext)
    {
        var previous = SynchronizationContext.Current;
        var dormant = hasDormantContext ? new DormantContext() : null;
        var thread = Environment.CurrentManagedThreadId;
        var stages = new List<string>();
        async Task Work(string stage)
        {
            Assert.AreEqual(thread, Environment.CurrentManagedThreadId);
            await Task.Yield(); Assert.AreEqual(thread, Environment.CurrentManagedThreadId);
            await Task.Delay(5); Assert.AreEqual(thread, Environment.CurrentManagedThreadId);
            stages.Add(stage);
        }
        var app = new AsyncCallbacksApp { Work = Work };
        var life = new AsyncCallbacksLife { Work = Work, ExpectedLoopContext = dormant };
        ApplicationBuilder.UseMxuiApp(() => app).Use(() => life).UseViewHandler(() => _previous.ViewHandlerProvider).Build();
        SynchronizationContext.SetSynchronizationContext(dormant);
        try
        {
            var task = app.RunAsync();
            Assert.IsTrue(task.IsCompleted, "Blocking startup and shutdown callbacks must complete before synchronous entry-point waits.");
            Assert.IsTrue(task.GetAwaiter().GetResult());
            Assert.AreSame(dormant, SynchronizationContext.Current);
            Assert.AreEqual(0, dormant?.Posts ?? 0);
            CollectionAssert.AreEqual(new[] { "platform-start", "app-start", "create", "app-stop", "platform-stop", "platform-stopped", "app-stopped" }, stages);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    [TestMethod] public async Task BlockingAsyncPreparationStaysOnCallingThreadAndRestoresContext()
    {
        var app = new App(); var thread = Environment.CurrentManagedThreadId; var previous = SynchronizationContext.Current;
        Builder(app, new Blocking()).UseInitialization(new("async", async (_, _) =>
        {
            Assert.AreEqual(thread, Environment.CurrentManagedThreadId);
            await Task.Yield(); Assert.AreEqual(thread, Environment.CurrentManagedThreadId);
            await Task.Run(() => Thread.Sleep(5)); Assert.AreEqual(thread, Environment.CurrentManagedThreadId);
        })).Build();
        Assert.IsTrue(await app.RunAsync()); Assert.AreSame(previous, SynchronizationContext.Current);
    }

    [TestMethod] public async Task AsyncFailureRestoresStartupContextAndReleasesLeases()
    {
        var app = new App(); var previous = SynchronizationContext.Current; var released = 0;
        Builder(app, new Blocking()).UseInitialization(new("async", async (context, _) =>
        { context.RegisterCleanup(new Lease(() => released++)); await Task.Yield(); throw new InvalidOperationException(); })).Build();
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => app.RunAsync());
        Assert.AreSame(previous, SynchronizationContext.Current); Assert.AreEqual(1, released);
    }

    [TestMethod] public async Task TemporaryPreparationContextDoesNotPoisonFallbackDispatcher()
    {
        var app = new App(); var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        var fallback = new SynchronizationContext(); var dispatcher = new SynchronizationContextDispatcher(fallback);
        SynchronizationContextDispatcher constructed = null!;
        Builder(app, new Blocking()).UseInitialization(new("dispatcher", async (_, _) =>
        {
            Assert.AreSame(SynchronizationContext.Current, dispatcher.Current);
            constructed = new SynchronizationContextDispatcher(fallback);
            await Task.Yield(); Assert.AreSame(SynchronizationContext.Current, constructed.Current);
        })).Build();
        try
        {
            Assert.IsTrue(await app.RunAsync()); Assert.IsNull(SynchronizationContext.Current);
            Assert.AreSame(fallback, dispatcher.Current);
            Assert.AreSame(fallback, constructed.Current);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    [TestMethod] public async Task HostedRunKeepsLeasesUntilStoppingAndIgnoresDuplicateShutdown()
    {
        var app = new App(); var life = new Hosted(); var released = 0;
        Builder(app, life).UseInitialization(new("lease", (context, _) =>
        { context.RegisterCleanup(new Lease(() => released++)); return Task.CompletedTask; })).Build();
        Assert.IsTrue(await app.RunAsync()); Assert.AreEqual(0, released);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => app.RunAsync());
        life.Callbacks.OnStopping!(); Assert.AreEqual(1, released);
        life.Callbacks.OnStopped!(); life.Callbacks.OnStopping!(); life.Callbacks.OnStopped!(); Assert.AreEqual(1, released);
    }

    [TestMethod] public async Task FailedHostedLaunchCannotReleaseNextRunThroughOldCallbacks()
    {
        var app = new App(); var life = new Hosted { Result = false }; var released = 0;
        Builder(app, life).UseInitialization(new("lease", (context, _) =>
        { context.RegisterCleanup(new Lease(() => released++)); return Task.CompletedTask; })).Build();
        Assert.IsFalse(await app.RunAsync()); Assert.AreEqual(1, released); var old = life.Callbacks;
        life.Result = true; Assert.IsTrue(await app.RunAsync());
        old.OnStopping!(); old.OnStopped!(); Assert.AreEqual(1, released);
        life.Callbacks.OnStopped!(); Assert.AreEqual(2, released);
    }

    [TestMethod] public async Task HostedShutdownKeepsInitializationLeaseThroughAsynchronousCheckpoint()
    {
        var checkpoint = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var released = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var app = new App { Stopping = () => checkpoint.Task };
        var life = new Hosted();
        Builder(app, life).UseInitialization(new("storage", (context, _) =>
        {
            context.RegisterCleanup(new Lease(() => released.TrySetResult(true)));
            return Task.CompletedTask;
        })).Build();
        Assert.IsTrue(await app.RunAsync());

        life.Callbacks.OnStopping!();
        life.Callbacks.OnStopped!();
        Assert.IsFalse(released.Task.IsCompleted, "Storage must be available while OnStopping writes its checkpoint.");
        checkpoint.SetResult(true);
        await released.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [TestMethod]
    [DataRow("platform")][DataRow("application")][DataRow("view")][DataRow("loop")]
    public async Task EarlyRejectionReleasesAcquiredResources(string stage)
    {
        var app = new App { StartingResult = stage != "application", HasView = stage != "view" };
        var life = new Blocking { StartingResult = stage != "platform", LoopResult = stage != "loop" }; var released = 0;
        Builder(app, life).UseInitialization(new("lease", (context, _) =>
        { context.RegisterCleanup(new Lease(() => released++)); return Task.CompletedTask; }, ApplicationInitializationStage.BeforePlatform)).Build();
        Assert.IsFalse(await app.RunAsync()); Assert.AreEqual(1, released);
    }

    [TestMethod] public async Task ContextCannotAcquireUnownedResourcesAfterOperationCompleted()
    {
        var app = new App(); ApplicationInitializationContext captured = null!;
        Builder(app, new Blocking()).UseInitialization(new("capture", (context, _) =>
        { captured = context; return Task.CompletedTask; })).Build();
        Assert.IsTrue(await app.RunAsync());
        Assert.ThrowsExactly<InvalidOperationException>(() => captured.RegisterCleanup(new Lease(() => { })));
    }

    [TestMethod] public void MetadataCopiesDependenciesAndRejectsInvalidInput()
    {
        var dependencies = new[] { "original" }; var init = Init("test", () => { }, dependencies: dependencies);
        dependencies[0] = "changed"; Assert.AreEqual("original", init.Dependencies[0]);
        Assert.ThrowsExactly<ArgumentException>(() => Init(" ", () => { }));
        Assert.ThrowsExactly<ArgumentException>(() => Init("test", () => { }, dependencies: new[] { "" }));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Init("test", () => { }, (ApplicationInitializationStage)42));
    }
}
