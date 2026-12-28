using MicroSugar.Mxui.WinForms.Render.Tests;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.RenderSample.Views.Windows;
using MicroSugar.Mxui.WinForms;
using MicroSugar.Mxui.WinForms.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace WinForms.Render.Tests;

[TestClass, DoNotParallelize]
public sealed class WindowRecoveryTests
{
    public TestContext TestContext { get; set; } = null!;

    [PerformanceBudget, TestMethod]
    public void NormalSizeTransparentSampleHasBoundedExplicitRecoveryLatency() => Run((window, form, recovery) =>
    {
        window.Model.Transparent = true; window.Model.AutoInputRegion = true;
        var times = new List<double>();
        for (var i = 0; i < 5; i++)
        {
            recovery.InjectFailure(); Pump(() => recovery.CanRetry);
            var clock = Stopwatch.StartNew();
            Assert.IsTrue(recovery.Retry()); Pump(() => recovery.Status.Phase == RenderRecoveryPhase.Ready);
            times.Add(clock.Elapsed.TotalMilliseconds);
            TestContext.WriteLine($"Recovery {i + 1}: {clock.Elapsed.TotalMilliseconds:F1} ms (includes resource/layout reconstruction).");
            Assert.IsTrue(clock.Elapsed < TimeSpan.FromSeconds(5), "A normal-size software recovery exceeded its 5 second reconstruction budget (half the default first-frame deadline).");
        }
        Assert.AreEqual(5, recovery.Status.Attempt);
        TestContext.WriteLine($"1040x820 complete transparent sample; 5 explicit recoveries; ms={string.Join(", ", times.Select(t => t.ToString("F1")))}; max={times.Max():F1}");
    });

    [TestMethod]
    public void CompleteSampleRecoversBothSurfacesAndRetainsEditorAndInputGeometry() => Run((window, form, recovery) =>
    {
        window.Model.Transparent = true;
        window.Model.AutoInputRegion = true;
        var body = window.Content; var title = window.TitleBarContent; var handle = form.Handle;
        var scene = (DrawingScene)((DrawingContentView)title!).Content!;
        var header = scene.Children.OfType<TitleBarSampleHeader>().Single();
        var editor = (DrawingTextBox)DrawingTree.FindName(header, "TitleEditor")!;
        editor.Text = "recovery 保留文本"; editor.SelectText(1, 5);
        scene.RestoreLogicalFocus(editor);
        Pump(() => WindowInputRegions.GetEffective(window)?.Primitives.Count > 0);
        var selection = editor.Selection;
        Assert.IsTrue(recovery.InjectFailure());
        Pump(() => recovery.Status.Phase == RenderRecoveryPhase.Faulted);
        Assert.AreEqual("MXUIREC001", recovery.Status.Code);
        form.ClientSize = new(form.ClientSize.Width + 1, form.ClientSize.Height + 1);
        PumpFor(40);
        Assert.AreEqual(RenderRecoveryPhase.Faulted, recovery.Status.Phase, "A resize must not bypass window-level presentation recovery.");
        Assert.AreEqual(0, recovery.Status.Attempt, "No timer or expose may retry a failed window implicitly.");
        ((DrawingContentView)body!).RetryRendering();
        Assert.AreEqual(1, recovery.Status.Attempt, "The existing per-view retry must coordinate the whole window.");
        Assert.IsFalse(recovery.Retry(), "No reentrant or duplicate retry while waiting for a frame.");
        Pump(() => recovery.Status.Phase == RenderRecoveryPhase.Ready);
        Assert.AreEqual(1, recovery.Status.Attempt);
        Assert.AreSame(body, window.Content); Assert.AreSame(title, window.TitleBarContent);
        Assert.AreEqual(handle, form.Handle, "Recovery must not replace the native input window.");
        Assert.AreEqual("recovery 保留文本", editor.Text);
        Assert.AreEqual(selection, editor.Selection); Assert.AreSame(editor, scene.FocusedElement);
        // The diagnostic text and resized viewport can legitimately change
        // layout/geometry; verify a fresh live contribution instead of its count.
        Assert.IsTrue(WindowInputRegions.GetEffective(window)!.Primitives.Count > 0);
        Assert.AreEqual(RenderDrawingMode.Software, RenderApplication.For(MxuiApplication.SharedApplication).Mode);
    });

