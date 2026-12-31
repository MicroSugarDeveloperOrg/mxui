using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

public partial class DrawingGridTextBlockTests
{
    private sealed class AdaptedRenderer(IRenderSurfaceRenderer inner) : IRenderSurfaceRenderer
    {
        public Action? BeforeRender;
        public bool WrapError;
        public void Attach(IRenderSurface surface) => inner.Attach(new TextContext { Info = surface.Info });
        public void Resize(RenderSurfaceInfo info) => inner.Resize(info);
        public void Render(RenderFrame frame)
        {
            BeforeRender?.Invoke();
            try { inner.Render(frame); }
            catch (Exception error) when (WrapError) { throw new InvalidOperationException("adapter", error); }
        }
        public void Detach() => inner.Detach();
    }

    private sealed class GpuContext : TextContext, IRenderSurfaceGpuDrawingFeature
    {
        public string BackendName => "test";
        public bool PreservesContents => false;
        public void ResizeGpuDrawing(RenderSurfaceInfo info) { }
        public IDrawingSession BeginGpuDraw(RenderSurfaceInfo info, RenderFrame frame) => BeginDraw();
    }

    [TestMethod, DoNotParallelize]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void SceneFailureRecoversThroughAdaptersAndPointerLayout(bool gpu, bool pointer)
    {
        using var element = new FailureProbe();
        using var scene = new DrawingScene(null) { Content = element };
        using var host = new TextHost(new GpuContext());
        var renderer = scene.CreateRenderer();
        using var controller = new RenderSurfaceController(host)
        {
            Renderer = gpu ? new GpuDrawingRenderer(renderer) : pointer ? renderer : new AdaptedRenderer(renderer)
        };
        scene.Invalidated += (_, _) => controller.InvalidateVisual();
        scene.OnLoaded();
        host.Draw();
        if (pointer)
            scene.OnPointerMoved(new Input.PointerEventArgs(Input.PointerPhase.Moved, Input.PointerDeviceType.Mouse) { X = 10, Y = 8 });
        element.MeasureFails = true;
        element.InvalidateMeasure();
        host.Draw();
        Assert.AreEqual("measure-probe", controller.LastError?.Message);
        var count = element.Draws;
        element.MeasureFails = false;
        element.InvalidateMeasure();
        host.Draw();
        Assert.IsNull(controller.LastError);
        Assert.AreEqual(count + 1, element.Draws);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SceneFailureAdapterErrorsStayFaulted(bool wrap)
    {
        using var element = new FailureProbe();
        using var scene = new DrawingScene(null) { Content = element };
        using var host = new TextHost(new TextContext());
        var adapter = new AdaptedRenderer(scene.CreateRenderer()) { WrapError = wrap };
        using var controller = new RenderSurfaceController(host) { Renderer = adapter };
        scene.Invalidated += (_, _) => controller.InvalidateVisual();
        scene.OnLoaded();
        host.Draw();
        if (wrap) element.PaintError = new InvalidOperationException("inner");
        else adapter.BeforeRender = () => throw new InvalidOperationException("adapter");
        scene.InvalidateVisual();
        host.Draw();
        Assert.AreEqual("adapter", controller.LastError?.Message);
        var count = element.Draws;
        adapter.BeforeRender = null;
        element.PaintError = null;
        scene.InvalidateVisual();
        host.Draw();
        Assert.AreEqual(count, element.Draws);
        Assert.AreEqual("adapter", controller.LastError?.Message);
    }

    [TestMethod]
    public void SceneFailureNestedControllerRestoresOuterOwner()
    {
        using var child = new FailureProbe { PaintError = new InvalidOperationException("child") };
        using var inner = new DrawingScene(null) { Content = child };
        using var nestedHost = new TextHost(new TextContext());
        using var nested = new RenderSurfaceController(nestedHost) { Renderer = inner.CreateRenderer() };
        inner.Invalidated += (_, _) => nested.InvalidateVisual();
        inner.OnLoaded();
        using var parent = new FailureProbe { PaintError = new InvalidOperationException("parent") };
        using var outer = new DrawingScene(null) { Content = parent };
        using var host = new TextHost(new TextContext());
        var adapter = new AdaptedRenderer(outer.CreateRenderer()) { BeforeRender = () => nestedHost.Draw() };
        using var controller = new RenderSurfaceController(host) { Renderer = adapter };
        outer.Invalidated += (_, _) => controller.InvalidateVisual();
        outer.OnLoaded();
        host.Draw();
        Assert.AreSame(child.PaintError, nested.LastError);
        Assert.AreSame(parent.PaintError, controller.LastError);
        parent.PaintError = null;
        outer.InvalidateVisual();
        host.Draw();
        Assert.IsNull(controller.LastError);
        Assert.AreSame(child.PaintError, nested.LastError);
        child.PaintError = null;
        inner.InvalidateVisual();
        nestedHost.Draw();
        Assert.IsNull(nested.LastError);
    }

    [TestMethod]
    [DataRow("animation", true)]
    [DataRow("participant", true)]
    [DataRow("deferred", true)]
    [DataRow("animation", false)]
    [DataRow("participant", false)]
    [DataRow("deferred", false)]
    public void SceneFailureBeforePaintRetriesOnlyLayoutErrors(string stage, bool layout)
    {
        using var element = new FailureProbe();
        using var scene = new DrawingScene(null) { Content = element };
        using var host = new TextHost(new TextContext());
        using var controller = new RenderSurfaceController(host) { Renderer = scene.CreateRenderer() };
        scene.Invalidated += (_, _) => controller.InvalidateVisual();
        scene.OnLoaded();
        host.Draw();
        var draws = element.Draws;
        void Callback()
        {
            if (!layout) throw new InvalidOperationException("callback");
            element.MeasureFails = true;
            element.InvalidateMeasure();
            scene.UpdateLayout();
        }
        using var request = stage switch
        {
            "animation" => scene.RequestAnimationFrame(_ => Callback()),
            "participant" => scene.SubscribeFrames(element, _ => { Callback(); return false; }),
            "deferred" => scene.ScheduleBeforeRender(Callback),
            _ => throw new ArgumentOutOfRangeException(nameof(stage))
        };
        Assert.IsNotNull(request);
        host.Draw();
        var failure = controller.LastError;
        Assert.AreEqual(layout ? "measure-probe" : "callback", failure?.Message);
        element.MeasureFails = false;
        element.InvalidateMeasure();
        scene.InvalidateVisual();
        host.Draw();
        if (layout) Assert.IsNull(controller.LastError);
        else Assert.AreSame(failure, controller.LastError);
        Assert.AreEqual(layout ? draws + 1 : draws, element.Draws);
    }

    private sealed class FailureProbe : DrawingElement
    {
        internal bool MeasureFails;
        internal Exception? PaintError;
        internal int Draws;
        protected override Size MeasureOverride(Size constraint) =>
            MeasureFails ? throw new InvalidOperationException("measure-probe") : new Size(24, 20);
        protected override void OnDraw(IDrawingContext context)
        {
            Draws++;
            if (PaintError is not null) throw PaintError;
        }
    }

    [TestMethod, DoNotParallelize]
    public void SceneFailureRetriesOnlyAfterChange()
    {
        using var element = new FailureProbe();
        using var scene = new DrawingScene(null) { Content = element };
        using var host = new TextHost(new TextContext());
        using var controller = new RenderSurfaceController(host) { Renderer = scene.CreateRenderer() };
        scene.Invalidated += (_, _) => controller.InvalidateVisual();
        scene.OnLoaded();
        host.Draw();
        element.MeasureFails = true;
        element.InvalidateMeasure();
        host.Draw();
        Assert.AreEqual("measure-probe", controller.LastError?.Message);
        element.MeasureFails = false;
        element.InvalidateMeasure();
        host.Draw();
        Assert.IsNull(controller.LastError);
        var draws = element.Draws;
        scene.InvalidateVisual();
        host.Draw();
        Assert.AreEqual(draws + 1, element.Draws);
    }

    [TestMethod, DoNotParallelize]
    public void SceneFailureLoggingIsBoundedAndPopupIsIndependent()
    {
        using var main = new FailureProbe();
        using var parent = new DrawingScene(null) { Content = main };
        using var primary = new TextHost(new TextContext());
        using var window = new RenderSurfaceController(primary) { Renderer = parent.CreateRenderer() };
        parent.OnLoaded();
        primary.Draw();
        using var element = new FailureProbe { PaintError = new InvalidOperationException("paint-probe") };
        using var popup = new DrawingScene(null) { Content = element };
        using var host = new TextHost(new TextContext());
        using var controller = new RenderSurfaceController(host) { Renderer = popup.CreateRenderer() };
        popup.Invalidated += (_, _) => controller.InvalidateVisual();
        popup.OnLoaded();
        var original = Console.Error;
        using var log = new StringWriter();
        Console.SetError(log);
        try
        {
            host.Draw();
            Assert.AreSame(element.PaintError, controller.LastError);
            for (var i = 0; i < 100; i++)
            {
                popup.InvalidateVisual();
                popup.InvalidateVisual();
                host.Draw();
                host.Draw();
            }
            Assert.AreEqual(101, element.Draws);
            Assert.AreEqual(1, log.ToString().Split("paint-probe").Length - 1);
            var count = main.Draws;
            window.InvalidateVisual();
            primary.Draw();
            Assert.AreEqual(count + 1, main.Draws);
            Assert.IsNull(window.LastError);
            element.PaintError = null;
            popup.InvalidateVisual();
            host.Draw();
            Assert.IsNull(controller.LastError);
            element.PaintError = new InvalidOperationException("paint-probe");
            popup.InvalidateVisual();
            host.Draw();
            Assert.AreEqual(2, log.ToString().Split("paint-probe").Length - 1);
        }
        finally { Console.SetError(original); }
    }

    [TestMethod]
    public void SceneFailureDeviceLossStaysFaulted()
    {
        using var element = new FailureProbe { PaintError = new System.Runtime.InteropServices.COMException("lost", unchecked((int)0x887A0005)) };
        using var scene = new DrawingScene(null) { Content = element };
        using var host = new TextHost(new TextContext());
        using var controller = new RenderSurfaceController(host) { Renderer = scene.CreateRenderer() };
        scene.Invalidated += (_, _) => controller.InvalidateVisual();
        scene.OnLoaded();
        host.Draw();
        Assert.AreSame(element.PaintError, controller.LastError);
        scene.InvalidateVisual();
        host.Draw();
        Assert.AreEqual(1, element.Draws);
    }

    private sealed class FailedSurface : TextContext, IRenderSurfaceFailureFeature
    {
        public Exception? LastError { get; set; }
    }

    [TestMethod]
    public void SceneFailureNativeSurfaceErrorRequiresExplicitRetry()
    {
        using var element = new FailureProbe();
        using var scene = new DrawingScene(null) { Content = element };
        var surface = new FailedSurface();
        using var host = new TextHost(surface);
        using var controller = new RenderSurfaceController(host) { Renderer = scene.CreateRenderer() };
        scene.Invalidated += (_, _) => controller.InvalidateVisual();
        scene.OnLoaded();
        host.Draw();
        surface.LastError = new InvalidOperationException("surface-probe");
        host.ChangeState();
        Assert.AreSame(surface.LastError, controller.LastError);
        surface.LastError = null;
        scene.InvalidateVisual();
        host.Draw();
        Assert.AreEqual(1, element.Draws);
        controller.Retry();
        host.Draw();
        Assert.AreEqual(2, element.Draws);
    }

    [TestMethod, DoNotParallelize]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public void SceneFailureWindowWaitsForEverySurface(bool failBoth, bool failReset)
    {
        TestAppContext.EnsureInitialized();
        using var window = new Window();
        var app = new RenderApplication(MxuiApplication.SharedApplication!,
            new RenderBackendRegistration("test", RenderDrawingMode.Software, _ => new TextHost(new TextContext())), injection: true);
        var recovery = app.GetWindowRecovery(window);
        using var left = new FailureProbe();
        using var right = new FailureProbe();
        using var a = new DrawingScene(null) { Content = left };
        using var b = new DrawingScene(null) { Content = right };
        using var first = new TextHost(new TextContext());
        using var second = new TextHost(new TextContext());
        using var one = new RenderSurfaceController(first) { Renderer = a.CreateRenderer() };
        using var two = new RenderSurfaceController(second) { Renderer = b.CreateRenderer() };
        using var viewA = new DrawingContentView(a) { RecoveryController = one };
        using var viewB = new DrawingContentView(b) { RecoveryController = two };
        one.RecoveryChanged += (_, _) => viewA.NotifyRecovery();
        two.RecoveryChanged += (_, _) => viewB.NotifyRecovery();
        recovery.Add(viewA);
        recovery.Add(viewB);
        a.Invalidated += (_, _) => one.InvalidateVisual();
        b.Invalidated += (_, _) => two.InvalidateVisual();
        a.OnLoaded();
        b.OnLoaded();
        first.Draw();
        second.Draw();
        left.PaintError = new InvalidOperationException("first");
        a.InvalidateVisual();
        first.Draw();
        Assert.AreSame(left.PaintError, recovery.Status.Error);
        Assert.IsTrue(recovery.CanRetry);
        if (failReset)
        {
            Assert.IsTrue(recovery.InjectFailure(RenderRecoveryFaultPoint.ResourceReset));
            Assert.IsFalse(recovery.Retry());
            var resetError = recovery.Status.Error;
            Assert.AreEqual(RenderRecoveryStage.Resources, recovery.Status.Stage);
            recovery.Remove(viewA);
            recovery.Remove(viewB);
            Assert.AreEqual(RenderRecoveryPhase.Faulted, recovery.Status.Phase);
            Assert.AreSame(resetError, recovery.Status.Error);
            return;
        }
        if (failBoth)
        {
            right.PaintError = new InvalidOperationException("second");
            b.InvalidateVisual();
            second.Draw();
        }
        var ready = 0;
        recovery.Changed += (_, _) => { if (recovery.Status.Phase == RenderRecoveryPhase.Ready) ready++; };
        left.PaintError = null;
        a.InvalidateVisual();
        first.Draw();
        Assert.IsNull(viewA.LastRenderError);
        if (failBoth)
        {
            Assert.AreEqual(0, ready);
            Assert.AreEqual(RenderRecoveryPhase.Faulted, recovery.Status.Phase);
            Assert.AreSame(right.PaintError, recovery.Status.Error);
            right.PaintError = null;
            b.InvalidateVisual();
            second.Draw();
        }
        Assert.AreEqual(RenderRecoveryPhase.Ready, recovery.Status.Phase);
        Assert.IsNull(recovery.Status.Error);
        Assert.IsFalse(recovery.CanRetry);
        Assert.IsFalse(recovery.RetryCommand.CanExecute(null));
        Assert.AreEqual(1, ready);
        recovery.Remove(viewA);
        recovery.Remove(viewB);
    }
}
