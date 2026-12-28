using System.Diagnostics;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

public partial class DrawingButtonContractTests
{
    private static IDisposable ViewportProviders() => TestAppContext.OverrideProvider(_ =>
    {
        var provider = new Provider(); provider.RegisterDrawingContentViews(() => new Host()); return provider;
    });
    private static void BindViewportCaption(DrawingTextBlock caption) => BindableValueSubscription.ApplyLocal(caption,
        DrawingTextBlock.TextProperty, new AdaptiveValue<string>(() => "unknown",
            new(new AdaptiveCondition(maxWidth: 600), () => "narrow"),
            new(new AdaptiveCondition(minWidth: 600), () => "wide")));

    [TestMethod]
    public void AdaptiveHostViewportUsesExternalLogicalAllocationAndTracksRotation()
    {
        using var providers = ViewportProviders(); using var scene = new DrawingScene(null);
        using var caption = new DrawingTextBlock { Theme = null }; scene.Children.Add(caption); BindViewportCaption(caption);
        using var view = new DrawingContentView(scene);
        Assert.IsNull(Adaptive.GetViewportWidth(scene)); Assert.AreEqual("unknown", caption.Text,
            "A default zero LayoutRect before the first native allocation is not an observed viewport.");
        view.Arrange(new Rect(0, 0, 1280, 800));
        Assert.AreEqual(1280d, Adaptive.GetViewportWidth(scene)); Assert.AreEqual("wide", caption.Text);
        view.Arrange(new Rect(0, 0, 390, 844));
        Assert.AreEqual(390d, Adaptive.GetViewportWidth(scene)); Assert.AreEqual("narrow", caption.Text);
        view.Arrange(new Rect(0, 0, 844, 390));
        Assert.AreEqual(844d, Adaptive.GetViewportWidth(scene)); Assert.AreEqual("wide", caption.Text);
        // Content sizing and its own measurement cannot replace the outer host's allocation.
        scene.Width = 100; scene.Measure(844, 390); scene.UpdateLayout();
        Assert.AreEqual(844d, Adaptive.GetViewportWidth(scene));
        view.Handler!.Invoke(LayoutCommands.SetFrame, new Rect(0, 0, 0, 390));
        Assert.AreEqual(0d, Adaptive.GetViewportWidth(scene)); Assert.AreEqual("narrow", caption.Text);
    }

    [TestMethod]
    public void AdaptiveHostViewportPreservesSceneAndSubtreeLocalOverrides()
    {
        using var providers = ViewportProviders(); using var scene = new DrawingScene(null);
        using var caption = new DrawingTextBlock { Theme = null }; scene.Children.Add(caption); BindViewportCaption(caption);
        Adaptive.SetViewportWidth(scene, 900); Adaptive.SetViewportWidth(caption, 200);
        using var view = new DrawingContentView(scene); view.Arrange(new Rect(0, 0, 700, 600));
        Assert.AreEqual(900d, Adaptive.GetViewportWidth(scene)); Assert.AreEqual("narrow", caption.Text);
        scene.ClearValue(Adaptive.ViewportWidthProperty); Assert.AreEqual(700d, Adaptive.GetViewportWidth(scene));
        caption.ClearValue(Adaptive.ViewportWidthProperty); Assert.AreEqual("wide", caption.Text);
        Adaptive.SetViewportWidth(scene, null); Assert.IsNull(Adaptive.GetViewportWidth(scene)); Assert.AreEqual("unknown", caption.Text);
        view.Arrange(new Rect(0, 0, 400, 600)); Assert.IsNull(Adaptive.GetViewportWidth(scene));
        scene.ClearValue(Adaptive.ViewportWidthProperty); Assert.AreEqual(400d, Adaptive.GetViewportWidth(scene)); Assert.AreEqual("narrow", caption.Text);
    }

