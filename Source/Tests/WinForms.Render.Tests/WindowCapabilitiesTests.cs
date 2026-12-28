using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.WinForms.Rendering;
using MicroSugar.Mxui.WinForms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Window = MicroSugar.Mxui.Window;

namespace WinForms.Render.Tests;

[TestClass, DoNotParallelize]
public sealed class WindowCapabilitiesTests
{
    [TestMethod]
    public void FullScreenCoalescesRequestsAcknowledgesNativeTransitionsAndReportsFailures() => Run(false, true, window =>
    {
        window.Handler = null;
        var dispatcher = new QueuedDispatcher(); var actual = false; var requests = new List<bool>();
        using var transition = new WindowFullScreenTransition(window, dispatcher, () => actual, requests.Add, observeAfterApply: false);
        window.IsFullScreen = true; transition.Request();
        Assert.AreEqual(WindowFullScreenPhase.Entering, window.FullScreenStatus.Phase);
        window.IsFullScreen = false; transition.Request();
        Assert.AreEqual(1, requests.Count);
        actual = true; transition.Observe(true);
        CollectionAssert.AreEqual(new[] { true, false }, requests);
        Assert.AreEqual(WindowFullScreenPhase.Exiting, window.FullScreenStatus.Phase);
        actual = false; transition.Observe(false);
        Assert.AreEqual(WindowFullScreenPhase.Windowed, window.FullScreenStatus.Phase);
        transition.NativeTransition(true); actual = true; transition.Observe(true);
        Assert.IsTrue(window.IsFullScreen); Assert.IsTrue(window.FullScreenStatus.Actual);
        window.IsFullScreen = false; transition.Request(); transition.Fail("MXUIWIN012", "native refusal");
        Assert.IsTrue(window.IsFullScreen); Assert.AreEqual(WindowFullScreenPhase.Failed, window.FullScreenStatus.Phase);
        Assert.AreEqual("MXUIWIN012", window.FullScreenStatus.ErrorCode);
        Assert.IsFalse(window.FullScreenStatus.Requested); Assert.IsTrue(window.FullScreenStatus.Actual);
    });

    [TestMethod]
    public void FullScreenDeadlineAndNativeExceptionReleaseThePendingRequest() => Run(false, true, window =>
    {
        window.Handler = null;
        var dispatcher = new QueuedDispatcher(); var actual = false;
        using (var transition = new WindowFullScreenTransition(window, dispatcher, () => actual, _ => { }, TimeSpan.FromMilliseconds(20), observeAfterApply: false))
        {
            window.IsFullScreen = true; transition.Request();
            dispatcher.DrainUntil(() => window.FullScreenStatus.Phase == WindowFullScreenPhase.Failed);
            Assert.IsFalse(window.IsFullScreen); Assert.IsFalse(window.FullScreenStatus.Actual);
            Assert.AreEqual("MXUIWIN012", window.FullScreenStatus.ErrorCode);
            transition.Observe(false);
            Assert.AreEqual(WindowFullScreenPhase.Failed, window.FullScreenStatus.Phase, "Unrelated native notifications must retain failure diagnostics.");
            window.IsFullScreen = true; transition.Request(); actual = true; transition.Observe(true);
            Assert.AreEqual(WindowFullScreenPhase.FullScreen, window.FullScreenStatus.Phase);
        }
        using var failing = new WindowFullScreenTransition(window, dispatcher, () => actual, _ => throw new InvalidOperationException("native failure"));
        window.IsFullScreen = false; failing.Request();
        Assert.IsTrue(window.IsFullScreen); Assert.AreEqual("native failure", window.FullScreenStatus.ErrorMessage);
        using var disposed = new WindowFullScreenTransition(window, dispatcher, () => actual, _ => { }, TimeSpan.FromMilliseconds(20), observeAfterApply: false);
        window.IsFullScreen = false; disposed.Request(); disposed.Dispose();
        var status = window.FullScreenStatus;
        Thread.Sleep(40); dispatcher.Drain(); Assert.AreSame(status, window.FullScreenStatus);
        using var closing = new WindowFullScreenTransition(window, dispatcher, () => actual, _ => { }, TimeSpan.FromMilliseconds(20), observeAfterApply: false);
        closing.Request(); window.OnClosed(EventArgs.Empty); status = window.FullScreenStatus;
        Thread.Sleep(40); dispatcher.Drain(); Assert.AreSame(status, window.FullScreenStatus, "Closed windows must cancel their native acknowledgement deadline.");
    });

