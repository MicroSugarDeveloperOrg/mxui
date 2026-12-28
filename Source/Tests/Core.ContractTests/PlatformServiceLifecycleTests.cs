using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class PlatformServiceLifecycleTests
{
    sealed class Provider : IDisplayProvider, ISystemThemeProvider, IClipboardProvider, IPointerMonitorProvider, IDisposable
    {
        public int Starts, Stops, Disposals;
        public bool ThrowOnStart, ThrowOnStop;
        public Action? DuringStart;
        public bool Listening;
        public bool IsSupported => true;
        public bool IsTextSupported => true;
        public bool IsImageSupported => true;
        public bool IsChangedNotificationSupported => true;
        public PointerMonitorMode Mode => PointerMonitorMode.None;
        public IReadOnlyList<Display> GetAllDisplays() => Array.Empty<Display>();
        public Display? FromPoint(double x, double y) => null;
        public SystemTheme? GetCurrentTheme() => SystemTheme.Light;
        public PointerState? Poll() => null;
        public bool IsPointerDown(MouseButton button) => false;
        public Task<string?> GetTextAsync() => Task.FromResult<string?>(null);
        public Task<bool> SetTextAsync(string? text) => Task.FromResult(text is not null);
        public Task<ClipboardImage?> GetImageAsync() => Task.FromResult<ClipboardImage?>(null);
        public Task<bool> SetImageAsync(ClipboardImage image) => Task.FromResult(true);
        public void StartWatching() { Starts++; DuringStart?.Invoke(); Listening = true; if (ThrowOnStart) throw new InvalidOperationException("start"); }
        public void StopWatching() { Stops++; Listening = false; if (ThrowOnStop) throw new InvalidOperationException("stop"); }
        public void Dispose() => Disposals++;
        public event EventHandler? Changed;
        public EventHandler? Capture() => Changed;
        event EventHandler<DisplayChangedEventArgs>? IDisplayProvider.Changed { add => DisplayChanged += value; remove => DisplayChanged -= value; }
        event EventHandler<ThemeChangedEventArgs>? ISystemThemeProvider.Changed { add => ThemeChanged += value; remove => ThemeChanged -= value; }
        event EventHandler<PointerStateChangedEventArgs>? IPointerMonitorProvider.Changed { add => PointerChanged += value; remove => PointerChanged -= value; }
        EventHandler<DisplayChangedEventArgs>? DisplayChanged;
        EventHandler<ThemeChangedEventArgs>? ThemeChanged;
        EventHandler<PointerStateChangedEventArgs>? PointerChanged;
        public void Emit()
        {
            Changed?.Invoke(this, EventArgs.Empty);
            DisplayChanged?.Invoke(this, new());
            ThemeChanged?.Invoke(this, new(SystemTheme.Dark));
            PointerChanged?.Invoke(this, new(new PointerState()));
        }
    }

    sealed class App : MxuiApplication
    {
        public Func<Task<bool>> Starting = () => Task.FromResult(true);
        public Func<Task<bool>> Stopping = () => Task.FromResult(true);
        public Func<Task<IVirtualView?>> Creating = () => Task.FromResult<IVirtualView?>(new Panel());
        public List<Exception> Errors = new();
        protected override Task<bool> OnStarting() => Starting();
        protected override Task<IVirtualView?> OnCreating() => Creating();
        protected override Task<bool> OnStopping() => Stopping();
        protected override Task<bool> OnStopped() => Task.FromResult(true);
        protected override void OnError(Exception error) => Errors.Add(error);
    }
    sealed class Blocking : IBlockingLifeCycle
    {
        public Action? DuringLoop, Stopped;
        public bool LoopResult = true;
        public bool StartingResult = true;
        public Task<bool> OnStarting() => Task.FromResult(StartingResult);
        public Task<bool> OnStopping() => Task.FromResult(true);
        public Task<bool> OnStopped() { Stopped?.Invoke(); return Task.FromResult(true); }
        public void RequestShutdown() { }
        public Task<bool> RunMessageLoop(IVirtualView mainView, Action? onRunning) { DuringLoop?.Invoke(); onRunning?.Invoke(); return Task.FromResult(LoopResult); }
    }
    sealed class Hosted : IHostedLifeCycle
    {
        public ApplicationShutdownCallbacks Callbacks = null!;
        public bool Result = true;
        public Action? Stopped;
        public Task<bool> OnStarting() => Task.FromResult(true);
        public Task<bool> OnStopping() => Task.FromResult(true);
        public Task<bool> OnStopped() { Stopped?.Invoke(); return Task.FromResult(true); }
        public void RequestShutdown() { }
        public Task<bool> StartApplication(IVirtualView mainView, ApplicationShutdownCallbacks callbacks) { Callbacks = callbacks; return Task.FromResult(Result); }
    }
    static (App App, Provider[] Providers) Create(IApplicationLifeCycle lifecycle, bool subscribe = true)
    {
        TestAppContext.EnsureInitialized();
        var app = new App { LifeCycle = lifecycle };
        var providers = Enumerable.Range(0, 4).Select(_ => new Provider()).ToArray();
        app.AttachDisplayProvider(providers[0]); app.AttachSystemThemeProvider(providers[1]);
        app.AttachClipboardProvider(providers[2]); app.AttachPointerMonitorProvider(providers[3]);
        if (subscribe)
        {
            app.Displays.Changed += (_, _) => { };
            app.SystemTheme.Changed += (_, _) => { };
            app.Clipboard.Changed += (_, _) => { };
            app.PointerMonitor.Changed += (_, _) => { };
        }
        return (app, providers);
    }
    static void Released(Provider[] providers)
    {
        foreach (var p in providers) { Assert.AreEqual(1, p.Stops); Assert.AreEqual(0, p.Disposals); }
    }
    [TestMethod]
    public async Task StartupDefersSubscriptionsAndShutdownStopsBeforeNativeTeardown()
    {
        var life = new Blocking(); var (app, ps) = Create(life);
        foreach (var p in ps) Assert.AreEqual(0, p.Starts);
        life.DuringLoop = () => { foreach (var p in ps) Assert.AreEqual(1, p.Starts); };
        life.Stopped = () => Released(ps);
        Assert.IsTrue(await app.RunAsync()); Released(ps);
        foreach (var p in ps) p.Emit();
        app.Clipboard.StartWatching(); app.Displays.StartWatching();
        foreach (var p in ps) Assert.AreEqual(1, p.Starts, "关闭后不得因显式请求恢复监听。");
    }
    [TestMethod]
    public async Task NoSubscribersDoesNotStartAnyWatchers()
    {
        var (app, ps) = Create(new Blocking(), false);
        Assert.IsTrue(await app.RunAsync());
        foreach (var p in ps) { Assert.AreEqual(0, p.Starts); Assert.AreEqual(0, p.Stops); }
    }
    [TestMethod]
    public async Task NativeInitializationRejectionNeverAcquiresWatchers()
    {
        var (app, ps) = Create(new Blocking { StartingResult = false });
        Assert.IsFalse(await app.RunAsync());
        foreach (var p in ps) { Assert.AreEqual(0, p.Starts); Assert.AreEqual(0, p.Stops); }
    }
    [TestMethod]
    public void ShutdownDuringNativeStartDoesNotLeaveAPartialListenerAlive()
    {
        var svc = new ClipboardService(); var provider = new Provider(); svc.Attach(provider);
        provider.DuringStart = () => svc.SetListeningEnabled(false);
        svc.Changed += (_, _) => { };
        Assert.IsFalse(provider.Listening);
        Assert.IsNull(provider.Capture());
    }
    [TestMethod]
    public async Task StartupRejectedOrViewMissingReleasesAllWatchers()
    {
        foreach (var missingView in new[] { false, true })
        {
            var (app, ps) = Create(new Blocking());
            if (missingView) app.Creating = () => Task.FromResult<IVirtualView?>(null);
            else app.Starting = () => Task.FromResult(false);
            Assert.IsFalse(await app.RunAsync()); Released(ps);
        }
    }
    [TestMethod]
    public async Task StartupExceptionRollsBackPartiallyStartedWatchers()
    {
        var (app, ps) = Create(new Blocking()); ps[1].ThrowOnStart = true;
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => app.RunAsync());
        Assert.AreEqual(1, ps[0].Stops); Assert.AreEqual(1, ps[1].Stops);
        Assert.AreEqual(0, ps[2].Starts); Assert.AreEqual(0, ps[3].Starts);
    }
    [TestMethod]
    public async Task CleanupFailureDoesNotLeakOtherServicesOrDisposeBorrowedProviders()
    {
        var (app, ps) = Create(new Blocking()); ps[3].ThrowOnStop = true;
        Assert.IsTrue(await app.RunAsync()); Released(ps);
        Assert.AreEqual(1, app.Errors.Count);
        Assert.IsInstanceOfType<AggregateException>(app.Errors[0]);
    }
    [TestMethod]
    public async Task HostedSuccessKeepsWatchingUntilShutdownEvenWithoutStoppingCallback()
    {
        var life = new Hosted(); var (app, ps) = Create(life);
        Assert.IsTrue(await app.RunAsync());
        foreach (var p in ps) Assert.AreEqual(0, p.Stops);
        life.Stopped = () => Released(ps);
        life.Callbacks.OnStopped!(); Released(ps);
    }
    [TestMethod]
    public async Task HostedAndBlockingLaunchFailureReleaseWatchers()
    {
        foreach (var lifecycle in new IApplicationLifeCycle[] { new Hosted { Result = false }, new Blocking { LoopResult = false } })
        {
            var (app, ps) = Create(lifecycle);
            Assert.IsFalse(await app.RunAsync()); Released(ps);
        }
    }
    [TestMethod]
    public async Task HostedStoppingCompletesBeforeStoppedAndDuplicateShutdownIsIgnored()
    {
        var life = new Hosted(); var (app, ps) = Create(life);
        var stopping = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopped = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stoppingCalls = 0; var stoppedCalls = 0;
        app.Stopping = () => { stoppingCalls++; return stopping.Task; };
        life.Stopped = () => { stoppedCalls++; stopped.TrySetResult(true); };
        Assert.IsTrue(await app.RunAsync());
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => app.RunAsync());
        life.Callbacks.OnStopping!(); life.Callbacks.OnStopping!();
        Released(ps); Assert.AreEqual(1, stoppingCalls);
        life.Callbacks.OnStopped!(); life.Callbacks.OnStopped!();
        Assert.AreEqual(0, stoppedCalls, "异步 OnStopping 未完成时不可销毁平台资源。");
        stopping.SetResult(true);
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.AreEqual(1, stoppedCalls); Released(ps);
    }
    [TestMethod]
    public async Task UserStartupAndLoopExceptionsPreserveOriginalErrorAndReleaseWatchers()
    {
        foreach (var inLoop in new[] { false, true })
        {
            var life = new Blocking(); var (app, ps) = Create(life);
            var error = new InvalidOperationException("original");
            if (inLoop) life.DuringLoop = () => throw error;
            else app.Starting = () => throw error;
            var caught = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => app.RunAsync());
            Assert.AreSame(error, caught); Released(ps);
        }
    }
    [TestMethod]
    public void ClipboardShutdownRejectsLateCallbackAndResumesSubscriptions()
    {
        var svc = new ClipboardService(); var provider = new Provider(); svc.Attach(provider);
        var received = 0; svc.Changed += (_, _) => received++;
        var late = provider.Capture(); svc.SetListeningEnabled(false);
        late!(provider, EventArgs.Empty); Assert.AreEqual(0, received);
        svc.SetListeningEnabled(true);
        late!(null, EventArgs.Empty); Assert.AreEqual(0, received, "旧订阅的回调即使 sender=null 也必须拒绝。");
        provider.Emit();
        Assert.AreEqual(1, received); Assert.AreEqual(2, provider.Starts);
        svc.SetListeningEnabled(false);
    }
    [TestMethod]
    public void ClipboardPartialStartupFailureUnsubscribesAndCanRetry()
    {
        var svc = new ClipboardService(); var provider = new Provider { ThrowOnStart = true }; svc.Attach(provider);
        var received = 0;
        Assert.ThrowsExactly<InvalidOperationException>(() => svc.Changed += (_, _) => received++);
        provider.Emit(); Assert.AreEqual(0, received); Assert.AreEqual(1, provider.Stops);
        provider.ThrowOnStart = false; svc.StartWatching(); provider.Emit(); Assert.AreEqual(1, received);
        svc.SetListeningEnabled(false);
    }
}