    [TestMethod]
    public void AdaptiveHostViewportWithdrawsOnUnloadAndRestoresTheLatestFrameOnRemount()
    {
        using var providers = ViewportProviders(); using var content = new IndependentContent();
        using var view = new DrawingContentView(content); view.Arrange(new Rect(0, 0, 1024, 768));
        Assert.AreEqual(1024d, Adaptive.GetViewportWidth(content));
        view.OnUnloaded(); Assert.IsNull(Adaptive.GetViewportWidth(content));
        view.Arrange(new Rect(0, 0, 390, 844)); Assert.IsNull(Adaptive.GetViewportWidth(content));
        view.OnLoaded(); Assert.AreEqual(390d, Adaptive.GetViewportWidth(content));
        view.Dispose(); Assert.IsNull(Adaptive.GetViewportWidth(content)); Assert.IsFalse(content.IsDisposed);
        using var remount = new DrawingContentView(content); Assert.IsNull(Adaptive.GetViewportWidth(content));
        remount.Arrange(new Rect(0, 0, 844, 390)); Assert.AreEqual(844d, Adaptive.GetViewportWidth(content));
        Adaptive.SetViewportWidth(content, 720); remount.Dispose(); Assert.AreEqual(720d, Adaptive.GetViewportWidth(content));
        content.ClearValue(Adaptive.ViewportWidthProperty); Assert.IsNull(Adaptive.GetViewportWidth(content),
            "Every detached host withdraws its own fallback, including one hidden by a local override.");
    }

