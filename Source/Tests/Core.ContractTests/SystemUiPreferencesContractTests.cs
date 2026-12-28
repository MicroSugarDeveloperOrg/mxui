using MicroSugar.Mxui.Contexts;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class SystemUiPreferencesContractTests
{
    static readonly SystemUiPreferencesSnapshot Initial = new(SystemContrastPreference.NoPreference, false, 1);
    sealed class Provider : SystemUiPreferencesProviderBase, IDisposable
    {
        public SystemUiPreferenceCapabilities Supported = (SystemUiPreferenceCapabilities)31;
        public SystemUiPreferenceCapabilities Notifications = (SystemUiPreferenceCapabilities)31;
        public override SystemUiPreferenceCapabilities Capabilities => Supported;
        public override SystemUiPreferenceCapabilities NotificationCapabilities => Notifications;
        public SystemUiPreferencesSnapshot Value = Initial;
        public int Starts, Stops, Reads, Errors, Disposals;
        public bool ThrowStart, ThrowStop, ThrowRead;
        public Action? DuringStart;
        public Action ChangedFromNative = () => { };
        protected override SystemUiPreferencesSnapshot ReadCurrent() { Reads++; if (ThrowRead) throw new InvalidOperationException("read"); return Value; }
        protected override void StartCore(long version) { Starts++; ChangedFromNative = () => Notify(version); DuringStart?.Invoke(); if (ThrowStart) throw new InvalidOperationException("start"); }
        protected override void StopCore() { Stops++; if (ThrowStop) throw new InvalidOperationException("stop"); }
        protected override void OnCallbackError(Exception error) => Errors++;
        public void Dispose() => Disposals++;
    }
    sealed class App : MxuiApplication
    {
        public List<Exception> Errors = new();
        public bool Reject;
        public Action? Starting;
        protected override Task<bool> OnStarting() { Starting?.Invoke(); return Task.FromResult(!Reject); }
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(new Panel());
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
        protected override void OnError(Exception error) => Errors.Add(error);
    }
    sealed class ThemeProvider : ISystemThemeProvider
    {
        public int Starts, Stops;
        public bool IsSupported => true;
        public SystemTheme? GetCurrentTheme() => SystemTheme.Light;
        public void StartWatching() => Starts++;
        public void StopWatching() => Stops++;
        public event EventHandler<ThemeChangedEventArgs>? Changed { add { } remove { } }
    }
    sealed class Hosted : IHostedLifeCycle
    {
        public ApplicationShutdownCallbacks Callbacks = null!;
        public bool Reject;
        public Action? Starting;
        public Task<bool> OnStarting() { Starting?.Invoke(); return Task.FromResult(!Reject); }
        public Task<bool> OnStopping() => Task.FromResult(true);
        public Task<bool> OnStopped() => Task.FromResult(true);
        public Task<bool> StartApplication(IVirtualView view, ApplicationShutdownCallbacks callbacks) { Callbacks = callbacks; return Task.FromResult(true); }
        public void RequestShutdown() { }
    }
    static (App, Hosted, Provider) Create()
    {
        TestAppContext.EnsureInitialized(); var provider = new Provider(); var life = new Hosted(); var app = new App { LifeCycle = life };
        app.AttachSystemUiPreferencesProvider(provider); return (app, life, provider);
    }
    [TestMethod]
    public void FactsStayIndependentAndUnknownIsNotFalseOrOne()
    {
        Assert.AreNotEqual(SystemUiPreferencesSnapshot.Unknown, Initial);
        var value = new SystemUiPreferencesSnapshot(SystemContrastPreference.More, true, textSizeCategory: "Large");
        Assert.IsNull(value.TextScaleFactor); Assert.IsNull(value.ForcedColors);
        Assert.AreEqual(value, new SystemUiPreferencesSnapshot(SystemContrastPreference.More, true, textSizeCategory: "Large"));
        Assert.AreNotEqual(value, new SystemUiPreferencesSnapshot(SystemContrastPreference.More, true, textSizeCategory: "large"));
        Assert.AreEqual(value.GetHashCode(), new SystemUiPreferencesSnapshot(SystemContrastPreference.More, true, textSizeCategory: "Large").GetHashCode());
    }
    [TestMethod]
    public void InvalidScalarOrContrastIsRejectedWithoutReflection()
    {
        foreach (var invalid in new[] { 0d, -1, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SystemUiPreferencesSnapshot(textScaleFactor: invalid));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SystemUiPreferencesSnapshot((SystemContrastPreference)100));
        Assert.IsNull(new SystemUiPreferencesSnapshot(textSizeCategory: "").TextSizeCategory);
    }
    [TestMethod]
    public void OptionalApplicationContractKeepsOldMandatorySurface()
    {
        var app = new App();
        Assert.IsNull(typeof(IMxuiApplication).GetProperty("SystemUiPreferences"));
        Assert.AreSame(app.SystemUiPreferences, ((IMxuiApplication)app).GetSystemUiPreferences());
        Assert.AreEqual(SystemUiPreferenceCapabilities.None, app.SystemUiPreferences.Capabilities);
        Assert.AreEqual(SystemUiPreferencesSnapshot.Unknown, app.SystemUiPreferences.Refresh());
        Assert.ThrowsExactly<ArgumentNullException>(() => SystemUiPreferencesExtensions.GetSystemUiPreferences(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => TestAppContext.CreateBuilder().UseSystemUiPreferences(null!));
    }
    [TestMethod]
    public void BuilderDefersNativeInitializationUntilRun()
    {
        var old = MxuiApplication.SharedApplication; var provider = new Provider();
        try
        {
            var builder = TestAppContext.CreateBuilder().UseSystemUiPreferences(() => provider);
            Assert.AreEqual(0, provider.Starts);
            var app = builder.Build(); Assert.AreEqual(0, provider.Starts); Assert.AreEqual(0, provider.Reads);
            Assert.AreEqual(SystemUiPreferencesSnapshot.Unknown, app.GetSystemUiPreferences().Current);
        }
        finally { MxuiApplication.SharedApplication = old; }
    }
    [TestMethod]
    public void InitialSnapshotAndExplicitRefreshDeduplicateAndMaskCapabilities()
    {
        var provider = new Provider { Supported = SystemUiPreferenceCapabilities.ReducedMotion }; var calls = 0;
        provider.Changed += (_, _) => calls++;
        provider.StartWatching(); provider.StartWatching(); provider.Refresh(); provider.ChangedFromNative();
        Assert.AreEqual(1, calls); Assert.AreEqual(1, provider.Starts);
        Assert.AreEqual(SystemContrastPreference.Unknown, provider.Current.Contrast); Assert.IsNull(provider.Current.TextScaleFactor);
        provider.Value = new(reducedMotion: true); provider.Refresh(); Assert.AreEqual(2, calls);
        provider.StopWatching(); provider.StopWatching(); Assert.AreEqual(1, provider.Stops);
        var reads = provider.Reads; provider.Refresh(); Assert.AreEqual(reads, provider.Reads); Assert.AreEqual(SystemUiPreferencesSnapshot.Unknown, provider.Current);
    }
    [TestMethod]
    public void OldCallbacksCannotReadNativeOrModifyAResumedLease()
    {
        var provider = new Provider(); provider.StartWatching(); var late = provider.ChangedFromNative;
        provider.StopWatching(); var reads = provider.Reads; late(); Assert.AreEqual(reads, provider.Reads);
        provider.StartWatching(); reads = provider.Reads; late(); Assert.AreEqual(reads, provider.Reads); Assert.AreEqual(Initial, provider.Current);
        provider.StopWatching();
    }
    [TestMethod]
    public void NativeNotificationReadFailureIsIsolatedButExplicitRefreshReportsFailure()
    {
        var provider = new Provider(); provider.StartWatching(); provider.ThrowRead = true;
        provider.ChangedFromNative(); Assert.AreEqual(1, provider.Errors); Assert.AreEqual(Initial, provider.Current);
        Assert.ThrowsExactly<InvalidOperationException>(() => provider.Refresh()); provider.StopWatching();
    }
    [TestMethod]
    public void PartialStartFailurePreservesOriginalAndStopsResourceLease()
    {
        var provider = new Provider { ThrowStart = true, ThrowStop = true };
        Assert.AreEqual("start", Assert.ThrowsExactly<InvalidOperationException>(provider.StartWatching).Message);
        Assert.AreEqual(1, provider.Stops); Assert.AreEqual(SystemUiPreferencesSnapshot.Unknown, provider.Current);
    }
    [TestMethod]
    public void ReentrantStopDuringNativeRegistrationDoesNotPublishInitialValue()
    {
        var provider = new Provider(); var calls = 0; provider.DuringStart = provider.StopWatching;
        provider.Changed += (_, _) => calls++;
        provider.StartWatching(); Assert.AreEqual(0, provider.Reads); Assert.AreEqual(0, calls); Assert.AreEqual(1, provider.Stops);
    }
    [TestMethod]
    public void DirectSubscriberErrorDoesNotCrossNativeBoundaryOrBlockOtherSubscribers()
    {
        var provider = new Provider(); var calls = 0;
        provider.Changed += (_, _) => throw new InvalidOperationException(); provider.Changed += (_, _) => calls++;
        provider.StartWatching(); Assert.AreEqual(1, calls); Assert.AreEqual(1, provider.Errors); provider.StopWatching();
    }
    [TestMethod]
    public async Task NativeStartPrecedesPreferencesAndCacheStaysFreshWithoutSubscribers()
    {
        var (app, life, provider) = Create(); life.Starting = () => Assert.AreEqual(0, provider.Starts);
        app.Starting = () => { Assert.AreEqual(1, provider.Starts); Assert.AreEqual(Initial, app.SystemUiPreferences.Current); };
        await app.RunAsync(); Assert.AreEqual(0, app.Errors.Count);
        provider.Value = new(SystemContrastPreference.More, true, 1.5); provider.ChangedFromNative();
        Assert.AreEqual(provider.Value, app.SystemUiPreferences.Current); Assert.AreEqual(0, provider.Stops);
        life.Callbacks.OnStopped!(); Assert.AreEqual(1, provider.Stops); Assert.AreEqual(0, provider.Disposals);
        var reads = provider.Reads; app.SystemUiPreferences.Refresh(); Assert.AreEqual(reads, provider.Reads);
    }
    [TestMethod]
    public async Task StartupRejectedOrThrowsReleasesOrNeverAcquiresPreferences()
    {
        var (app, life, provider) = Create(); life.Reject = true; Assert.IsFalse(await app.RunAsync()); Assert.AreEqual(0, provider.Starts);
        var (rejected, _, started) = Create(); rejected.Reject = true; Assert.IsFalse(await rejected.RunAsync()); Assert.AreEqual(1, started.Stops);
        var (failed, _, broken) = Create(); broken.ThrowStart = true; await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => failed.RunAsync()); Assert.AreEqual(1, broken.Stops);
    }
    [TestMethod]
    public async Task UserErrorsReachOnErrorAndReentrantShutdownGatesRemainingHandlers()
    {
        var (app, life, provider) = Create(); var calls = 0;
        app.SystemUiPreferences.Changed += (_, _) => throw new InvalidOperationException("consumer");
        app.SystemUiPreferences.Changed += (_, _) => calls++;
        await app.RunAsync(); Assert.AreEqual(1, calls); Assert.AreEqual(1, app.Errors.Count); Assert.AreEqual(0, provider.Errors);
        app.SystemUiPreferences.Changed += (_, _) => life.Callbacks.OnStopped!();
        app.SystemUiPreferences.Changed += (_, _) => Assert.Fail("Stopped lease must not continue dispatch");
        provider.Value = new(reducedMotion: true); provider.ChangedFromNative();
        Assert.AreEqual(2, app.Errors.Count); Assert.AreEqual(1, provider.Stops); Assert.AreEqual(0, provider.Errors);
    }
    [TestMethod]
    public void NotificationCapabilitiesAreClampedAndQueryOnlyProviderStillRefreshes()
    {
        var provider = new Provider { Supported = SystemUiPreferenceCapabilities.TextScale, Notifications = SystemUiPreferenceCapabilities.Contrast };
        var service = new SystemUiPreferencesService(_ => { }); service.Attach(provider);
        Assert.AreEqual(SystemUiPreferenceCapabilities.None, service.NotificationCapabilities);
        service.SetListeningEnabled(true); Assert.AreEqual(1d, service.Current.TextScaleFactor);
        provider.Value = new(textScaleFactor: 2); Assert.AreEqual(2d, service.Refresh().TextScaleFactor);
        service.SetListeningEnabled(false);
    }
    [TestMethod]
    public void CapabilityDiscoveryCanStartFromNoneAfterPlatformInitialization()
    {
        var provider = new Provider { Supported = SystemUiPreferenceCapabilities.None };
        provider.DuringStart = () => provider.Supported = SystemUiPreferenceCapabilities.ReducedMotion;
        var service = new SystemUiPreferencesService(_ => { }); service.Attach(provider); service.SetListeningEnabled(true);
        Assert.AreEqual(SystemUiPreferenceCapabilities.ReducedMotion, service.Capabilities); Assert.AreEqual(false, service.Current.ReducedMotion);
        service.SetListeningEnabled(false);
    }
    [TestMethod]
    public void ReplacingProviderStopsOldLeaseAndIgnoresCapturedNativeCallback()
    {
        var old = new Provider(); var next = new Provider { Value = new(reducedMotion: true) };
        var service = new SystemUiPreferencesService(_ => { }); service.Attach(old); service.SetListeningEnabled(true); var late = old.ChangedFromNative;
        service.Attach(next); Assert.AreEqual(1, old.Stops); late(); Assert.AreEqual(true, service.Current.ReducedMotion);
        service.SetListeningEnabled(false); Assert.AreEqual(1, next.Stops);
    }
    [TestMethod]
    public async Task StopErrorIsReportedWithoutBlockingOtherServiceCleanup()
    {
        var (app, life, provider) = Create(); var theme = new ThemeProvider();
        app.AttachSystemThemeProvider(theme); app.SystemTheme.StartWatching();
        await app.RunAsync(); Assert.AreEqual(1, theme.Starts); provider.ThrowStop = true;
        life.Callbacks.OnStopped!(); Assert.AreEqual(1, app.Errors.Count); Assert.IsInstanceOfType<AggregateException>(app.Errors[0]);
        Assert.AreEqual(1, theme.Stops);
        Assert.AreEqual(SystemUiPreferencesSnapshot.Unknown, app.SystemUiPreferences.Current);
    }
}
