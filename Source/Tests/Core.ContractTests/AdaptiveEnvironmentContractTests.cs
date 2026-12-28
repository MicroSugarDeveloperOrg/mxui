using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class AdaptiveEnvironmentContractTests
{
    private IMxuiApplication? _previous;
    [TestInitialize] public void Save() => _previous = MxuiApplication.SharedApplication;
    [TestCleanup] public void Restore() => MxuiApplication.SharedApplication = _previous!;

    private sealed class App : MxuiApplication
    {
        public Action<AdaptivePresentationOptions>? Defaults;
        protected override void OnConfigureApplication(ApplicationBuilder builder)
            => builder.UseAdaptivePresentation(options => Defaults?.Invoke(options));
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
    private sealed class Life : IApplicationLifeCycle
    {
        public Task<bool> OnStarting() => Task.FromResult(true);
        public Task<bool> OnStopping() => Task.FromResult(true);
        public Task<bool> OnStopped() => Task.FromResult(true);
        public void RequestShutdown() { }
    }
    private static ApplicationBuilder Builder(App app)
        => ApplicationBuilder.UseMxuiApp(() => app).Use(static () => new Life());

    [TestMethod]
    public void UnknownIsNotAnAssumedDeviceOrInteractionAndFallbackInstallsNothing()
    {
        MxuiApplication.SharedApplication = null!;
        var environment = AdaptiveEnvironment.ForApplication();
        Assert.AreEqual(AdaptiveEnvironmentSnapshot.Unknown, environment.Current);
        Assert.IsNull(MxuiApplication.SharedApplication);
        Assert.IsNull(typeof(IMxuiApplication).GetProperty(nameof(IAdaptiveEnvironmentHost.AdaptiveEnvironment)),
            "Existing application implementations must not gain a mandatory interface member.");
        var value = new AdaptiveEnvironmentSnapshot(AdaptivePlatform.Android);
        Assert.AreEqual(AdaptiveIdiom.Unknown, value.Idiom);
        Assert.AreEqual(AdaptiveInteraction.Unknown, value.Interaction);
        Assert.IsNull(value.Host);
    }

    [TestMethod, DataRow(-1), DataRow(100)]
    public void InvalidEnumValuesAreRejectedBeforeFactoriesRun(int invalid)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new AdaptiveEnvironmentSnapshot((AdaptivePlatform)invalid));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new AdaptiveEnvironmentSnapshot(idiom: (AdaptiveIdiom)invalid));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new AdaptiveEnvironmentSnapshot(interaction: (AdaptiveInteraction)invalid));
        var factoryCalls = 0;
        var builder = Builder(new App()).UseAdaptivePresentation(options =>
        { options.Platform = (AdaptivePlatform)invalid; options.SourceFactory = _ => { factoryCalls++; return new AdaptiveEnvironment(); }; });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => builder.Build()); Assert.AreEqual(0, factoryCalls);
    }

    [TestMethod]
    public void ManualUpdatesPublishWholeSnapshotsOnceAndRejectCrossThreadWrites()
    {
        var environment = new AdaptiveEnvironment(); var events = 0;
        var expected = new AdaptiveEnvironmentSnapshot(AdaptivePlatform.IOS, AdaptiveIdiom.Tablet, AdaptiveInteraction.Touch, "iOS");
        environment.Changed += (_, _) => { events++; Assert.AreEqual(expected, environment.Current); };
        Assert.IsTrue(environment.Update(expected)); Assert.IsFalse(environment.Update(expected)); Assert.AreEqual(1, events);
        // A dedicated thread: an awaited Task.Run may run inline on this (UI) thread and never cross threads.
        System.Exception? crossThread = null;
        var writer = new Thread(() => { try { environment.Update(default); } catch (System.Exception error) { crossThread = error; } });
        writer.Start(); writer.Join();
        Assert.IsInstanceOfType<InvalidOperationException>(crossThread);
        Assert.AreEqual(expected, environment.Current); Assert.AreEqual(1, events);
    }

    [TestMethod]
    [DataRow("WinForms")][DataRow("WinUI")][DataRow("GTK")][DataRow("GTK4")]
    [DataRow("Android")][DataRow("iOS")][DataRow("macOS")][DataRow("Wasm:/custom/mxui.js")]
    public void AllPlatformBundlesSeedHostAndOsWithoutInferringIdiomOrInput(string key)
    {
        var app = new App(); Builder(app).UsePlatform(key, static _ => { }).Build();
        var actual = AdaptiveEnvironment.ForApplication(app).Current;
        var expected = key switch
        {
            "Android" => AdaptivePlatform.Android, "iOS" => AdaptivePlatform.IOS,
            "macOS" => AdaptivePlatform.MacOS, "Wasm:/custom/mxui.js" => AdaptivePlatform.Browser,
            _ => RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? AdaptivePlatform.Windows :
                RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? AdaptivePlatform.MacOS :
                RuntimeInformation.IsOSPlatform(OSPlatform.Linux) ? AdaptivePlatform.Linux : AdaptivePlatform.Unknown
        };
        Assert.AreEqual(expected, actual.Platform);
        Assert.AreEqual(key.StartsWith("Wasm:", StringComparison.Ordinal) ? "Wasm" : key, actual.Host);
        Assert.AreEqual(AdaptiveIdiom.Unknown, actual.Idiom); Assert.AreEqual(AdaptiveInteraction.Unknown, actual.Interaction);
        Assert.AreSame(app.AdaptiveEnvironment, AdaptiveEnvironment.ForApplication());
    }

    [TestMethod]
    public void SharedDefaultsEntryOverridesAndObservedPlatformUseIndependentLayers()
    {
        var source = new AdaptiveEnvironment(new(AdaptivePlatform.Linux, AdaptiveIdiom.Tablet, AdaptiveInteraction.Touch));
        var app = new App { Defaults = options => { options.Idiom = AdaptiveIdiom.Phone; options.Interaction = AdaptiveInteraction.Touch; } };
        Builder(app).UsePlatform("GTK", platform => platform.UseAdaptivePresentation(options => options.SourceFactory = _ => source))
            .UseAdaptivePresentation(options => options.Interaction = AdaptiveInteraction.Pointer).Build();
        var snapshot = app.AdaptiveEnvironment.Current;
        Assert.AreEqual(AdaptivePlatform.Linux, snapshot.Platform); Assert.AreEqual("GTK", snapshot.Host);
        Assert.AreEqual(AdaptiveIdiom.Phone, snapshot.Idiom); Assert.AreEqual(AdaptiveInteraction.Pointer, snapshot.Interaction);
        Assert.AreEqual(AdaptiveIdiom.Tablet, source.Current.Idiom, "Selection overrides must not rewrite observed facts.");
    }

    [TestMethod]
    public void PlatformObservedSourceDefaultsNeverReplaceApplicationOrEntrySources()
    {
        var custom = new AdaptiveEnvironment(new(AdaptivePlatform.Android, AdaptiveIdiom.Tablet));
        var entry = new AdaptiveEnvironment(new(AdaptivePlatform.Android, AdaptiveIdiom.Phone));
        var nativeFactories = 0;
        ApplicationBuilder Platform(ApplicationBuilder builder) => builder.UsePlatform("Android", platform =>
            platform.UseAdaptivePresentation(options => options.SourceFactory ??= _ => { nativeFactories++; return new AdaptiveEnvironment(); }));
        var app = new App { Defaults = options => options.SourceFactory = _ => custom };
        Platform(Builder(app)).Build();
        Assert.AreEqual(AdaptiveIdiom.Tablet, app.AdaptiveEnvironment.Current.Idiom); Assert.AreEqual(0, nativeFactories);
        var overridden = new App { Defaults = options => options.SourceFactory = _ => custom };
        Platform(Builder(overridden)).UseAdaptivePresentation(options => options.SourceFactory = _ => entry).Build();
        Assert.AreEqual(AdaptiveIdiom.Phone, overridden.AdaptiveEnvironment.Current.Idiom); Assert.AreEqual(0, nativeFactories);
    }

    [TestMethod]
    public void UnknownOverrideIsExplicitAndConfigurationsAreFrozenPerBuild()
    {
        var source = new AdaptiveEnvironment(new(AdaptivePlatform.Android, AdaptiveIdiom.Phone, AdaptiveInteraction.Touch));
        AdaptivePresentationOptions? captured = null;
        var app = new App();
        Builder(app).UseAdaptivePresentation(options =>
        { captured = options; options.SourceFactory = _ => source; options.Platform = AdaptivePlatform.Unknown; options.Idiom = AdaptiveIdiom.Unknown; }).Build();
        captured!.Platform = AdaptivePlatform.IOS; captured.Idiom = AdaptiveIdiom.Desktop;
        source.Update(new(AdaptivePlatform.Linux, AdaptiveIdiom.Tablet, AdaptiveInteraction.Pointer));
        Assert.AreEqual(AdaptivePlatform.Unknown, app.AdaptiveEnvironment.Current.Platform);
        Assert.AreEqual(AdaptiveIdiom.Unknown, app.AdaptiveEnvironment.Current.Idiom);
        Assert.AreEqual(AdaptiveInteraction.Pointer, app.AdaptiveEnvironment.Current.Interaction);
    }

    [TestMethod]
    public void MaskedChangesDoNotNotifyAndSourceChangesRemainApplicationLocal()
    {
        var source = new AdaptiveEnvironment(new(AdaptivePlatform.Android, AdaptiveIdiom.Tablet, AdaptiveInteraction.Pointer));
        var first = new App(); Builder(first).UseAdaptivePresentation(options => { options.SourceFactory = _ => source; options.Idiom = AdaptiveIdiom.Phone; }).Build();
        var second = new App(); Builder(second).UseAdaptivePresentation(options => options.Platform = AdaptivePlatform.IOS).Build();
        var events = 0; first.AdaptiveEnvironment.Changed += (_, _) => events++;
        source.Update(new(AdaptivePlatform.Android, AdaptiveIdiom.Desktop, AdaptiveInteraction.Pointer)); Assert.AreEqual(0, events);
        source.Update(new(AdaptivePlatform.Browser, AdaptiveIdiom.Desktop, AdaptiveInteraction.Touch)); Assert.AreEqual(1, events);
        Assert.AreEqual(AdaptivePlatform.Browser, first.AdaptiveEnvironment.Current.Platform);
        Assert.AreEqual(AdaptiveIdiom.Phone, first.AdaptiveEnvironment.Current.Idiom);
        Assert.AreEqual(AdaptiveInteraction.Touch, first.AdaptiveEnvironment.Current.Interaction);
        Assert.AreEqual(AdaptivePlatform.IOS, second.AdaptiveEnvironment.Current.Platform);
    }

    [TestMethod]
    public void NullSourceFactoryResultAndCircularSourcesFailDuringBuild()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() => Builder(new App()).UseAdaptivePresentation(options => options.SourceFactory = _ => null!).Build());
        var app = new App();
        Assert.ThrowsExactly<InvalidOperationException>(() => Builder(app).UseAdaptivePresentation(options => options.SourceFactory = _ => app.AdaptiveEnvironment).Build());
    }

    private sealed class LongLivedSource : IAdaptiveEnvironment
    {
        private EventHandler? _changed;
        internal int Subscribers;
        public AdaptiveEnvironmentSnapshot Current => new(AdaptivePlatform.Linux);
        public event EventHandler? Changed
        { add { _changed += value; Subscribers++; } remove { _changed -= value; Subscribers--; } }
        internal void Notify() => _changed?.Invoke(this, EventArgs.Empty);
    }

    [TestMethod]
    public void BorrowedLongLivedSourcesDoNotKeepDiscardedApplicationsAlive()
    {
        var source = new LongLivedSource(); var application = BuildWeakApplication(source);
        Assert.AreEqual(1, source.Subscribers);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Assert.IsFalse(application.IsAlive, "An observable is not an owner of its consuming application.");
        source.Notify(); Assert.AreEqual(0, source.Subscribers);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private WeakReference BuildWeakApplication(IAdaptiveEnvironment source)
    {
        var app = new App(); Builder(app).UseAdaptivePresentation(options => options.SourceFactory = _ => source).Build();
        MxuiApplication.SharedApplication = _previous!;
        return new WeakReference(app);
    }
}