    [TestMethod]
    [DataRow(RenderRecoveryFaultPoint.ResourceReset, RenderRecoveryStage.Resources, "MXUIREC002")]
    [DataRow(RenderRecoveryFaultPoint.PresentationReset, RenderRecoveryStage.Presentation, "MXUIREC003")]
    public void FailedAttemptRetainsDiagnosticsAndAllowsExactlyOneNextAttempt(RenderRecoveryFaultPoint point, RenderRecoveryStage stage, string code)
        => Run((window, form, recovery) =>
    {
        Assert.IsTrue(recovery.InjectFailure(point));
        Pump(() => recovery.CanRetry);
        Assert.IsFalse(recovery.Retry());
        Assert.AreEqual(RenderRecoveryPhase.Faulted, recovery.Status.Phase);
        Assert.AreEqual(stage, recovery.Status.Stage); Assert.AreEqual(code, recovery.Status.Code);
        Assert.IsNotNull(recovery.Status.Error); Assert.IsTrue(recovery.RetryCommand.CanExecute(null));
        PumpFor(40); Assert.AreEqual(1, recovery.Status.Attempt);
        Assert.IsTrue(recovery.Retry()); Pump(() => recovery.Status.Phase == RenderRecoveryPhase.Ready);
        Assert.AreEqual(2, recovery.Status.Attempt); Assert.IsNull(recovery.Status.Error);
    });

    [TestMethod]
    public void ClosedWindowCannotRetryOrInjectAndReleasesItsParticipants() => Run((window, form, recovery) =>
    {
        Assert.IsTrue(recovery.InjectFailure()); Pump(() => recovery.CanRetry);
        window.Close(); PumpFor(20);
        Assert.AreEqual(RenderRecoveryPhase.Closed, recovery.Status.Phase);
        Assert.IsFalse(recovery.Retry()); Assert.IsFalse(recovery.InjectFailure());
        Assert.IsFalse(recovery.RetryCommand.CanExecute(null));
    });

    [TestMethod]
    public void InjectionIsDisabledUnlessExplicitlyEnabled() => Run((window, form, recovery) =>
    { Assert.IsFalse(recovery.CanInjectFault); Assert.IsFalse(recovery.InjectFailure()); }, injection: false);

    [TestMethod]
    public void ResetInjectionOnAnAlreadyFaultedWindowIsConsumedByOnlyOneAttempt() => Run((window, form, recovery) =>
    {
        recovery.InjectFailure(); Pump(() => recovery.CanRetry);
        Assert.IsTrue(recovery.InjectFailure(RenderRecoveryFaultPoint.PresentationReset));
        Assert.IsFalse(recovery.Retry()); Assert.AreEqual("MXUIREC003", recovery.Status.Code);
        Assert.IsTrue(recovery.Retry()); Pump(() => recovery.Status.Phase == RenderRecoveryPhase.Ready);
    });

    [TestMethod]
    public void NativeSubmissionExceptionIsContainedByPaintAndParticipatesInExplicitRecovery() => Run((window, form, recovery) =>
    {
        var backend = new FailingSubmission();
        using var host = new WinFormsRenderSurfaceHost(backend);
        var control = (Control)host.PlatformView.View!;
        control.Dock = DockStyle.Fill; form.Controls.Add(control); control.BringToFront();
        using var controller = new RenderSurfaceController(host) { Renderer = new EmptyRenderer() };
        Pump(() => controller.RecoveryStatus.Phase == RenderRecoveryPhase.Faulted);
        Assert.AreEqual(RenderRecoveryStage.NativeSurface, controller.RecoveryStatus.Stage);
        StringAssert.Contains(host.LastError!.Message, "native submit");
        backend.Throw = false; controller.Retry();
        Pump(() => controller.RecoveryStatus.Phase == RenderRecoveryPhase.Ready);
        Assert.AreEqual(1, backend.Resets); Assert.IsNull(host.LastError);
    });

