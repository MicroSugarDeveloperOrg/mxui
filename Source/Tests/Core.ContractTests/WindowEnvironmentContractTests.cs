namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class WindowEnvironmentContractTests
{
    [TestInitialize]
    public void InitializeApplication() => TestAppContext.EnsureInitialized();
    static WindowEnvironmentSnapshot State(double height = 800) => new(
        new Rect(0, 0, 400, height), new Rect(0, 40, 400, height - 60),
        new Thickness(0, 40, 0, 20), new Rect(0, 0, 400, height));

    [TestMethod]
    public void UnknownIsDifferentFromKnownNoOcclusion()
    {
        Assert.IsNull(WindowEnvironmentSnapshot.Unknown.InputPaneOcclusion);
        Assert.IsNull(WindowEnvironmentSnapshot.Unknown.IsInputPaneVisible);
        Assert.IsNull(WindowEnvironmentSnapshot.Unknown.GetContentOcclusion());
        var known = new WindowEnvironmentSnapshot(contentBounds: new Rect(0, 40, 400, 700),
            inputPaneOcclusion: Rect.Zero, isInputPaneVisible: false);
        Assert.AreNotEqual(WindowEnvironmentSnapshot.Unknown, known);
        Assert.AreEqual(Rect.Zero, known.GetContentOcclusion());
    }

    [TestMethod]
    public void ContentProjectionDoesNotApplySafeAreaTwiceOrSubtractKeyboardFromAlreadyResizedContent()
    {
        var overlay = new WindowEnvironmentSnapshot(new Rect(0, 0, 400, 800), new Rect(0, 40, 400, 740),
            new Thickness(0, 40, 0, 20), new Rect(10, 50, 380, 550), new Rect(0, 500, 400, 300), true);
        Assert.AreEqual(new Rect(0, 460, 400, 280), overlay.GetContentOcclusion());
        Assert.AreEqual(new Rect(10, 10, 380, 550), overlay.GetVisibleContentBounds());
        var resized = new WindowEnvironmentSnapshot(contentBounds: new Rect(0, 40, 400, 460),
            inputPaneOcclusion: new Rect(0, 500, 400, 300), isInputPaneVisible: true);
        Assert.AreEqual(Rect.Zero, resized.GetContentOcclusion());
        var floating = new WindowEnvironmentSnapshot(contentBounds: new Rect(0, 40, 400, 740),
            inputPaneOcclusion: new Rect(100, 200, 180, 100), isInputPaneVisible: true);
        Assert.AreEqual(new Rect(100, 160, 180, 100), floating.GetContentOcclusion());
    }

    [TestMethod]
    [DataRow(double.NaN, 1)]
    [DataRow(double.PositiveInfinity, 1)]
    [DataRow(0, -1)]
    public void InvalidGeometryIsRejected(double x, double width)
        => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WindowEnvironmentSnapshot(windowBounds: new Rect(x, 0, width, 1)));

    [TestMethod]
    public void InvalidInsetsAndOverflowAreRejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WindowEnvironmentSnapshot(safeAreaInsets: new Thickness(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WindowEnvironmentSnapshot(safeAreaInsets: new Thickness(double.NaN)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WindowEnvironmentSnapshot(windowBounds: new Rect(double.MaxValue, 0, double.MaxValue, 1)));
    }

    [TestMethod]
    public void WithoutHandlerOrMappingTheFacetRemainsUnknown()
    {
        using var window = new Window();
        var environment = window.GetWindowEnvironment();
        Assert.AreEqual(WindowEnvironmentSnapshot.Unknown, environment.Current);
        var handler = new Handler(window) { Supported = false };
        window.OnPlatformChanged();
        Assert.AreEqual(WindowEnvironmentSnapshot.Unknown, environment.Refresh());
        Assert.AreEqual(0, handler.Starts);
    }

    [TestMethod]
    public void ObservationIsLazyReusedAndDeduplicatedWithNoAutomaticLayoutPolicy()
    {
        using var window = new Window { ClientWidth = 400, ClientHeight = 740 };
        var handler = new Handler(window);
        window.OnPlatformChanged();
        Assert.AreEqual(0, handler.Queries);
        var environment = window.GetWindowEnvironment();
        Assert.AreEqual(State(), environment.Current); Assert.AreEqual(1, handler.Starts);
        var changes = 0; environment.Changed += (_, _) => changes++;
        environment.Refresh(); window.InvalidateWindowEnvironment(); handler.Invalidated!();
        Assert.AreEqual(0, changes); Assert.AreEqual(1, handler.Starts);
        handler.Snapshot = new(contentBounds: new Rect(0, 40, 400, 740),
            inputPaneOcclusion: new Rect(0, 500, 400, 300), isInputPaneVisible: true);
        handler.Invalidated!();
        Assert.AreEqual(1, changes); Assert.AreEqual(handler.Snapshot, environment.Current);
        Assert.AreEqual(400d, window.ClientWidth); Assert.AreEqual(740d, window.ClientHeight);
    }

    [TestMethod]
    public void ClosingStopsBeforeClosedObserversAndRejectsLateCallbacksThenCanReopen()
    {
        using var window = new Window(); var handler = new Handler(window);
        var environment = window.GetWindowEnvironment(); var late = handler.Invalidated!;
        var sawClosed = false;
        window.Closed += (_, _) =>
        { sawClosed = true; Assert.AreEqual(WindowEnvironmentSnapshot.Unknown, environment.Current); Assert.AreEqual(1, handler.Stops); };
        window.OnClosed(EventArgs.Empty);
        Assert.IsTrue(sawClosed);
        var count = handler.Queries; late(); environment.Refresh();
        Assert.AreEqual(count, handler.Queries);
        window.OnShown(EventArgs.Empty);
        Assert.AreEqual(State(), environment.Current); Assert.AreEqual(2, handler.Starts);
        late(); Assert.AreEqual(count + 1, handler.Queries);
    }

    [TestMethod]
    public void HandlerReplacementAndDisconnectDoNotPublishOldNotifications()
    {
        using var window = new Window(); var first = new Handler(window);
        var environment = window.GetWindowEnvironment(); var late = first.Invalidated!;
        var second = new Handler(window) { Snapshot = State(600) };
        Assert.AreEqual(WindowEnvironmentSnapshot.Unknown, environment.Current);
        window.OnPlatformChanged();
        Assert.AreEqual(1, first.Stops); Assert.AreEqual(State(600), environment.Current);
        var queries = first.Queries; late(); Assert.AreEqual(queries, first.Queries);
        window.Handler = null; window.OnPlatformChanged();
        Assert.AreEqual(1, second.Stops); Assert.AreEqual(WindowEnvironmentSnapshot.Unknown, environment.Current);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FailedObservationOrMissingResultRollsBackAndCanRetry(bool omitResult)
    {
        using var window = new Window(); var handler = new Handler(window) { ThrowOnQuery = !omitResult, OmitResult = omitResult };
        var environment = window.GetWindowEnvironment();
        Assert.AreEqual(1, handler.Stops); Assert.AreEqual(WindowEnvironmentSnapshot.Unknown, environment.Current);
        var late = handler.Invalidated!; var queries = handler.Queries; late(); Assert.AreEqual(queries, handler.Queries);
        handler.ThrowOnQuery = handler.OmitResult = false;
        Assert.AreEqual(State(), environment.Refresh()); Assert.AreEqual(2, handler.Starts);
    }

    [TestMethod]
    public void HandlerChangedDuringQueryIsConnectedWithoutAnotherConsumerRead()
    {
        using var window = new Window(); var first = new Handler(window);
        Handler? second = null;
        first.DuringRead = () =>
        {
            first.DuringRead = null;
            second = new Handler(window) { Snapshot = State(600) };
            window.OnPlatformChanged();
        };
        var environment = window.GetWindowEnvironment();
        Assert.AreEqual(State(600), environment.Current);
        Assert.AreEqual(1, first.Stops); Assert.AreEqual(1, second!.Starts);
    }

    [TestMethod]
    public void SynchronousInvalidationDuringQueryIsBoundedAndDoesNotAddObservers()
    {
        using var window = new Window(); var handler = new Handler(window);
        handler.DuringRead = () => handler.Invalidated?.Invoke();
        var environment = window.GetWindowEnvironment();
        Assert.AreEqual(State(), environment.Current);
        Assert.AreEqual(2, handler.Queries); Assert.AreEqual(1, handler.Starts);
        Assert.AreEqual(State(), environment.Refresh());
        Assert.AreEqual(4, handler.Queries); Assert.AreEqual(1, handler.Starts);
    }

    [TestMethod]
    public void CloseDuringQueryDisposesTheUncommittedLease()
    {
        using var window = new Window(); var handler = new Handler(window);
        handler.DuringRead = () => window.OnClosed(EventArgs.Empty);
        var environment = window.GetWindowEnvironment();
        Assert.AreEqual(WindowEnvironmentSnapshot.Unknown, environment.Current);
        Assert.AreEqual(1, handler.Stops);
    }

    [TestMethod]
    public void ThrowingSubscriberDoesNotBlockOtherConsumersAndReentrantCloseStopsOldDelivery()
    {
        using var window = new Window(); var handler = new Handler(window);
        var environment = window.GetWindowEnvironment(); var delivered = 0;
        environment.Changed += (_, _) => throw new InvalidOperationException("consumer");
        environment.Changed += (_, _) => delivered++;
        handler.Snapshot = State(600); handler.Invalidated!(); Assert.AreEqual(1, delivered);
        environment.Changed += (_, args) => { if (args.Current != WindowEnvironmentSnapshot.Unknown) window.OnClosed(EventArgs.Empty); };
        var afterClose = 0;
        environment.Changed += (_, args) => { if (args.Current != WindowEnvironmentSnapshot.Unknown) afterClose++; };
        handler.Snapshot = State(500); handler.Invalidated!();
        Assert.AreEqual(0, afterClose); Assert.AreEqual(WindowEnvironmentSnapshot.Unknown, environment.Current);
    }

    [TestMethod]
    public void CleanupFailureDoesNotPreventWindowCloseOrLeaveStaleCurrent()
    {
        using var window = new Window(); var handler = new Handler(window) { ThrowOnStop = true };
        var environment = window.GetWindowEnvironment(); var closed = false;
        window.Closed += (_, _) => closed = true;
        window.OnClosed(EventArgs.Empty);
        Assert.IsTrue(closed); Assert.AreEqual(1, handler.Stops);
        Assert.AreEqual(WindowEnvironmentSnapshot.Unknown, environment.Current);
    }

    [TestMethod]
    public void LateFirstAccessAfterCloseOrDisposeCannotStartNativeObservation()
    {
        using var closed = new Window(); var closedHandler = new Handler(closed);
        closed.OnClosed(EventArgs.Empty);
        var environment = closed.GetWindowEnvironment();
        Assert.AreEqual(WindowEnvironmentSnapshot.Unknown, environment.Current);
        environment.Refresh(); closed.OnPlatformChanged(); Assert.AreEqual(0, closedHandler.Queries);
        closed.OnShown(EventArgs.Empty); Assert.AreEqual(State(), environment.Current);
        var disposed = new Window(); var disposedHandler = new Handler(disposed);
        disposed.Dispose();
        Assert.AreEqual(WindowEnvironmentSnapshot.Unknown, disposed.GetWindowEnvironment().Refresh());
        disposed.OnPlatformChanged(); Assert.AreEqual(0, disposedHandler.Queries);
    }

    [TestMethod]
    public void DisposeUnsubscribesAndStopsExactlyOnce()
    {
        var window = new Window(); var handler = new Handler(window);
        var environment = window.GetWindowEnvironment(); var late = handler.Invalidated!;
        window.Dispose(); window.Dispose(); window.OnPlatformChanged(); late();
        Assert.AreEqual(1, handler.Stops); Assert.AreEqual(WindowEnvironmentSnapshot.Unknown, environment.Current);
    }

    sealed class Handler : IViewHandler
    {
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;
        public int Queries, Starts, Stops;
        public bool Supported = true, ThrowOnQuery, OmitResult, ThrowOnStop;
        public Action? Invalidated, DuringRead;
        public WindowEnvironmentSnapshot Snapshot = State();
        public Handler(Window window) { VirtualView = window; window.Handler = this; }
        public void SetVirtualView(IVirtualView view) { VirtualView = view; view.Handler = this; }
        public void UpdateValue(string property) { }
        public void DisconnectHandler() { }
        public bool Invoke(string command, object? args = null)
        {
            if (command != WindowEnvironmentRequest.Command || args is not WindowEnvironmentRequest request) return false;
            Queries++; if (!Supported) return false;
            if (request.Invalidated is { } callback)
            {
                Starts++; Invalidated = callback;
                request.Observation = new Lease(() => { Stops++; if (ThrowOnStop) throw new InvalidOperationException("stop"); });
            }
            DuringRead?.Invoke();
            if (ThrowOnQuery) throw new InvalidOperationException("query");
            if (!OmitResult) request.SetResult(Snapshot);
            return true;
        }
    }
    sealed class Lease(Action stop) : IDisposable
    {
        Action? _stop = stop;
        public void Dispose() { var stop = _stop; _stop = null; stop?.Invoke(); }
    }
}
