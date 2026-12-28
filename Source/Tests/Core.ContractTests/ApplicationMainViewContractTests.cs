using MicroSugar.Mxui.Contexts;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public class ApplicationMainViewContractTests
{
    private sealed class App : MxuiApplication
    {
        public Window Root = null!;
        public int Creates, Runs, Stopping, Stopped;
        public bool Windowless;
        public Action? Stop;
        public readonly TaskCompletionSource<Exception> Error = new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override void OnError(Exception error) => Error.TrySetResult(error);
        public Action? Running { get; set; }
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() { Creates++; return Task.FromResult<IVirtualView?>(Windowless ? new Panel() : Root); }
        protected override void OnRunning() { Runs++; Running?.Invoke(); }
        protected override Task<bool> OnStopping() { Stopping++; Stop?.Invoke(); return Task.FromResult(true); }
        protected override Task<bool> OnStopped() { Stopped++; return Task.FromResult(true); }
    }
    private sealed class Life : IHostedLifeCycle, IApplicationMainWindowLifeCycle
    {
        public ApplicationShutdownCallbacks Callbacks = null!;
        public IWindow? Bound;
        public int Binds, Shutdowns;
        public bool NotifyRunning = true;
        public Func<IWindow, bool>? Accept;
        public bool TrySetMainWindow(IWindow window) { Binds++; if (Accept?.Invoke(window) == false) return false; Bound = window; return true; }
        public Task<bool> OnStarting() => Task.FromResult(true);
        public Task<bool> OnStopping() => Task.FromResult(true);
        public Task<bool> OnStopped() => Task.FromResult(true);
        public Action? OnRequest;
        public void RequestShutdown() { Shutdowns++; OnRequest?.Invoke(); }
        public Task<bool> StartApplication(IVirtualView view, ApplicationShutdownCallbacks callbacks)
        { Bound = view as IWindow; Callbacks = callbacks; if (NotifyRunning) callbacks.OnRunning?.Invoke(); return Task.FromResult(true); }
    }
    private sealed class Handler : IViewHandler
    {
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;
        public Action? Showing;
        public bool FailContentOnce;
        public int Shows, Closes;
        public void SetVirtualView(IVirtualView view) => VirtualView = view;
        public void UpdateValue(string property)
        { if (FailContentOnce && property == nameof(IWindow.Content)) { FailContentOnce = false; throw new InvalidOperationException("content mapping failed"); } }
        public void DisconnectHandler() { }
        public bool Invoke(string command, object? args = null)
        {
            if (VirtualView is not Window window) return true;
            if (command == nameof(IWindow.Show)) { Shows++; Showing?.Invoke(); window.OnShown(EventArgs.Empty); }
            if (command == nameof(IWindow.Close))
            {
                Closes++; var closing = new WindowClosingEventArgs(true); window.OnClosing(closing);
                if (!closing.Cancel) window.OnClosed(EventArgs.Empty);
            }
            return true;
        }
    }
    private IMxuiApplication _previous = null!;
    private App _app = null!;
    private Life _life = null!;
    [TestInitialize] public void Setup()
    {
        _previous = TestAppContext.EnsureInitialized(); _app = new App(); _life = new Life();
        ApplicationBuilder.UseMxuiApp(() => _app).Use(() => _life).UseViewHandler(() => _previous.ViewHandlerProvider).Build();
        _app.Root = Window();
    }
    [TestCleanup] public void Cleanup()
    {
        _app.Windows.CloseAll(force: true);
        _life.Callbacks?.OnStopping?.Invoke(); _life.Callbacks?.OnStopped?.Invoke();
        MxuiApplication.SharedApplication = _previous;
    }
    private static Window Window()
    {
        var window = new Window(); var handler = new Handler(); handler.SetVirtualView(window); window.Handler = handler; return window;
    }
    private static Handler Handle(Window window) => (Handler)window.Handler!;
    private void Start() => Assert.IsTrue(_app.RunAsync().GetAwaiter().GetResult());

    [TestMethod]
    [DataRow(AppExitMode.OnMainWindowClosed, true)]
    [DataRow(AppExitMode.OnMainWindowClosed, false)]
    [DataRow(AppExitMode.OnLastWindowClosed, true)]
    [DataRow(AppExitMode.OnLastWindowClosed, false)]
    [DataRow(AppExitMode.Never, true)]
    [DataRow(AppExitMode.Never, false)]
    public void ExplicitExitIsIndependentOfAutomaticPolicy(AppExitMode mode, bool windowless)
    {
        _app.ExitMode = mode;
        _app.Windowless = windowless;
        Start();
        if (!windowless) Window().Show();
        Assert.AreEqual(0, _life.Shutdowns);
        Assert.IsTrue(_app.TryShutdown());
        _app.Shutdown();
        Assert.IsTrue(_app.TryShutdown());
        Assert.AreEqual(0, _app.Windows.All.Count);
        Assert.AreEqual(1, _life.Shutdowns);
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void RefusingChildIsAskedOncePerBatch(bool explicitExit, bool nested)
    {
        Start();
        var owner = _app.Root;
        if (nested)
        {
            owner = Window();
            owner.Owner = _app.Root;
            owner.Show();
        }
        var child = Window();
        child.Owner = owner;
        child.Show();
        var sibling = Window();
        sibling.Owner = owner;
        sibling.Show();
        int requests = 0;
        child.Closing += (_, e) => { requests++; e.Cancel = true; };

        if (explicitExit) Assert.IsFalse(_app.TryShutdown());
        else _app.Windows.CloseAll(force: false);

        Assert.AreEqual(1, requests);
        Assert.AreEqual(1, Handle(sibling).Closes);
        Assert.AreEqual(0, Handle(owner).Closes);
        Assert.AreEqual(0, Handle(_app.Root).Closes);
        Assert.AreEqual(nested ? 3 : 2, _app.Windows.All.Count);
        Assert.AreEqual(0, _life.Shutdowns);

        _app.Shutdown();
        Assert.AreEqual(2, requests);
        Assert.AreEqual(0, _app.Windows.All.Count);
        Assert.AreEqual(1, _life.Shutdowns);
    }

    [TestMethod] public void EmptyTrayCanExitByPolicyChange()
    {
        _app.ExitMode = AppExitMode.Never;
        Start();
        _app.Root.Close();
        _app.Windows.CloseAll(force: true);
        Assert.AreEqual(0, _life.Shutdowns);
        _app.ExitMode = AppExitMode.OnLastWindowClosed;
        Assert.AreEqual(1, _life.Shutdowns);
    }

    [TestMethod] public void CancelSuppressesAutomaticMainExitUntilForcedRetry()
    {
        Start();
        var other = Window();
        other.Show();
        other.Closing += (_, e) => e.Cancel = true;
        Assert.IsFalse(_app.TryShutdown());
        Assert.AreEqual(0, _life.Shutdowns);
        Assert.AreEqual(1, _app.Windows.All.Count);
        _app.Shutdown();
        Assert.AreEqual(1, _life.Shutdowns);
        Assert.AreEqual(0, _app.Windows.All.Count);
        Assert.AreEqual(2, Handle(other).Closes);
    }

    [TestMethod] public void ForcedExitEndsModalWaitBeforePlatformEvenWithFaultedListener()
    {
        Start();
        var dialog = Window();
        var wait = dialog.ShowDialogAsync(_app.Root);
        Assert.IsFalse(wait.IsCompleted);
        dialog.Closing += (_, _) => throw new InvalidOperationException("listener");
        bool completed = false;
        _life.OnRequest = () => completed = wait.IsCompleted;
        _app.Shutdown();
        Assert.IsTrue(completed);
        Assert.AreEqual(1, Handle(_app.Root).Closes);
        Assert.AreEqual(1, _life.Shutdowns);
    }

    [TestMethod] public void OnlyActiveLoopAcceptsExitAndCleanupRunsOnce()
    {
        _app.Shutdown();
        Assert.IsFalse(_app.TryShutdown());
        _life.NotifyRunning = false;
        Start();
        _app.Shutdown();
        Assert.IsFalse(_app.TryShutdown());
        Assert.AreEqual(0, _life.Shutdowns);
        _life.Callbacks.OnRunning!.Invoke();
        _app.Root.Closing += (_, _) => _app.Shutdown();
        _app.Shutdown();
        _life.Callbacks.OnStopping!.Invoke();
        _app.Shutdown();
        _life.Callbacks.OnStopping.Invoke();
        _life.Callbacks.OnStopped!.Invoke();
        _life.Callbacks.OnStopped.Invoke();
        Assert.AreEqual(1, _app.Stopping);
        Assert.AreEqual(1, _app.Stopped);
        Assert.AreEqual(1, _life.Shutdowns);
    }

    private sealed class ExitDispatcher : MxuiDispatcherBase
    {
        private readonly int _owner = Environment.CurrentManagedThreadId;
        public volatile Action? Posted;
        public override bool IsInvokeRequired => Environment.CurrentManagedThreadId != _owner;
        protected override void Post(Action action) => Posted = action;
    }

    [TestMethod] public void BackgroundExitQueuesOnUiThread()
    {
        var dispatcher = new ExitDispatcher();
        _app.AttachDispatcherProvider(dispatcher);
        Start();
        Exception? failure = null;
        var worker = new System.Threading.Thread(() =>
        {
            try
            {
                Assert.ThrowsExactly<InvalidOperationException>(() => _app.TryShutdown());
                _app.Shutdown();
            }
            catch (Exception error) { failure = error; }
        }) { IsBackground = true };
        worker.Start();
        Assert.IsTrue(worker.Join(5000));
        Assert.IsNull(failure);
        Assert.AreEqual(0, _life.Shutdowns);
        Assert.IsNotNull(dispatcher.Posted);
        dispatcher.Posted();
        Assert.AreEqual(1, _life.Shutdowns);
    }

    [TestMethod] public void StoppingCanJoinWorkerThatRequestedExit()
    {
        var dispatcher = new ExitDispatcher();
        _app.AttachDispatcherProvider(dispatcher);
        Start();
        var worker = new System.Threading.Thread(_app.Shutdown) { IsBackground = true };
        bool joined = false;
        _app.Stop = () => joined = worker.Join(2000);
        _life.OnRequest = () => _life.Callbacks.OnStopping!.Invoke();
        worker.Start();
        Assert.IsTrue(System.Threading.SpinWait.SpinUntil(() => dispatcher.Posted != null, 5000));
        dispatcher.Posted!();
        Assert.IsTrue(joined, "Shutdown waited for the UI while OnStopping waited for its caller.");
        Assert.AreEqual(1, _app.Stopping);
    }

    [TestMethod] public void QueuedExitFailureReachesApplicationErrorHandler()
    {
        var dispatcher = new ExitDispatcher();
        _app.AttachDispatcherProvider(dispatcher);
        Start();
        var error = new InvalidOperationException("native shutdown failed");
        _life.OnRequest = () => throw error;
        var worker = new System.Threading.Thread(_app.Shutdown) { IsBackground = true };
        worker.Start();
        Assert.IsTrue(worker.Join(5000));
        dispatcher.Posted!();
        Assert.IsTrue(_app.Error.Task.Wait(5000));
        Assert.AreSame(error, _app.Error.Task.Result);
    }

    [TestMethod] public void InitialCreationRemainsSingleEntryAndHandoffDoesNotRestartApplication()
    {
        Start(); var next = Window(); Assert.IsTrue(_app.TryReplaceMainWindow(next));
        Assert.AreSame(next, _app.MainView); Assert.AreSame(next, _life.Bound);
        Assert.AreEqual(1, _app.Creates); Assert.AreEqual(1, _app.Runs); Assert.AreEqual(0, _life.Shutdowns);
        CollectionAssert.AreEqual(new IWindow[] { next }, _app.Windows.All.ToArray());
    }
    [TestMethod] public void AdoptAndShowBeforeClosingLogin()
    {
        Start(); var next = Window(); _app.Root.Closing += (_, _) =>
        { Assert.AreSame(next, _app.MainWindow); Assert.AreSame(next, _life.Bound); Assert.AreEqual(1, Handle(next).Shows); };
        Assert.IsTrue(_app.TryReplaceMainWindow(next));
    }
    [TestMethod] public void ApplicationCanNavigateInsideOnRunning()
    {
        var next = Window(); _app.Running = () => Assert.IsTrue(_app.TryReplaceMainWindow(next)); Start();
        Assert.AreSame(next, _app.MainView); Assert.AreEqual(1, _app.Runs);
    }
    [TestMethod] public void OldCloseExceptionDoesNotRollBackAlreadyShownMainWindow()
    {
        Start(); var next = Window(); _app.Root.Closing += (_, _) => throw new InvalidOperationException("close failed");
        Assert.ThrowsExactly<InvalidOperationException>(() => _app.TryReplaceMainWindow(next));
        Assert.AreSame(next, _app.MainView); Assert.AreSame(next, _life.Bound); Assert.AreEqual(0, _life.Shutdowns);
    }
    [TestMethod]
    [DataRow(AppExitMode.OnMainWindowClosed, 1)]
    [DataRow(AppExitMode.OnLastWindowClosed, 1)]
    [DataRow(AppExitMode.Never, 0)]
    public void ExitPolicyFollowsNewRootNotFirstWindow(AppExitMode mode, int expected)
    {
        _app.ExitMode = mode; Start(); var next = Window(); Assert.IsTrue(_app.TryReplaceMainWindow(next));
        Assert.AreEqual(0, _life.Shutdowns); next.Close(); next.OnClosed(EventArgs.Empty);
        Assert.AreEqual(expected, _life.Shutdowns);
    }
    [TestMethod] public void KeepingPreviousWindowDoesNotMakeItMain()
    {
        Start(); var next = Window(); Assert.IsTrue(_app.TryReplaceMainWindow(next, closePrevious: false));
        Assert.AreEqual(2, _app.Windows.All.Count); Assert.AreEqual(0, Handle(_app.Root).Closes);
        _app.Root.Close(); Assert.AreEqual(0, _life.Shutdowns); next.Close(); Assert.AreEqual(1, _life.Shutdowns);
    }
    [TestMethod] public void CancelledLoginCloseKeepsItSecondaryWithoutUndoingAdoption()
    {
        Start(); _app.Root.Closing += (_, args) => args.Cancel = true; var next = Window();
        Assert.IsTrue(_app.TryReplaceMainWindow(next)); Assert.AreEqual(2, _app.Windows.All.Count);
        Assert.AreSame(next, _app.MainWindow); Assert.AreEqual(0, _life.Shutdowns);
    }
    [TestMethod] public void ShowFailureRestoresRootAndObserversAndCleansTargetThroughClose()
    {
        Start(); var next = Window(); Handle(next).Showing = () => throw new InvalidOperationException("show failed");
        Assert.ThrowsExactly<InvalidOperationException>(() => _app.TryReplaceMainWindow(next));
        Assert.AreSame(_app.Root, _app.MainWindow); Assert.AreSame(_app.Root, _life.Bound);
        CollectionAssert.AreEqual(new IWindow[] { _app.Root }, _app.Windows.All.ToArray()); Assert.AreEqual(0, _life.Shutdowns);
        Assert.IsTrue(_app.TryReplaceMainWindow(Window())); // The reentrancy/exit deferral guard was released.
    }
    [TestMethod] public void PlatformRejectionHasNoRegistryOrNativeShowSideEffects()
    {
        Start(); _life.Accept = _ => false; var next = Window(); Assert.IsFalse(_app.TryReplaceMainWindow(next));
        Assert.AreSame(_app.Root, _app.MainWindow); Assert.AreSame(_app.Root, _life.Bound);
        Assert.AreEqual(0, Handle(next).Shows); Assert.AreEqual(0, Handle(_app.Root).Closes); Assert.AreEqual(1, _life.Binds);
    }
    [TestMethod] public void TargetClosingDuringShowRestoresLoginWithoutShutdown()
    {
        Start(); var next = Window(); Handle(next).Showing = next.Close;
        Assert.IsFalse(_app.TryReplaceMainWindow(next)); Assert.AreSame(_app.Root, _app.MainWindow);
        Assert.AreSame(_app.Root, _life.Bound); Assert.AreEqual(0, _life.Shutdowns);
    }
    [TestMethod] public void BothRootsClosingDuringShowStillRequestsShutdownOnce()
    {
        Start(); var next = Window(); Handle(next).Showing = () => { _app.Root.Close(); next.Close(); };
        Assert.IsFalse(_app.TryReplaceMainWindow(next)); Assert.AreEqual(0, _app.Windows.All.Count); Assert.AreEqual(1, _life.Shutdowns);
    }
    [TestMethod] public void ReentrantHandoffFromShowIsRejected()
    {
        Start(); var next = Window(); Handle(next).Showing = () =>
            Assert.ThrowsExactly<InvalidOperationException>(() => _app.TryReplaceMainWindow(Window()));
        Assert.IsTrue(_app.TryReplaceMainWindow(next));
    }
    [TestMethod] public void SameWindowIsIdempotent()
    {
        Start(); Assert.IsTrue(_app.TryReplaceMainWindow(_app.Root));
        Assert.AreEqual(0, Handle(_app.Root).Shows); Assert.AreEqual(0, Handle(_app.Root).Closes); Assert.AreEqual(0, _life.Binds);
    }
    [TestMethod] public void SingleWindowHostReusesNativeRootAndNeverBindsAnotherWindow()
    {
        _app.AttachWindowManager(false); Start(); var login = new Panel(); _app.Root.Content = login; var main = new Panel();
        Assert.IsFalse(_app.IsMainWindowReplacementSupported); _app.ReplaceMainContent(main);
        Assert.AreSame(_app.Root, _app.MainWindow); Assert.AreSame(main, _app.Root.Content); Assert.AreSame(_app.Root, main.Parent);
        Assert.IsNull(login.Parent); Assert.IsFalse(login.IsDisposed); Assert.AreEqual(1, _app.Windows.All.Count);
        Assert.IsFalse(_app.TryReplaceMainWindow(Window())); Assert.AreEqual(0, _life.Binds); Assert.AreEqual(0, _life.Shutdowns);
    }
    [TestMethod] public void RootContentNavigationAlsoWorksOnDesktop()
    {
        Start(); var content = new Panel(); _app.ReplaceMainContent(content); _app.ReplaceMainContent(content);
        Assert.AreSame(_app.Root, _app.MainWindow); Assert.AreEqual(0, _life.Binds); Assert.AreEqual(0, Handle(_app.Root).Closes);
    }
    [TestMethod] public void NullContentIsRejectedWithoutClearingExistingNativeRoot()
    {
        Start(); var content = new Panel(); _app.ReplaceMainContent(content);
        Assert.ThrowsExactly<ArgumentNullException>(() => _app.ReplaceMainContent(null!));
        Assert.AreSame(content, _app.MainWindow!.Content);
    }
    [TestMethod] public void ContentMappingFailureRollsBackVirtualRootAndParentLinks()
    {
        Start(); var old = new Panel(); _app.Root.Content = old; var next = new Panel(); Handle(_app.Root).FailContentOnce = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => _app.ReplaceMainContent(next));
        Assert.AreSame(old, _app.Root.Content); Assert.AreSame(_app.Root, old.Parent); Assert.IsNull(next.Parent);
    }
    [TestMethod] public void RejectsOwnedDisposedOrNestedRootsBeforeBinding()
    {
        Start(); var owned = Window(); owned.Owner = _app.Root;
        Assert.ThrowsExactly<ArgumentException>(() => _app.TryReplaceMainWindow(owned));
        var disposed = Window(); disposed.Dispose(); Assert.ThrowsExactly<ObjectDisposedException>(() => _app.TryReplaceMainWindow(disposed));
        Assert.ThrowsExactly<ArgumentException>(() => _app.ReplaceMainContent(Window()));
        var parented = new Panel { Parent = new Panel() }; Assert.ThrowsExactly<ArgumentException>(() => _app.ReplaceMainContent(parented));
        var content = new Panel(); content.Dispose(); Assert.ThrowsExactly<ObjectDisposedException>(() => _app.ReplaceMainContent(content));
        Assert.AreEqual(0, _life.Binds);
    }
    [TestMethod] public void MainViewCannotBypassRunningHandoff()
    { Start(); Assert.ThrowsExactly<InvalidOperationException>(() => _app.MainView = Window()); Assert.AreSame(_app.Root, _app.MainView); }
    [TestMethod] public void NavigationRequiresOnRunningAndLateRunningCannotReviveStoppingRun()
    {
        _life.NotifyRunning = false; Start(); Assert.ThrowsExactly<InvalidOperationException>(() => _app.ReplaceMainContent(new Panel()));
        _life.Callbacks.OnRunning?.Invoke(); _app.ReplaceMainContent(new Panel());
        _life.Callbacks.OnStopping?.Invoke(); _life.Callbacks.OnRunning?.Invoke();
        Assert.AreEqual(1, _app.Runs); Assert.ThrowsExactly<InvalidOperationException>(() => _app.ReplaceMainContent(new Panel()));
    }
    [TestMethod] public void CrossThreadNavigationIsRejected()
    {
        Start(); var next = Window(); var uiThread = Environment.CurrentManagedThreadId;
        DrawingUiThreadTest.Run(_ => {
            Assert.AreNotEqual(uiThread, Environment.CurrentManagedThreadId);
            Assert.ThrowsExactly<InvalidOperationException>(() => _app.TryReplaceMainWindow(next));
            return Task.CompletedTask;
        }).GetAwaiter().GetResult();
        Assert.AreSame(_app.Root, _app.MainWindow); Assert.AreEqual(0, _life.Binds);
    }
    [TestMethod] public void RepeatedLoginMainHandoffsIgnoreLateClosedCallbacks()
    {
        Start(); var previous = _app.Root;
        for (var index = 0; index < 5; index++)
        {
            var next = Window(); Assert.IsTrue(_app.TryReplaceMainWindow(next)); previous.OnClosed(EventArgs.Empty);
            Assert.AreSame(next, _app.MainWindow); Assert.AreEqual(1, _app.Windows.All.Count); Assert.AreEqual(0, _life.Shutdowns); previous = next;
        }
        Assert.AreEqual(1, _app.Runs);
    }
    [TestMethod] public void OldOwnedChildrenCloseButNewRootIsNotAnOrphan()
    {
        Start(); var child = Window(); child.Owner = _app.Root; child.Show(); var next = Window();
        Assert.IsTrue(_app.TryReplaceMainWindow(next)); Assert.AreEqual(1, Handle(child).Closes);
        CollectionAssert.AreEqual(new IWindow[] { next }, _app.Windows.All.ToArray()); Assert.AreEqual(0, _life.Shutdowns);
    }
    [TestMethod] public void OwnerAndChildWindowsAsksOwnedWindowsOnceAndARefusalKeepsTheOwnerOpen()
    {
        Start(); var owner = Window(); owner.Show(); var child = Window(); child.Owner = owner; child.Show();
        var asked = 0; var refuse = true; child.Closing += (_, args) => { asked++; args.Cancel = refuse; };
        owner.Close();
        Assert.AreEqual(1, asked, "Standard OwnerAndChildWindows asks the owned window first.");
        CollectionAssert.Contains(_app.Windows.All.ToList(), owner, "A refusing owned window keeps the owner open.");
        refuse = false; owner.Close();
        Assert.AreEqual(2, asked, "Asked once per owner close, not again when it is closed with the owner.");
        CollectionAssert.DoesNotContain(_app.Windows.All.ToList(), owner);
        CollectionAssert.DoesNotContain(_app.Windows.All.ToList(), child, "The owned window closes with its owner.");
    }
    [TestMethod] public void OwnerWindowOnlyClosesOwnedWindowsWithoutAskingThem()
    {
        Start(); var owner = Window(); owner.ClosingBehavior = WindowClosingBehavior.OwnerWindowOnly; owner.Show();
        var child = Window(); child.Owner = owner; child.Show();
        var asked = 0; child.Closing += (_, args) => { asked++; args.Cancel = true; };
        owner.Close();
        Assert.AreEqual(0, asked, "Only the owner is asked.");
        CollectionAssert.DoesNotContain(_app.Windows.All.ToList(), child, "The owned window closes with the owner.");
    }
}