    [TestMethod]
    public void LostDeviceIsRebuiltWithoutReportingARenderError() => Run((window, form, recovery) =>
    {
        var (view, element, failures) = AddLosingElement(window, losses: 1);
        Pump(() => element.Completed > 0 && recovery.Status.Phase == RenderRecoveryPhase.Ready);
        Assert.AreEqual(1, recovery.Status.Attempt);
        Assert.IsNull(view.LastRenderError); Assert.AreEqual(0, failures());
    });

    [TestMethod]
    public void RepeatedDeviceLossStopsRetryingAndReportsTheError() => Run((window, form, recovery) =>
    {
        var (view, element, failures) = AddLosingElement(window, losses: int.MaxValue);
        Pump(() => failures() > 0);
        Assert.AreEqual(3, recovery.Status.Attempt); Assert.AreEqual(4, element.Attempts);
        Assert.IsNotNull(view.LastRenderError);
        PumpFor(600); Assert.AreEqual(4, element.Attempts, "An exhausted window waits for an explicit retry.");
        element.Losses = 0; Assert.IsTrue(recovery.Retry());
        Pump(() => recovery.Status.Phase == RenderRecoveryPhase.Ready); Assert.IsNull(view.LastRenderError);
    });

    private static (DrawingContentView View, LosingElement Element, Func<int> Failures) AddLosingElement(TitleBarSampleWindow window, int losses)
    {
        var element = new LosingElement { Losses = losses, Width = 10, Height = 10 };
        var view = new DrawingContentView(new DrawingScene { Content = element });
        var count = 0; view.RenderFailed += (_, _) => count++;
        window.Content = view;
        return (view, element, () => count);
    }
    private sealed class LosingElement : DrawingElement
    {
        public int Losses, Attempts, Completed;
        protected override void OnDraw(IDrawingContext context)
        {
            Attempts++;
            if (Losses > 0) { Losses--; throw new System.Runtime.InteropServices.COMException("lost", unchecked((int)0x8899000C)); }
            Completed++;
        }
    }

    [TestMethod]
    public void MissingFirstFrameTimesOutOnceAndCanBeRetriedAfterTheHostResumes()
    {
        var hosts = new List<PausingHost>();
        Run((window, form, recovery) =>
        {
            Assert.AreEqual(2, hosts.Count, "Both the title and body must participate.");
            recovery.InjectFailure(); Pump(() => recovery.CanRetry);
            foreach (var host in hosts) host.Paused = true;
            Assert.IsTrue(recovery.Retry()); Assert.IsFalse(recovery.Retry());
            Pump(() => recovery.Status.Phase == RenderRecoveryPhase.Faulted);
            Assert.AreEqual(RenderRecoveryStage.FirstFrame, recovery.Status.Stage);
            Assert.AreEqual("MXUIREC004", recovery.Status.Code);
            Assert.IsInstanceOfType<TimeoutException>(recovery.Status.Error);
            PumpFor(150); Assert.AreEqual(1, recovery.Status.Attempt);
            foreach (var host in hosts) host.Paused = false;
            Assert.IsTrue(recovery.Retry()); Pump(() => recovery.Status.Phase == RenderRecoveryPhase.Ready);
        }, hosts: hosts);
    }

    [TestMethod]
    public void HiddenWindowWaitsForExposeAndCloseCancelsAnOutstandingFrameDeadline()
    {
        var hosts = new List<PausingHost>();
        Run((window, form, recovery) =>
        {
            recovery.InjectFailure(); Pump(() => recovery.CanRetry);
            form.Hide(); Assert.IsTrue(recovery.Retry()); PumpFor(1200);
            Assert.AreEqual(RenderRecoveryPhase.WaitingForFrame, recovery.Status.Phase);
            form.Show(); Pump(() => recovery.Status.Phase == RenderRecoveryPhase.Ready);
            recovery.InjectFailure(); Pump(() => recovery.CanRetry);
            foreach (var host in hosts) host.Paused = true;
            Assert.IsTrue(recovery.Retry()); window.Close(); PumpFor(1200);
            Assert.AreEqual(RenderRecoveryPhase.Closed, recovery.Status.Phase);
        }, hosts: hosts);
    }

