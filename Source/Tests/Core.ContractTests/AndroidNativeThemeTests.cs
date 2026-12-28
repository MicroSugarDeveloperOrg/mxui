using MicroSugar.Mxui.Android;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class AndroidNativeThemeTests
{
    [TestMethod]
    public void ManualThemeUpdatesConnectedAndLateNativeControlsWithoutChangingSystemFacts()
    {
        using var fixture = new Fixture(); var first = new List<ThemeVariant>(); var second = new List<ThemeVariant>();
        using var a = fixture.Registry.Register(first.Add); using var b = fixture.Registry.Register(second.Add);
        Assert.AreEqual(1, fixture.System.Starts); fixture.App.RequestedThemeVariant = ThemeVariant.Dark;
        Assert.AreEqual(ThemeVariant.Dark, first.Last()); Assert.AreEqual(ThemeVariant.Dark, second.Last()); Assert.AreEqual(SystemTheme.Light, fixture.System.Current);
        var late = new List<ThemeVariant>(); using var c = fixture.Registry.Register(late.Add); Assert.AreEqual(ThemeVariant.Dark, late.Single());
        fixture.App.RequestedThemeVariant = ThemeVariant.Light; Assert.AreEqual(ThemeVariant.Light, late.Last());
    }
    [TestMethod]
    public void ExplicitChoiceIgnoresSystemEventsAndDefaultResumesSystemTheme()
    {
        using var fixture = new Fixture(); var values = new List<ThemeVariant>(); using var lease = fixture.Registry.Register(values.Add);
        fixture.App.RequestedThemeVariant = ThemeVariant.Light; var before = values.Count; fixture.System.Emit(SystemTheme.Dark);
        Assert.AreEqual(before, values.Count); fixture.App.RequestedThemeVariant = ThemeVariant.Default;
        Assert.AreEqual(ThemeVariant.Dark, values.Last()); fixture.System.Emit(SystemTheme.Light); Assert.AreEqual(ThemeVariant.Light, values.Last());
    }
    [TestMethod]
    public void WorkerNotificationsCoalesceToTheLatestChoiceAndRetiredQueueCannotReachNewLeases()
    {
        using var fixture = new Fixture(); var values = new List<ThemeVariant>(); var lease = fixture.Registry.Register(values.Add); fixture.Dispatcher.Queued = true;
        fixture.App.RequestedThemeVariant = ThemeVariant.Dark; fixture.App.RequestedThemeVariant = ThemeVariant.Light; fixture.App.RequestedThemeVariant = ThemeVariant.Dark;
        Assert.AreEqual(1, fixture.Dispatcher.Pending.Count); Assert.AreEqual(1, values.Count); fixture.Dispatcher.Drain(); Assert.AreEqual(ThemeVariant.Dark, values.Last());
        fixture.App.RequestedThemeVariant = ThemeVariant.Light; lease.Dispose(); var replacement = new List<ThemeVariant>(); using var next = fixture.Registry.Register(replacement.Add);
        fixture.Dispatcher.Drain(); Assert.AreEqual(ThemeVariant.Light, replacement.Single()); Assert.AreEqual(2, values.Count);
    }
    [TestMethod]
    public void LastLeaseUnsubscribesAndDisposedControlsReceiveNoUpdates()
    {
        using var fixture = new Fixture(); var writes = 0; var a = fixture.Registry.Register(_ => writes++); var b = fixture.Registry.Register(_ => writes++);
        a.Dispose(); Assert.AreEqual(0, fixture.System.Stops); fixture.App.RequestedThemeVariant = ThemeVariant.Dark; Assert.AreEqual(3, writes);
        b.Dispose(); b.Dispose(); Assert.AreEqual(1, fixture.System.Stops); fixture.App.RequestedThemeVariant = ThemeVariant.Light; Assert.AreEqual(3, writes);
        using var fresh = fixture.Registry.Register(_ => writes++); Assert.AreEqual(2, fixture.System.Starts); Assert.AreEqual(4, writes);
    }
    [TestMethod]
    public void RegistrationFailureRollsBackItsSubscriptions()
    {
        using var fixture = new Fixture(); Assert.ThrowsExactly<InvalidOperationException>(() => fixture.Registry.Register(_ => throw new InvalidOperationException("native apply")));
        Assert.AreEqual(1, fixture.System.Starts); Assert.AreEqual(1, fixture.System.Stops);
        using var next = fixture.Registry.Register(_ => { }); Assert.AreEqual(2, fixture.System.Starts);
    }
    [TestMethod]
    public void ReentrantThemeChangeCannotRestoreAnOldVariantOnRemainingControls()
    {
        using var fixture = new Fixture(); var values = new List<ThemeVariant>(); var firstValues = new List<ThemeVariant>();
        using var first = fixture.Registry.Register(value => { firstValues.Add(value); if (Equals(value, ThemeVariant.Dark)) fixture.App.RequestedThemeVariant = ThemeVariant.Light; });
        using var second = fixture.Registry.Register(values.Add); fixture.App.RequestedThemeVariant = ThemeVariant.Dark;
        Assert.AreEqual(ThemeVariant.Light, fixture.App.ActualThemeVariant); Assert.IsTrue(values.All(value => Equals(value, ThemeVariant.Light)));
        Assert.AreEqual(ThemeVariant.Light, firstValues.Last());
    }
    [TestMethod]
    public void NotificationRetiresAnAbandonedSubscription()
    {
        using var fixture = new Fixture();
        var reference = RegisterAndForget(fixture.Registry);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.IsFalse(reference.IsAlive);
        fixture.App.RequestedThemeVariant = ThemeVariant.Dark;
        Assert.AreEqual(1, fixture.System.Stops);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference RegisterAndForget(AndroidNativeThemeRegistry registry)
    {
        var target = new List<ThemeVariant>();
        var lease = registry.Register(target.Add);
        GC.KeepAlive(lease);
        return new WeakReference(target);
    }

    private sealed class Fixture : IDisposable
    {
        private readonly IMxuiApplication _previous = MxuiApplication.SharedApplication;
        internal readonly MxuiApplication App; internal readonly ThemeProvider System = new(); internal readonly Dispatcher Dispatcher = new(); internal readonly AndroidNativeThemeRegistry Registry;
        internal Fixture()
        {
            MxuiApplication.SharedApplication = null!; App = TestAppContext.EnsureInitialized(); App.AttachDispatcherProvider(Dispatcher); App.AttachSystemThemeProvider(System);
            Registry = new(App);
        }
        public void Dispose() { App.AttachSystemThemeProvider(null); App.AttachDispatcherProvider(null); MxuiApplication.SharedApplication = _previous; }
    }
    private sealed class ThemeProvider : ISystemThemeProvider
    {
        public bool IsSupported => true; public SystemTheme Current = SystemTheme.Light; public int Starts, Stops;
        public SystemTheme? GetCurrentTheme() => Current; public void StartWatching() => Starts++; public void StopWatching() => Stops++;
        public event EventHandler<ThemeChangedEventArgs>? Changed;
        internal void Emit(SystemTheme value) { Current = value; Changed?.Invoke(this, new(value)); }
    }
    private sealed class Dispatcher : IMxuiDispatcher
    {
        internal bool Queued; internal readonly Queue<Action> Pending = new(); public bool IsInvokeRequired => Queued;
        public void Invoke(Action action) { if (Queued) Pending.Enqueue(action); else action(); }
        internal void Drain() { while (Pending.Count > 0) Pending.Dequeue()(); }
        public Task InvokeAsync(Action action, CancellationToken cancellationToken = default) { action(); return Task.CompletedTask; }
        public Task<T> InvokeAsync<T>(Func<T> action, CancellationToken cancellationToken = default) => Task.FromResult(action());
        public Task<T> InvokeAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken = default) => action();
    }
}