    [TestMethod]
    public void AdaptiveHostViewportCoalescesReentrantFramesAndSkipsUnchangedWidthWrites()
    {
        using var providers = ViewportProviders(); using var content = new IndependentContent();
        using var view = new DrawingContentView(content); var writes = 0;
        content.BindableValueWriteCompleted += property =>
        {
            if (!ReferenceEquals(property, Adaptive.ViewportWidthProperty)) return;
            writes++;
            if (Adaptive.GetViewportWidth(content) == 800) view.Handler!.Invoke(LayoutCommands.SetFrame, new Rect(0, 0, 400, 700));
        };
        view.Handler!.Invoke(LayoutCommands.SetFrame, new Rect(0, 0, 800, 700));
        Assert.AreEqual(400d, Adaptive.GetViewportWidth(content)); Assert.AreEqual(400d, content.LayoutRect.Width); Assert.AreEqual(2, writes);
        for (var index = 0; index < 1000; index++) view.Handler.Invoke(LayoutCommands.SetFrame, new Rect(index, 0, 400, 700));
        Assert.AreEqual(2, writes, "Moving or presenting an unchanged-width host must not re-notify its inherited condition scope.");
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void AdaptiveHostViewportNonAotResizeUpdatesHaveBoundedWork()
    {
        using var providers = ViewportProviders(); using var content = new IndependentContent();
        using var view = new DrawingContentView(content); var writes = 0;
        content.BindableValueWriteCompleted += property => { if (ReferenceEquals(property, Adaptive.ViewportWidthProperty)) writes++; };
        var allocated = GC.GetAllocatedBytesForCurrentThread(); var elapsed = Stopwatch.StartNew();
        for (var index = 0; index < 200; index++)
            view.Handler!.Invoke(LayoutCommands.SetFrame, new Rect(0, 0, (index & 1) == 0 ? 1280 : 390, 800));
        elapsed.Stop(); allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Assert.AreEqual(200, writes); Assert.AreEqual(390d, Adaptive.GetViewportWidth(content));
        Assert.IsTrue(elapsed.Elapsed < TimeSpan.FromSeconds(3), $"200 shared-host updates took {elapsed.Elapsed.TotalMilliseconds:F1}ms, allocated {allocated} bytes.");
        Trace.WriteLine($"Adaptive viewport, non-AOT contract host, 200 external frames: {elapsed.Elapsed.TotalMilliseconds:F1}ms, {allocated} bytes; no renderer/platform timing claimed.");
    }

    [TestMethod]
    public void AdaptiveHostResizePublishesFinalInheritedWidthAndArrangementBeforeHitTesting()
    {
        using var providers = ViewportProviders(); using var scene = new DrawingScene(null);
        var panel = new DrawingStack();
        for (var i = 0; i < 40; i++) panel.Children.Add(new DrawingButton { Theme = null, Height = 20, Cursor = CursorShape.Hand });
        var caption = new DrawingTextBlock { Theme = null }; panel.Children.Add(caption); BindViewportCaption(caption);
        scene.Content = panel;
        using var view = new DrawingContentView(scene); view.Arrange(new(0, 0, 800, 1000));
        scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 10, Y = 10, PointerId = 0 });
        var hits = 0;
        using var observer = RenderPerformanceDiagnostics.Subscribe(sample => { if (sample.Stage == "Scene.Input.PrepareHitTest") hits++; });
        view.Arrange(new(0, 0, 390, 900));
        Assert.IsTrue(hits <= 4, "The external allocation must not hit test each inherited width/child arrangement: " + hits);
        Assert.AreEqual(390d, Adaptive.GetViewportWidth(scene)); Assert.AreEqual("narrow", caption.Text);
        Assert.AreEqual(new Size(390, 900), scene.LayoutRect.Size); Assert.AreEqual(CursorShape.Hand, scene.CurrentCursor);
    }
    private sealed class CountingAllocationPanel : DrawingPanel
    {
        internal readonly List<Size> Allocations = new();
        protected override void ArrangeOverride(Size size) { Allocations.Add(size); base.ArrangeOverride(size); }
    }
    private sealed class AllocationRenderer(DrawingScene scene) : IRenderSurfaceRenderer
    {
        public void Attach(IRenderSurface surface) { }
        public void Resize(RenderSurfaceInfo info) => scene.Arrange(new Rect(info.LogicalSize));
        public void Render(RenderFrame frame) { }
        public void Detach() { }
    }
    [TestMethod]
    public void HostQuantizationArrangesOnlyTheFinalSurfaceAllocationAndKeepsAsyncFallback()
    {
        var host = new Host { Available = true };
        using var providers = TestAppContext.OverrideProvider(_ =>
        { var provider = new Provider(); provider.RegisterDrawingContentViews(() => host); return provider; });
        using var scene = new DrawingScene(null); var panel = new CountingAllocationPanel(); scene.Content = panel;
        using var view = new DrawingContentView(scene, _ => new AllocationRenderer(scene));
        host.NormalizeFrame = rect => new(new Size(rect.Width - .01, rect.Height - .01),
            (int)Math.Ceiling(rect.Width * 1.25), (int)Math.Ceiling(rect.Height * 1.25), 1.25, 0);
        panel.Allocations.Clear(); view.Arrange(new(0, 0, 640, 480));
        CollectionAssert.AreEqual(new[] { new Size(639.99, 479.99) }, panel.Allocations,
            "Arrange the reported native geometry once, rather than first laying out requested bounds at the old density.");
        panel.Allocations.Clear(); view.Handler!.Invoke(LayoutCommands.SetFrame, new Rect(20, 10, 640, 480));
        Assert.AreEqual(0, panel.Allocations.Count); Assert.AreEqual(new Size(639.99, 479.99), scene.LayoutRect.Size,
            "Moving an unchanged request must retain its native subpixel allocation.");
        host.NormalizeFrame = null; panel.Allocations.Clear(); view.Arrange(new(0, 0, 600, 400));
        CollectionAssert.AreEqual(new[] { new Size(600, 400) }, panel.Allocations,
            "An asynchronous host still needs the external allocation before its later native callback.");
    }

    [TestMethod]
    public void AdaptiveHostViewportReentrantDisposalDoesNotTouchRetiredHost()
    {
        using var providers = ViewportProviders(); using var content = new IndependentContent(); using var view = new DrawingContentView(content);
        content.BindableValueWriteCompleted += property =>
        { if (ReferenceEquals(property, Adaptive.ViewportWidthProperty) && Adaptive.GetViewportWidth(content) == 1280) view.Dispose(); };
        view.Handler!.Invoke(LayoutCommands.SetFrame, new Rect(0, 0, 1280, 800));
        Assert.IsNull(view.Handler); Assert.IsNull(Adaptive.GetViewportWidth(content)); Assert.IsFalse(content.IsDisposed);
    }

    [TestMethod]
    public void AdaptiveHostViewportRejectsAnUnboundedReentrantAllocationLoop()
    {
        using var providers = ViewportProviders(); using var content = new IndependentContent(); using var view = new DrawingContentView(content);
        var writes = 0;
        content.BindableValueWriteCompleted += property =>
        {
            if (!ReferenceEquals(property, Adaptive.ViewportWidthProperty) || Adaptive.GetViewportWidth(content) is not { } width) return;
            writes++; view.Handler!.Invoke(LayoutCommands.SetFrame, new Rect(0, 0, width == 1280 ? 390 : 1280, 800));
        };
        var failure = Assert.ThrowsExactly<InvalidOperationException>(() => view.Handler!.Invoke(LayoutCommands.SetFrame, new Rect(0, 0, 1280, 800)));
        StringAssert.Contains(failure.Message, "32"); Assert.AreEqual(32, writes);
    }
}