    private static void Run(Action<TitleBarSampleWindow, Form, WindowRenderRecovery> action, bool injection = true, List<PausingHost>? hosts = null)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var previous = MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication : null;
            Form? form = null;
            try
            {
                var builder = ApplicationBuilder.UseMxuiApp<TestApplication>().UseWinForms().UseAntDesignTheme();
                if (hosts is null) builder.UseRender();
                else RenderApplicationRegistration.UseRender(builder, options => options.Register(new("test.recovery", RenderDrawingMode.Software, _ =>
                { var host = new PausingHost(new WinFormsRenderSurfaceHost()); hosts.Add(host); return host; })));
                RenderApplicationRegistration.UseRender(builder, options =>
                { options.EnableRecoveryFaultInjection = injection; if (hosts is not null) options.RecoveryTimeout = TimeSpan.FromSeconds(1); });
                _ = builder.Build();
                var window = new TitleBarSampleWindow();
                form = (Form)window.Handler!.PlatformView!.View!;
                Assert.AreEqual(1040d, window.Width); Assert.AreEqual(820d, window.Height);
                window.Show();
                var recovery = RenderApplication.For(MxuiApplication.SharedApplication).GetWindowRecovery(window);
                PumpFor(50); action(window, form, recovery);
            }
            catch (Exception error) { failure = error; }
            finally
            {
                form?.Dispose();
                typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
            }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(30)), "Normal-size sample recovery timed out.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
    private static void Pump(Func<bool> ready)
    {
        var clock = Stopwatch.StartNew();
        while (!ready() && clock.Elapsed < TimeSpan.FromSeconds(5)) { System.Windows.Forms.Application.DoEvents(); Thread.Sleep(2); }
        Assert.IsTrue(ready(), "Recovery did not reach the expected phase.");
    }
    private static void PumpFor(int milliseconds)
    {
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < milliseconds) { System.Windows.Forms.Application.DoEvents(); Thread.Sleep(2); }
    }
    private sealed class TestApplication : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
    private sealed class PausingHost : IRenderSurfaceHost
    {
        private readonly WinFormsRenderSurfaceHost _inner;
        public bool Paused;
        public PausingHost(WinFormsRenderSurfaceHost inner)
        { _inner = inner; inner.Frame += ForwardFrame; }
        private void ForwardFrame(object? sender, EventArgs args) { if (!Paused) Frame?.Invoke(this, args); }
        public IRenderSurface Surface => _inner.Surface;
        public IPlatformView PlatformView => _inner.PlatformView;
        public bool IsVisible => _inner.IsVisible;
        public event EventHandler? Frame;
        public event EventHandler? StateChanged { add => _inner.StateChanged += value; remove => _inner.StateChanged -= value; }
        public void SetFrame(Rect rect) => _inner.SetFrame(rect);
        public void RequestFrame() => _inner.RequestFrame();
        public void CancelFrame() => _inner.CancelFrame();
        public void Dispose() { _inner.Frame -= ForwardFrame; _inner.Dispose(); }
    }
    private sealed class EmptyRenderer : IRenderSurfaceRenderer
    {
        public void Attach(IRenderSurface surface) { }
        public void Resize(RenderSurfaceInfo info) { }
        public void Render(RenderFrame frame) { }
        public void Detach() { }
    }
    private sealed class FailingSubmission : IWinFormsGpuFrameFeature, IRenderSurfaceRecoveryFeature
    {
        public bool Throw = true;
        public int Resets;
        public bool RequiresOwnDc => false;
        public bool IsAvailable => true;
        public bool IsRecovering => false;
        public bool IsRecoveryReady => true;
        public bool PreservesContents => false;
        public string BackendName => "test native submission";
        public event EventHandler? StateChanged { add { } remove { } }
        public void AttachWindow(nint window) { }
        public void DetachWindow() { }
        public void BeginFrame(RenderSurfaceInfo info) { }
        public void CompleteFrame(bool publish) { if (publish && Throw) throw new InvalidOperationException("native submit failed"); }
        public bool RequestRecovery() { Resets++; return true; }
        public void ResizeGpuDrawing(RenderSurfaceInfo info) { }
        public IDrawingSession BeginGpuDraw(RenderSurfaceInfo info, RenderFrame frame) => throw new NotSupportedException();
    }
}
