using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.HarmonyOS.Tests;

[TestClass]
public sealed unsafe class HarmonyOSBridgeContractTests
{
    internal sealed class TestHarmonyOSApp : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }

    [TestMethod]
    public void AdaptivePlatformHarmonyOSIsAcceptedAcrossCoreValidators()
    {
        var condition = new AdaptiveCondition(platform: AdaptivePlatform.HarmonyOS, idiom: AdaptiveIdiom.Phone);
        Assert.IsTrue(condition.Matches(new AdaptiveEnvironmentSnapshot(AdaptivePlatform.HarmonyOS, AdaptiveIdiom.Phone, AdaptiveInteraction.Touch, "HarmonyOS")));
        Assert.IsFalse(condition.Matches(new AdaptiveEnvironmentSnapshot(AdaptivePlatform.Android, AdaptiveIdiom.Phone, AdaptiveInteraction.Touch, "Android")));

        var host = new BindableObject();
        Adaptive.SetPlatform(host, AdaptivePlatform.HarmonyOS);
        Assert.AreEqual(AdaptivePlatform.HarmonyOS, Adaptive.GetPlatform(host));
    }

    [TestMethod]
    public void AdaptiveEnvironmentClassifiesPhoneFoldableTabletTwoInOneAndTv()
    {
        const int FoldUnknown = 0;
        const int FoldFull = 1;
        const int FoldMain = 2;

        var phone = AdaptiveEnvironmentProvider.Classify(HarmonyOSDeviceFormFactor.Phone, 390, FoldMain);
        Assert.AreEqual(AdaptiveIdiom.Phone, phone.Idiom);
        Assert.AreEqual(AdaptiveInteraction.Touch, phone.Interaction);

        var foldedOpen = AdaptiveEnvironmentProvider.Classify(HarmonyOSDeviceFormFactor.Phone, 390, FoldFull);
        Assert.AreEqual(AdaptiveIdiom.Tablet, foldedOpen.Idiom);

        var wide = AdaptiveEnvironmentProvider.Classify(HarmonyOSDeviceFormFactor.Unknown, 680, FoldUnknown);
        Assert.AreEqual(AdaptiveIdiom.Tablet, wide.Idiom);

        var pc = AdaptiveEnvironmentProvider.Classify(HarmonyOSDeviceFormFactor.TwoInOne, 1440, 0);
        Assert.AreEqual(AdaptiveIdiom.Desktop, pc.Idiom);
        Assert.AreEqual(AdaptiveInteraction.Pointer, pc.Interaction);

        var tv = AdaptiveEnvironmentProvider.Classify(HarmonyOSDeviceFormFactor.Tv, 1920, 0);
        Assert.AreEqual(AdaptiveIdiom.TV, tv.Idiom);
    }

    [TestMethod]
    public void DispatcherCoalescesWakeUpsAndDrainsFifoOrder()
    {
        int wakeCount = 0;
        Action? pendingDrain = null;
        bool onUi = false;
        var executed = new List<int>();

        var dispatcher = new MxuiDispatcher(
            wake => { wakeCount++; pendingDrain = wake; },
            () => onUi);

        Assert.IsTrue(dispatcher.IsInvokeRequired);
        dispatcher.Invoke(() => executed.Add(1));
        dispatcher.Invoke(() => executed.Add(2));
        dispatcher.Invoke(() => executed.Add(3));
        Assert.AreEqual(1, wakeCount, "Multiple cross-thread posts must coalesce to a single wake-up.");

        onUi = true;
        Assert.IsFalse(dispatcher.IsInvokeRequired);
        pendingDrain!.Invoke();

        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, executed);

        dispatcher.Shutdown();
        onUi = false;
        Assert.ThrowsExactly<InvalidOperationException>(() => dispatcher.Invoke(() => { }));
    }

    [TestMethod]
    public void EveryDrainLeavesNewWorkToTheNextTurnOfTheEventLoop()
    {
        var turns = new Queue<Action>();
        var dispatcher = new MxuiDispatcher(turns.Enqueue, () => true);
        using var scope = MxuiDispatcherBase.EnterSynchronizationContext(dispatcher);
        void Post(Action work) => SynchronizationContext.Current!.Post(static state => ((Action)state!)(), work);
        int slices = 0;
        void Slice() { if (++slices < 4) Post(Slice); }
        Post(Slice);
        Assert.AreEqual(0, slices, "Posting on the UI thread must not run the work.");
        for (int turn = 1; turn <= 4; turn++)
        {
            turns.Dequeue()();
            Assert.AreEqual(turn, slices);
        }
        Assert.AreEqual(0, turns.Count);
    }

    [TestMethod]
    public void FailingWorkReachesOnErrorAndTheRestOfTheQueueStillRuns()
    {
        HarmonyOSContext.ResetForTests();
        var errors = new List<Exception>();
        try
        {
            HarmonyOSContext.ShutdownCallbacks = new()
            {
                OnError = error =>
                {
                    errors.Add(error);
                    HarmonyOSErrors.Report(new InvalidOperationException("nested"));
                    throw new InvalidOperationException("OnError failed as well");
                }
            };
            Action? drain = null;
            bool onUi = false;
            var dispatcher = new MxuiDispatcher(wake => drain = wake, () => onUi);
            var failure = new FormatException("application");
            int ran = 0;
            dispatcher.Invoke(() => throw failure);
            dispatcher.Invoke(() => ran++);
            onUi = true;
            drain!();
            Assert.AreEqual(1, ran);
            Assert.AreSame(failure, errors.Single(), "A failure inside OnError must not call it again.");
        }
        finally { HarmonyOSContext.ResetForTests(); }
    }

    [TestMethod]
    public void WindowAvoidAreaAndSystemBarLuminanceWorkCorrectly()
    {
        using var window = new HarmonyOSWindow(windowId: 7, nodeContentHandle: 0x100, widthPx: 1080, heightPx: 2400, density: 3.0);
        int metricNotifications = 0;
        window.MetricsChanged += (_, _) => metricNotifications++;

        Assert.IsTrue(window.UpdateAvoidArea(new HarmonyOSAvoidAreaPx(Left: 0, Top: 90, Right: 0, Bottom: 60, KeyboardBottom: 720)));
        Assert.AreEqual(1, metricNotifications);
        Assert.AreEqual(30.0, window.SafeAreaTop, 1e-6);
        Assert.AreEqual(20.0, window.SafeAreaBottom, 1e-6);
        Assert.AreEqual(240.0, window.KeyboardInsetBottom, 1e-6);
        Assert.AreEqual(360.0, window.ClientWidth, 1e-6);
        Assert.AreEqual(750.0, window.ClientHeight, 1e-6);

        Assert.IsTrue(window.SetSystemBars(Colors.White, autoSafeAreaPadding: false));
        Assert.AreEqual(true, window.UseLightSystemBarIcons);
        Assert.AreEqual(0.0, window.ContentInsetTop, 1e-6);
        Assert.AreEqual(30.0, window.SafeAreaTop, 1e-6, "SafeArea stays truthful when AutoSafeAreaPadding is disabled.");
        Assert.AreEqual(800.0, window.ClientHeight, 1e-6);

        Assert.IsFalse(window.SetSystemBars(Colors.Black, autoSafeAreaPadding: false));
        Assert.AreEqual(false, window.UseLightSystemBarIcons);
    }

    [TestMethod]
    public void WindowRegistryTracksMultipleWindowsByIdAndDisposesOnUnregister()
    {
        var registry = new HarmonyOSWindowRegistry();
        int closedCount = 0;
        var w1 = new HarmonyOSWindow(101);
        w1.Closed += () => closedCount++;
        var w2 = new HarmonyOSWindow(202);

        registry.Register(w1);
        registry.Register(w2);
        Assert.AreEqual(2, registry.Count);
        Assert.AreSame(w1, registry.Primary);
        Assert.IsTrue(registry.TryGet(202, out var fetched) && ReferenceEquals(w2, fetched));

        Assert.IsTrue(registry.Unregister(101));
        Assert.AreEqual(1, closedCount);
        Assert.AreEqual(1, registry.Count);
        Assert.AreSame(w2, registry.Primary);

        registry.Clear();
        Assert.AreEqual(0, registry.Count);
        Assert.IsNull(registry.Primary);
    }

    [TestMethod]
    public void ApplicationBuilderUseHarmonyOSWiresCoreServices()
    {
        HarmonyOSContext.ResetForTests();
        var app = ApplicationBuilder.UseMxuiApp<TestHarmonyOSApp>()
            .UseHarmonyOS()
            .Build();

        Assert.IsInstanceOfType<ApplicationLifeCycle>(app.LifeCycle);
        Assert.IsTrue(app.Keyboard.IsSupported);
        Assert.IsInstanceOfType<IHardwareKeyboardSource>(app.Keyboard);
        var api = new MxuiOhosHostApiV1 { AbiVersion = 1, StructSize = (uint)sizeof(MxuiOhosHostApiV1) };
        HarmonyOSContext.SetHostApi(in api);
        Assert.IsNull(HarmonyOSArkUI.OpenImageAsset);
        HarmonyOSContext.SetHostApi(in api, typeof(HarmonyOSContext).Assembly);
        Assert.IsNotNull(HarmonyOSArkUI.OpenImageAsset);
        Assert.IsNull(HarmonyOSArkUI.OpenImageAsset("assets/missing.png"));
        try { Assert.IsTrue(app.DragDrop.IsSupported); }
        finally { HarmonyOSContext.ResetForTests(); }
        Assert.IsInstanceOfType<PickedFileBookmarkProvider>(app.GetPickedFileBookmarks());
        Assert.IsTrue(app.GetSystemUiPreferences().Capabilities.HasFlag(SystemUiPreferenceCapabilities.TextScale));
        Assert.IsTrue(app.PointerMonitor.IsSupported);
        Assert.AreEqual(PointerMonitorMode.None, app.PointerMonitor.Mode);
        Assert.IsFalse(app.PointerMonitor.IsPointerDown(MouseButton.Left));
        Assert.IsNull(app.PointerMonitor.Poll());

        var adaptive = AdaptiveEnvironment.ForApplication(app);
        Assert.AreEqual(AdaptivePlatform.HarmonyOS, adaptive.Current.Platform);
        Assert.AreEqual("HarmonyOS", adaptive.Current.Host);
        Assert.IsTrue(app.Displays.IsSupported);
        Assert.IsTrue(app.SystemTheme.IsSupported);
        Assert.IsTrue(app.Clipboard.IsSupported);

        Assert.AreEqual(0, (int)Marshal.OffsetOf<MxuiOhosHostApiV1>(nameof(MxuiOhosHostApiV1.AbiVersion)));
        Assert.AreEqual(4, (int)Marshal.OffsetOf<MxuiOhosHostApiV1>(nameof(MxuiOhosHostApiV1.StructSize)));
        Assert.AreEqual(8, (int)Marshal.OffsetOf<MxuiOhosHostApiV1>(nameof(MxuiOhosHostApiV1.PostToUiThread)));
        Assert.AreEqual(0, (int)Marshal.OffsetOf<MxuiOhosManagedCallbacksV1>(nameof(MxuiOhosManagedCallbacksV1.AbiVersion)));
        Assert.AreEqual(4, (int)Marshal.OffsetOf<MxuiOhosManagedCallbacksV1>(nameof(MxuiOhosManagedCallbacksV1.StructSize)));
        Assert.AreEqual(8, (int)Marshal.OffsetOf<MxuiOhosManagedCallbacksV1>(nameof(MxuiOhosManagedCallbacksV1.OnWindowStageCreated)));
        Assert.AreEqual(8 + 10 * sizeof(nint), sizeof(MxuiOhosHostApiV1));
        Assert.AreEqual(8 + 11 * sizeof(nint), sizeof(MxuiOhosManagedCallbacksV1));
    }

    private sealed class FakeClipboardBackend : IOhosClipboardBackend
    {
        private string? _text;
        private Action? _changed;
        public bool IsTextSupported => true;
        public bool IsChangedNotificationSupported => true;
        public bool SetText(string? text) { _text = text; _changed?.Invoke(); return true; }
        public string? GetText() => _text;
        public void StartWatching(Action changed) => _changed = changed;
        public void StopWatching() => _changed = null;
    }

    [TestMethod]
    public void DisplayThemeLanguageAndClipboardProvidersHonorContracts()
    {
        var display = new Display("ohos-default", true, new Rect(0, 0, 360, 800), new Rect(0, 0, 360, 800), 3f);
        int displayChanges = 0;
        var displayProvider = new DisplayProvider(() => display);
        displayProvider.Changed += (_, _) => displayChanges++;
        displayProvider.StartWatching();
        Assert.AreEqual(1, displayProvider.GetAllDisplays().Count);
        Assert.AreSame(display, displayProvider.FromPoint(100, 200));
        Assert.IsNull(displayProvider.FromPoint(500, 200));
        Assert.IsNull(displayProvider.FromPoint(double.NaN, 10));
        displayProvider.RaiseChanged();
        Assert.AreEqual(1, displayChanges);

        var themeProvider = new SystemThemeProvider(() => SystemTheme.Dark);
        SystemTheme? observedTheme = null;
        themeProvider.Changed += (_, e) => observedTheme = e.NewTheme;
        themeProvider.StartWatching();
        Assert.AreEqual(SystemTheme.Dark, themeProvider.GetCurrentTheme());
        themeProvider.NotifyColorModeChanged(SystemThemeProvider.OhosColorModeLight);
        Assert.AreEqual(SystemTheme.Light, observedTheme);
        Assert.IsNull(SystemThemeProvider.MapColorMode(99));
        HarmonyOSContext.NotifyColorModeChanged(SystemThemeProvider.OhosColorModeDark);
        Assert.AreEqual(SystemTheme.Dark, observedTheme);
        themeProvider.StopWatching();
        HarmonyOSContext.NotifyColorModeChanged(SystemThemeProvider.OhosColorModeLight);
        Assert.AreEqual(SystemTheme.Dark, observedTheme);

        var lang = "zh-Hans-CN";
        using var languageProvider = new SystemLanguageProvider(() => lang);
        int langEvents = 0;
        languageProvider.Changed += (_, _) => langEvents++;
        languageProvider.Start();
        Assert.AreEqual("zh-Hans-CN", languageProvider.Current.Name);
        langEvents = 0;
        lang = "en-US";
        languageProvider.NotifyLanguageChanged();
        Assert.AreEqual("en-US", languageProvider.Current.Name);
        Assert.AreEqual(1, langEvents);

        using var clipboard = new HarmonyOSClipboardPlatform(new FakeClipboardBackend());
        int clipEvents = 0;
        clipboard.Changed += (_, _) => clipEvents++;
        Assert.IsTrue(clipboard.SetTextAsync("hello ohos").Result);
        Assert.AreEqual("hello ohos", clipboard.GetTextAsync().Result);
        Assert.AreEqual(1, clipEvents);
        Assert.IsFalse(clipboard.IsImageSupported);
    }

    [TestMethod]
    public void WindowAvoidAreaSeparatesKeyboardInsetFromMetricsChanged()
    {
        using var window = new HarmonyOSWindow(windowId: 1, nodeContentHandle: 0, widthPx: 1280, heightPx: 2832, density: 3.5);
        int metricsCount = 0;
        int keyboardCount = 0;
        window.MetricsChanged += (_, _) => metricsCount++;
        window.KeyboardInsetChanged += (_, _) => keyboardCount++;

        // Safe area change must raise MetricsChanged (triggers WindowHandler.LayoutRoot).
        Assert.IsTrue(window.UpdateAvoidArea(new HarmonyOSAvoidAreaPx(0, 136, 0, 98, 0)));
        Assert.AreEqual(1, metricsCount);
        Assert.AreEqual(0, keyboardCount);

        // Keyboard-only change must NOT raise MetricsChanged (no redundant full-tree relayout).
        Assert.IsTrue(window.UpdateAvoidArea(new HarmonyOSAvoidAreaPx(0, 136, 0, 98, 1099)));
        Assert.AreEqual(1, metricsCount);
        Assert.AreEqual(1, keyboardCount);

        Assert.IsTrue(window.UpdateAvoidArea(new HarmonyOSAvoidAreaPx(0, 136, 0, 98, 0)));
        Assert.AreEqual(1, metricsCount);
        Assert.AreEqual(2, keyboardCount);

        // Identical avoid area must not fire either event.
        Assert.IsFalse(window.UpdateAvoidArea(new HarmonyOSAvoidAreaPx(0, 136, 0, 98, 0)));
        Assert.AreEqual(1, metricsCount);
        Assert.AreEqual(2, keyboardCount);
    }
}
