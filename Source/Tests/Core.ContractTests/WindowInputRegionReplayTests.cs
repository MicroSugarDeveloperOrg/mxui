using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class WindowInputRegionReplayTests
{
    [TestMethod]
    [DataRow(false, RenderDrawingMode.Software)]
    [DataRow(true, RenderDrawingMode.Software)]
    [DataRow(false, RenderDrawingMode.NativeGpu)]
    [DataRow(true, RenderDrawingMode.NativeGpu)]
    [DataRow(false, RenderDrawingMode.SkiaGpu)]
    [DataRow(true, RenderDrawingMode.SkiaGpu)]
    public void ExplicitRetryReplaysLatestInputSnapshotWithoutChangingSelectedMode(bool automatic, RenderDrawingMode mode)
    {
        using var environment = new EnvironmentScope(); var app = environment.Application;
        var window = new Window { AutoInputRegion = automatic };
        var handler = new RecordingHandler(window); handler.SetVirtualView(window); window.Handler = handler;
        var source = new object(); var initial = Region(.1); var replacement = Region(.6);
        if (automatic) WindowInputRegions.SetContribution(window, source, initial); else window.InputRegion = initial;
        using var scene = new DrawingScene(); using var view = new DrawingContentView(scene);
        var host = new Host(); using var controller = new RenderSurfaceController(host) { Renderer = new Renderer() };
        view.RecoveryController = controller;
        controller.RecoveryChanged += (_, _) => view.NotifyRecovery();
        var rendering = new RenderApplication(app, new("test.replay", mode, _ => host), injection: true);
        var recovery = rendering.GetWindowRecovery(window); recovery.Add(view);
        try
        {
            Assert.IsTrue(recovery.InjectFailure()); host.Tick(); Assert.IsTrue(recovery.CanRetry);
            if (automatic) WindowInputRegions.SetContribution(window, source, replacement); else window.InputRegion = replacement;
            var expected = WindowInputRegions.GetEffective(window);
            handler.Calls.Clear(); handler.Snapshots.Clear();
            Assert.IsTrue(recovery.Retry(), recovery.Status.Error?.ToString()); host.Tick();
            Assert.AreEqual(RenderRecoveryPhase.Ready, recovery.Status.Phase);
            CollectionAssert.AreEqual(new[] { WindowPresentationRecoveryRequest.Command, nameof(IWindow.TitleBarLayoutMode),
                nameof(IWindow.Opacity), nameof(IWindow.Shape), nameof(IWindow.InputRegion) }, handler.Calls);
            Assert.AreSame(expected, handler.Snapshots.Single());
            Assert.IsTrue(expected!.Contains(new Point(.7, .2))); Assert.IsFalse(expected.Contains(new Point(.2, .2)));
            Assert.AreEqual(mode, rendering.Mode);
            Assert.IsTrue(replacement.Contains(new Point(.7, .2)));

            // Removing the live source while faulted must not replay the old contribution.
            recovery.InjectFailure(); host.Tick();
            if (automatic) WindowInputRegions.SetContribution(window, source, null); else window.InputRegion = null;
            handler.Snapshots.Clear(); Assert.IsTrue(recovery.Retry()); host.Tick();
            if (automatic) Assert.AreEqual(0, handler.Snapshots.Single()!.Primitives.Count);
            else Assert.IsNull(handler.Snapshots.Single());
            Assert.AreEqual(mode, rendering.Mode);
        }
        finally { window.OnClosed(EventArgs.Empty); view.RecoveryController = null; }
    }

    [TestMethod]
    public void FailedPresentationDoesNotReplayUntilAnExplicitSuccessfulRetry()
    {
        using var environment = new EnvironmentScope(); var app = environment.Application;
        var window = new Window { InputRegion = Region(.1) };
        var handler = new RecordingHandler(window) { FailPresentation = true }; handler.SetVirtualView(window); window.Handler = handler;
        using var scene = new DrawingScene(); using var view = new DrawingContentView(scene);
        var host = new Host(); using var controller = new RenderSurfaceController(host) { Renderer = new Renderer() };
        view.RecoveryController = controller; controller.RecoveryChanged += (_, _) => view.NotifyRecovery();
        var rendering = new RenderApplication(app, new("test.replay.software", RenderDrawingMode.Software, _ => host), injection: true);
        var recovery = rendering.GetWindowRecovery(window); recovery.Add(view);
        try
        {
            recovery.InjectFailure(); host.Tick(); handler.Snapshots.Clear();
            Assert.IsFalse(recovery.Retry()); Assert.AreEqual(RenderRecoveryStage.Presentation, recovery.Status.Stage);
            Assert.AreEqual(0, handler.Snapshots.Count); host.Tick(); Assert.AreEqual(1, recovery.Status.Attempt);
            var latest = Region(.6); window.InputRegion = latest; handler.Snapshots.Clear(); handler.FailPresentation = false;
            Assert.IsTrue(recovery.Retry(), recovery.Status.Error?.ToString()); host.Tick(); Assert.AreSame(latest, handler.Snapshots.Single());
            Assert.AreEqual(2, recovery.Status.Attempt); Assert.AreEqual(RenderRecoveryPhase.Ready, recovery.Status.Phase);
        }
        finally { window.OnClosed(EventArgs.Empty); view.RecoveryController = null; }
    }

    private static WindowInputRegion Region(double x) => new(new WindowShapeRectangle(new Rect(x, .1, .2, .2)));
    private sealed class EnvironmentScope : IDisposable
    {
        private readonly IMxuiApplication _previous = TestAppContext.EnsureInitialized();
        internal MxuiApplication Application { get; }
        internal EnvironmentScope()
        {
            TestAppContext.CreateBuilder().UseViewHandler(() => _previous.ViewHandlerProvider)
                .UseDispatcher(() => new InlineDispatcher()).Build();
            Application = (MxuiApplication)MxuiApplication.SharedApplication;
        }
        public void Dispose() => MxuiApplication.SharedApplication = _previous;
    }
    private sealed class InlineDispatcher : MxuiDispatcherBase
    { public override bool IsInvokeRequired => false; protected override void Post(Action action) => action(); }
    private sealed class RecordingHandler(Window window) : IViewHandler
    {
        internal readonly List<string> Calls = new();
        internal readonly List<WindowInputRegion?> Snapshots = new();
        internal bool FailPresentation;
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;
        public void SetVirtualView(IVirtualView view) => VirtualView = view;
        public void DisconnectHandler() { }
        public void UpdateValue(string property)
        { Calls.Add(property); if (property == nameof(IWindow.InputRegion)) Snapshots.Add(WindowInputRegions.GetEffective(window)); }
        public bool Invoke(string command, object? args = null)
        {
            Calls.Add(command);
            if (args is WindowPresentationRecoveryRequest request)
            { if (FailPresentation) throw new InvalidOperationException("Injected presentation reset failure."); request.TrySetResult(true); }
            return true;
        }
    }
    private sealed class Host : IRenderSurfaceHost, IRenderSurface, IRenderSurfaceResourceRecoveryFeature
    {
        public IRenderSurface Surface => this;
        public IPlatformView PlatformView { get; } = new PlatformView<object>(new(), 0, () => { });
        public bool IsVisible => true;
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(1040, 820), 2080, 1640, 2, 1);
        public bool IsRecovering => false;
        public bool IsRecoveryReady => true;
        public bool RequestRecovery() => true;
        public event EventHandler? StateChanged { add { } remove { } }
        public event EventHandler? Frame;
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public void RequestFrame() { }
        public void CancelFrame() { }
        public void SetFrame(Rect rect) { }
        public void Tick() => Frame?.Invoke(this, EventArgs.Empty);
        public void Dispose() { }
    }
    private sealed class Renderer : IRenderSurfaceRenderer
    {
        public void Attach(IRenderSurface surface) { }
        public void Resize(RenderSurfaceInfo info) { }
        public void Render(RenderFrame frame) { }
        public void Detach() { }
    }
}