    [TestMethod]
    public void GtkTitleBarGuardAllowsExistingHostsAndRejectsFirstRealizedInstallation()
    {
        WindowTitleBarPolicy.RequireNativeTitleBarInstallation(false, false);
        WindowTitleBarPolicy.RequireNativeTitleBarInstallation(true, true);
        StringAssert.Contains(Assert.ThrowsExactly<NotSupportedException>(() => WindowTitleBarPolicy.RequireNativeTitleBarInstallation(false, true)).Message, "MXUIWIN013");
    }

    private sealed class QueuedDispatcher : IMxuiDispatcher
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<Action> _queue = new();
        public bool IsInvokeRequired => true;
        public void Invoke(Action action) => _queue.Enqueue(action);
        public Task InvokeAsync(Action action, CancellationToken token = default) { Invoke(action); return Task.CompletedTask; }
        public Task<T> InvokeAsync<T>(Func<T> action, CancellationToken token = default) => throw new NotSupportedException();
        public Task<T> InvokeAsync<T>(Func<Task<T>> action, CancellationToken token = default) => throw new NotSupportedException();
        internal void Drain() { while (_queue.TryDequeue(out var action)) action(); }
        internal void DrainUntil(Func<bool> complete)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (!complete() && timer.Elapsed < TimeSpan.FromSeconds(2)) { Drain(); Thread.Sleep(1); }
            Assert.IsTrue(complete(), "Native acknowledgement timeout did not settle on the UI dispatcher.");
        }
    }

    [TestMethod]
    public void GpuCapabilitiesAreAvailableBeforeAnyPresenterIsAllocated() => Run(true, true, window =>
    {
        var rendering = RenderApplication.For(MxuiApplication.SharedApplication);
        var report = rendering.GetWindowCapabilities(window);
        Assert.AreEqual("WinForms", report.Platform.Platform);
        Assert.AreEqual(WindowFeatureAvailability.RequiresConfiguration, report.GetAvailability(WindowFeatures.InputRegion));
        Assert.AreEqual(WindowFeatureAvailability.RequiresConfiguration, report.GetAvailability(WindowFeatures.PerPixelTransparency));
        window.WindowStyle = WindowStyle.None; window.Backdrop = WindowBackdropKind.Transparent;
        report = rendering.GetWindowCapabilities(window);
        Assert.AreEqual(WindowFeatureAvailability.Available, report.GetAvailability(WindowFeatures.InputRegion));
        Assert.AreEqual(WindowFeatureAvailability.Available, report.GetAvailability(WindowFeatures.AtomicInputRegion | WindowFeatures.TouchPenInputRegion));
        Assert.AreEqual(WindowFeatureAvailability.Available, report.GetAvailability(WindowFeatures.MultipleTransparentSurfaces));
        report.ThrowIfUnsupported();
        window.ResizeMode = ResizeMode.NoResize;
        Assert.AreEqual(WindowFeatureAvailability.RequiresConfiguration, rendering.GetWindowCapabilities(window).GetAvailability(WindowFeatures.Resize));
    });
    [TestMethod]
    public void SoftwareIndependentInputDoesNotAdvertiseOrAllocateAGpuPresenter() => Run(false, true, window =>
    {
        window.WindowStyle = WindowStyle.None; window.Backdrop = WindowBackdropKind.Transparent; window.AutoInputRegion = true;
        Assert.IsTrue(window.IsShapeSupported(WindowShapeKind.InputRegion), "Legacy capability queries must agree with the new software path.");
        var report = RenderApplication.For(MxuiApplication.SharedApplication).GetWindowCapabilities(window);
        Assert.AreEqual(WindowFeatureAvailability.Available, report.GetAvailability(WindowFeatures.PerPixelTransparency));
        Assert.AreEqual(WindowFeatureAvailability.Available, report.GetAvailability(WindowFeatures.InputRegion));
        Assert.AreEqual(WindowFeatureAvailability.Available, report.GetAvailability(WindowFeatures.AtomicInputRegion | WindowFeatures.TouchPenInputRegion));
        report.ThrowIfUnsupported();
        Assert.AreEqual(RenderDrawingMode.Software, report.Mode);
        window.Backdrop = WindowBackdropKind.None;
        Assert.IsTrue(RenderApplication.For(MxuiApplication.SharedApplication).GetWindowCapabilities(window).Issues.Any(issue => issue.Code == "MXUIWIN004"));
        window.IsInputTransparent = true;
        Assert.IsFalse(RenderApplication.For(MxuiApplication.SharedApplication).GetWindowCapabilities(window).Issues.Any(issue => issue.Code == "MXUIWIN004"),
            "Whole-window transparency takes precedence over a dormant input region.");
    });
    [TestMethod]
    public void ThirdPartyPresentersMustOptIntoTransparentMultiSurfaceOwnership() => Run(true, false, window =>
    {
        window.TitleBarContent = new MicroSugar.Mxui.Panel(); window.Backdrop = WindowBackdropKind.Transparent;
        var report = RenderApplication.For(MxuiApplication.SharedApplication).GetWindowCapabilities(window);
        Assert.AreEqual(WindowFeatureAvailability.Unsupported, report.GetAvailability(WindowFeatures.MultipleTransparentSurfaces));
        Assert.IsTrue(report.Issues.Any(issue => issue.Code == "MXUIWIN003"));
        window.CaptionButtonsArea = new Rect(8, 0, 96, 48);
        Assert.IsTrue(RenderApplication.For(MxuiApplication.SharedApplication).GetWindowCapabilities(window).Issues.Any(issue => issue.Code == "MXUIWIN007"));
    });
    [TestMethod]
    public void AttachedSceneRevalidatesConfigurationAndRevokesItsCallbackOnDisposal() => Run(false, true, window =>
    {
        using var scene = new DrawingScene();
        using var view = new DrawingContentView(scene);
        window.Content = view;
        Assert.IsNotNull(scene.ValidateWindowPresentation);
        scene.ValidateWindowPresentation();
        window.AutoInputRegion = true;
        StringAssert.Contains(Assert.ThrowsExactly<NotSupportedException>(() => scene.ValidateWindowPresentation()).Message, "MXUIWIN004");
        window.AutoInputRegion = false;
        scene.ValidateWindowPresentation();
        window.Content = null;
        scene.ValidateWindowPresentation();
        view.Dispose();
        Assert.IsNull(scene.ValidateWindowPresentation);
    }, allocateHost: true);
    [TestMethod]
    public void InitialThemePrecedesConstructionAndOpaqueErasePreservesUserColors() => Run(false, true, window =>
    {
#pragma warning disable WFO5001
        var app = MxuiApplication.SharedApplication;
        app.RequestedThemeVariant = ThemeVariant.Dark;
        Application.SetColorMode(SystemColorMode.Classic);
        using var darkWindow = new Window();
        var form = (Form)darkWindow.Handler!.PlatformView!.View!;
        Assert.AreEqual(System.Drawing.SystemColors.Control.ToArgb(), form.BackColor.ToArgb());
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) && !SystemInformation.HighContrast)
            Assert.IsTrue(Application.IsDarkModeEnabled);
        form.BackColor = System.Drawing.Color.Purple; form.ClientSize = new(480, 320);
        using var image = new System.Drawing.Bitmap(480, 320);
        using (var graphics = System.Drawing.Graphics.FromImage(image))
        {
            var dc = graphics.GetHdc();
            try { Assert.AreEqual((nint)1, SendMessage(form.Handle, 0x0014, dc, 0)); }
            finally { graphics.ReleaseHdc(dc); }
        }
        Assert.AreEqual(System.Drawing.Color.Purple.ToArgb(), image.GetPixel(4, 4).ToArgb());
#pragma warning restore WFO5001
    });
    private static void Run(bool gpu, bool multiple, Action<Window> test, bool allocateHost = false)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var previous = MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication : null;
#pragma warning disable WFO5001
            var mode = Application.ColorMode;
            try
            {
                _ = ApplicationBuilder.UseMxuiApp<TestApplication>().UseWinForms().UseRender(options =>
                {
                    options.NativeGpu = gpu;
                    options.Register(new RenderBackendRegistration("contract:no-allocation", gpu ? RenderDrawingMode.NativeGpu : RenderDrawingMode.Software,
                        _ => allocateHost ? new WinFormsRenderSurfaceHost() : throw new AssertFailedException("Query must not allocate a GPU/presenter."))
                        { SupportsTransparentWindows = true, SupportsMultipleTransparentSurfaces = multiple });
                }).Build();
                using var window = new Window(); test(window);
            }
            catch (Exception error) { failure = error; }
            finally
            {
                typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
                Application.SetColorMode(mode);
            }
#pragma warning restore WFO5001
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(20)));
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
    private sealed class TestApplication : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
    [DllImport("user32.dll", EntryPoint = "SendMessageW")] private static extern nint SendMessage(nint window, uint message, nint dc, nint data);
}
