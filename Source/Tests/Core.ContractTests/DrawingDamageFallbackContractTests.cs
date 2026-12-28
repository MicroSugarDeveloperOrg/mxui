using System.Runtime.ExceptionServices;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingDamageFallbackContractTests
{
    [TestCategory("Performance")]
    [TestMethod]
    public void WarmFrameworkDamageCaptureDoesNotAllocateCollectionEnumerators()
    {
        using var scene = new DrawingScene(null);
        using var parent = new DrawingPanel(); scene.Children.Add(parent);
        for (var index = 0; index < 64; index++)
            parent.Children.Add(new DrawingPanel { Width = 10, Height = 10 });
        scene.Arrange(new Rect(0, 0, 300, 200)); parent.Arrange(new Rect(0, 0, 200, 100));
        var tracker = new DrawingDamageTracker();
        for (var warm = 0; warm < 4; warm++) tracker.Capture(scene, tracker.Version);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 100; frame++) tracker.Capture(scene, tracker.Version);
        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before,
            "Retained framework child snapshots and bounds dictionaries should make warm capture allocation-free.");
        parent.Arrange(new Rect(10, 5, 200, 100)); tracker.Record(scene, parent);
        Assert.IsNotNull(tracker.Pending, "Live geometry is still recaptured; this is not a bounds cache.");
    }
    [TestMethod]
    public void FirstInvalidationDoesNotRewalkTheSourceAndReusedCaptureKeepsOldInk()
    {
        using var scene = new DrawingScene(null); using var panel = new CountingPanel();
        scene.Children.Add(panel); scene.Arrange(new Rect(0, 0, 300, 200)); panel.Arrange(new Rect(0, 0, 20, 20));
        var tracker = new DrawingDamageTracker(); tracker.Capture(scene, tracker.Version);
        panel.Arrange(new Rect(10, 0, 20, 20)); panel.Reads = 0; tracker.Record(scene, panel);
        Assert.AreEqual(1, panel.Reads, "The first full capture already contains the source subtree.");
        Assert.AreEqual(new Rect(0, 0, 30, 20), tracker.Pending);
        tracker.Capture(scene, tracker.Version);
        panel.Arrange(new Rect(20, 0, 20, 20)); tracker.Record(scene, panel);
        Assert.AreEqual(new Rect(10, 0, 30, 20), tracker.Pending, "Spare dictionary reuse must not erase presented old bounds.");
        tracker.Reset(); Assert.IsNull(tracker.Pending);
        tracker.Capture(scene, tracker.Version); tracker.Record(scene, panel);
        Assert.AreEqual(new Rect(20, 0, 20, 20), tracker.Pending);
    }
    [TestMethod]
    public void ConsumedFrameWorkDoesNotWakeHostButPaintMutationStillDoes()
    {
        using var tree = new DrawingSubtreeSnapshotTests.Fixture(); tree.Render(); tree.Render();
        var notifications = 0; tree.Scene.Invalidated += (_, _) => notifications++;
        using var animation = tree.Scene.SubscribeFrames(tree.Child, _ => { tree.Child.InvalidateVisual(); return false; });
        Assert.AreEqual(1, notifications); notifications = 0;
        tree.Render();
        Assert.AreEqual(0, notifications, "The last pre-paint invalidation was presented in this frame.");
        tree.Child.OnPaint = () => { tree.Child.OnPaint = null; tree.Child.InvalidateVisual(); };
        tree.Render();
        Assert.AreEqual(1, notifications, "A mutation during paint must retain the conservative follow-up.");
        Assert.IsNull(tree.Scene.PendingDamage);
        notifications = 0; tree.Render(); Assert.AreEqual(0, notifications);
        tree.Child.InvalidateVisual(); Assert.AreEqual(1, notifications);
        Assert.IsNotNull(tree.Scene.PendingDamage);
    }
    private sealed class CountingPanel : DrawingPanel, IDrawingContainer
    {
        public int Reads;
        IDrawingElementCollection IDrawingContainer.Children { get { Reads++; return Children; } }
    }
    [TestMethod, DataRow(true), DataRow(false)]
    public void LiveClippedSourceBoundsAvoidDescendantWalkWithoutCachingGeometry(bool clipped)
    {
        using var scene = new DrawingScene(null);
        using var panel = new CountingPanel { ClipToBounds = clipped, LocalInkBounds = new Rect(0, 0, 20, 20) };
        using var child = new DrawingPanel(); scene.Children.Add(panel); panel.Children.Add(child);
        scene.Arrange(new Rect(0, 0, 300, 200)); panel.Arrange(new Rect(10, 10, 20, 20)); child.Arrange(new Rect(15, 0, 30, 10));
        var tracker = new DrawingDamageTracker(); tracker.Capture(scene, tracker.Version);
        tracker.Record(scene, child); // The batch's first invalidation still performs global validation.
        panel.Arrange(new Rect(40, 10, 20, 20)); panel.Reads = 0;
        tracker.Record(scene, panel);
        Assert.AreEqual(clipped ? 0 : 1, panel.Reads);
        Assert.AreEqual(new Rect(10, 10, clipped ? 50 : 75, 20), tracker.Pending);
        panel.Arrange(new Rect(70, 10, 20, 20)); panel.Reads = 0;
        tracker.Record(scene, panel);
        Assert.AreEqual(clipped ? 0 : 1, panel.Reads);
        Assert.AreEqual(new Rect(10, 10, clipped ? 80 : 105, 20), tracker.Pending, "Every mutation must read live source geometry.");
        tracker.Capture(scene, tracker.Version);
        tracker.Record(scene, child);
        Assert.IsNotNull(tracker.Pending, "Full capture must still retain individual descendant bounds.");
    }
    [TestMethod, DataRow(false), DataRow(true)]
    public void StructuralCaptureRevalidatesUnknownInkAgainstAncestorClip(bool clipped)
    {
        using var scene = new DrawingScene(null);
        using var parent = new DrawingPanel { ClipToBounds = clipped, LocalInkBounds = new Rect(0, 0, 80, 50) };
        scene.Children.Add(parent); scene.Arrange(new Rect(0, 0, 300, 200)); parent.Arrange(new Rect(10, 10, 80, 50));
        var tracker = new DrawingDamageTracker(); tracker.Capture(scene, tracker.Version); tracker.Record(scene, parent);
        using var unknown = new ApplicationStack(); parent.Children.Add(unknown);
        unknown.Arrange(new Rect(0, 0, 10, 10)); tracker.Record(scene, parent);
        Assert.AreEqual(clipped ? new Rect(10, 10, 80, 50) : (Rect?)null, tracker.Pending);
    }

    [TestMethod, DataRow("none", false), DataRow("surface", false), DataRow("layout", true), DataRow("mask", true)]
    public void UnboundedStackRetainsSeparateChildDamageOnlyUnderAnActualClip(string clip, bool clipped)
    {
        using var scene = new DrawingScene(null);
        using var viewport = new DrawingPanel { ClipToBounds = clip is "layout" or "surface", LocalInkBounds = new Rect(0, 0, 90, 60) };
        if (clip == "mask") viewport.Effects = new DrawingEffectChain(new DrawingClipEffect(new Rect(0, 0, 90, 60)));
        using var stack = new ApplicationStack();
        using var child = new DrawingPanel();
        scene.Children.Add(viewport); viewport.Children.Add(stack); stack.Children.Add(child);
        scene.Arrange(new Rect(0, 0, 300, 200));
        viewport.Arrange(clip == "surface" ? new Rect(0, 0, 300, 200) : new Rect(20, 30, 90, 60));
        stack.Arrange(new Rect(0, 0, 150, 100));
        child.Arrange(new Rect(70, 40, 40, 30));

        var tracker = new DrawingDamageTracker(); tracker.Capture(scene, tracker.Version);
        tracker.Record(scene, child);
        Assert.AreEqual(clipped ? new Rect(90, 70, 20, 20) : (Rect?)null, tracker.Pending);

        // Subsequent invalidation follows the live ancestry through the unknown stack.
        child.Arrange(new Rect(60, 35, 12, 10));
        tracker.Record(scene, child);
        Assert.AreEqual(clipped ? new Rect(80, 65, 30, 25) : (Rect?)null, tracker.Pending);
        tracker.Record(scene, stack);
        Assert.AreEqual(clipped ? new Rect(20, 30, 90, 60) : (Rect?)null, tracker.Pending);
    }

    [TestMethod]
    public void ClippedUnboundedStackRepaintsTheSamePixelsAsFullFrame()
    {
        using var scene = new DrawingScene(null) { Background = Brushes.White };
        using var viewport = new DrawingBorder { Width = 100, Height = 70, ClipToBounds = true,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        using var stack = new ApplicationStack();
        using var child = new DrawingBorder { Height = 100, Background = Brushes.Blue };
        viewport.Child = stack;
        stack.Children.Add(child);
        scene.Content = viewport;
        var surface = new PixelSurface();
        var renderer = scene.CreateRenderer();
        renderer.Attach(surface);
        try
        {
            scene.OnLoaded();
            scene.Measure(surface.Info.LogicalSize.Width, surface.Info.LogicalSize.Height);
            renderer.Resize(surface.Info);
            for (var frame = 1; frame <= 3; frame++)
                surface.Render(renderer, new(frame, TimeSpan.Zero, TimeSpan.Zero));
            var baseline = surface.Image!.CopyRgba32Pixels();
            child.Background = Brushes.Red;
            Assert.IsNotNull(scene.PendingDamage);
            Assert.IsTrue(scene.PendingDamage.Value.Width <= 100 && scene.PendingDamage.Value.Height <= 70);
            surface.Render(renderer, new(4, TimeSpan.Zero, TimeSpan.Zero, scene.PendingDamage));
            var partial = surface.Image!.CopyRgba32Pixels();
            Assert.IsFalse(baseline.SequenceEqual(partial));

            scene.InvalidateVisual();
            surface.Render(renderer, new(5, TimeSpan.Zero, TimeSpan.Zero));
            CollectionAssert.AreEqual(partial, surface.Image!.CopyRgba32Pixels());
        }
        finally { renderer.Detach(); }
    }

    private sealed class PixelSurface : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(300, 200), 300, 200, 1, 1, 1);
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => this as TFeature;
        private IDrawingContext? _drawing;
        public DrawingImage? Image { get; private set; }

        public void Render(IRenderSurfaceRenderer renderer, RenderFrame frame)
        {
            Image = TestSnapshots.Create().Capture(Info, context =>
            {
                // Damage rendering expects the pixels outside the update to survive.
                if (Image is { } previous)
                {
                    var bounds = new Rect(0, 0, Info.PixelWidth, Info.PixelHeight);
                    ((IImageDrawingContext)context).DrawImage(previous, bounds, bounds);
                }
                _drawing = context;
                try { renderer.Render(frame); }
                finally { _drawing = null; }
            });
        }

        public IDrawingSession BeginDraw() => new Session(_drawing ?? throw new InvalidOperationException());
        private sealed class Session(IDrawingContext context) : IDrawingSession
        {
            public IDrawingContext Context => context;
            public void Dispose() { }
        }
    }

    private sealed class ApplicationStack : DrawingStack { }

    [TestMethod, DataRow(false), DataRow(true)]
    public void CoveredAncestorClipAvoidsRepeatedInkQueriesAndKeepsMovedClipDamage(bool regions)
    {
        using var scene = new DrawingScene(null);
        using var viewport = new DrawingPanel { ClipToBounds = true };
        using var stack = new DrawingStack { ClipToBounds = false };
        using var leaf = new InkProbe();
        scene.Children.Add(viewport); viewport.Children.Add(stack); stack.Children.Add(leaf);
        scene.Arrange(new Rect(0, 0, 300, 200));
        viewport.Arrange(new Rect(20, 30, 90, 60));
        stack.Arrange(new Rect(0, 0, 180, 80)); leaf.Arrange(new Rect(10, 10, 20, 20));
        var tracker = new DrawingDamageTracker { TracksRegions = regions };
        tracker.Capture(scene, tracker.Version); tracker.Record(scene, viewport);
        leaf.Arrange(new Rect(160, 0, 40, 20)); leaf.Reads = 0;
        tracker.Record(scene, stack);
        Assert.AreEqual(new Rect(20, 30, 90, 60), tracker.Pending);
        Assert.AreEqual(0, leaf.Reads, "An already dirty ancestor clip needs no descendant ink recomputation.");

        viewport.Arrange(new Rect(140, 30, 90, 60));
        tracker.Record(scene, stack);
        Assert.AreEqual(new Rect(20, 30, 210, 60), tracker.Pending,
            "Moving the clip must preserve the presented old pixels and include the new clip.");
    }

    [TestMethod]
    public void DisjointDirtyEdgesDoNotStandInForTheGapInsideTheirAncestorClip()
    {
        using var scene = new DrawingScene(null);
        using var viewport = new DrawingPanel { ClipToBounds = true };
        using var stack = new DrawingStack { ClipToBounds = false };
        using var left = new InkProbe(); using var right = new InkProbe();
        scene.Children.Add(viewport); viewport.Children.Add(stack);
        stack.Children.Add(left); stack.Children.Add(right);
        scene.Arrange(new Rect(0, 0, 300, 200)); viewport.Arrange(new Rect(20, 30, 90, 60));
        stack.Arrange(new Rect(0, 0, 90, 60));
        left.Arrange(new Rect(0, 0, 20, 60)); right.Arrange(new Rect(70, 0, 20, 60));
        var tracker = new DrawingDamageTracker { TracksRegions = true };
        tracker.Capture(scene, tracker.Version); tracker.Record(scene, left); tracker.Record(scene, right);
        Assert.AreEqual(new Rect(20, 30, 90, 60), tracker.Pending);
        Assert.IsNotNull(tracker.PendingRegions);
        Assert.AreEqual(2, tracker.PendingRegions.Count);
        left.Reads = right.Reads = 0;
        tracker.Record(scene, stack);
        Assert.IsTrue(left.Reads > 0 && right.Reads > 0, "The clean gap requires a live subtree union.");
        Assert.IsNull(tracker.PendingRegions, "Invalidating the whole stack now covers the gap too.");
    }

    private sealed class InkProbe : DrawingPanel, IDrawingInkBounds
    {
        public InkProbe() => ClipToBounds = false;
        internal int Reads;
        Rect? IDrawingInkBounds.LocalInkBounds
        { get { Reads++; return new Rect(0, 0, LayoutRect.Width, LayoutRect.Height); } }
    }

    [TestMethod]
    public void CoveredClipCanReuseItsRegionAlongsideAnUnrelatedDirtyRegion()
    {
        using var scene = new DrawingScene(null);
        using var viewport = new DrawingPanel { ClipToBounds = true };
        using var stack = new DrawingStack { ClipToBounds = false };
        using var leaf = new InkProbe();
        using var outside = new DrawingPanel();
        scene.Children.Add(viewport); scene.Children.Add(outside);
        viewport.Children.Add(stack); stack.Children.Add(leaf);
        scene.Arrange(new Rect(0, 0, 300, 200)); viewport.Arrange(new Rect(20, 30, 90, 60));
        stack.Arrange(new Rect(0, 0, 180, 80)); leaf.Arrange(new Rect(10, 10, 20, 20));
        outside.Arrange(new Rect(250, 150, 20, 20));
        var tracker = new DrawingDamageTracker { TracksRegions = true };
        tracker.Capture(scene, tracker.Version); tracker.Record(scene, outside); tracker.Record(scene, viewport);
        Assert.IsNotNull(tracker.PendingRegions); Assert.AreEqual(2, tracker.PendingRegions.Count);
        leaf.Reads = 0; tracker.Record(scene, stack);
        Assert.AreEqual(0, leaf.Reads);
        Assert.IsNotNull(tracker.PendingRegions); Assert.AreEqual(2, tracker.PendingRegions.Count);
        Assert.IsTrue(RenderDamageRegion.Covers(tracker.PendingRegions, new Rect(250, 150, 20, 20)));
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void CoveredClipPartialPixelsMatchFullAfterOverflowChanges(bool blur)
    {
        using var scene = new DrawingScene(null) { Background = Brushes.White };
        using var viewport = new DrawingBorder { Width = 100, Height = 70, ClipToBounds = true,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        using var stack = new DrawingStack { ClipToBounds = false };
        using var child = new DrawingBorder { Height = 100, Background = Brushes.Blue };
        if (blur) child.Effects = new DrawingEffectChain(new DrawingBlurEffect(2));
        viewport.Child = stack; stack.Children.Add(child); scene.Content = viewport;
        var surface = new PixelSurface();
        var renderer = scene.CreateRenderer(); renderer.Attach(surface);
        try
        {
            scene.OnLoaded(); scene.Measure(300, 200); renderer.Resize(surface.Info);
            for (var frame = 1; frame <= 3; frame++) surface.Render(renderer, new(frame, TimeSpan.Zero, TimeSpan.Zero));
            var next = 4;
            foreach (var offset in new[] { 12.5, -18.25, 70.5 })
            {
                viewport.Background = next % 4 == 0 ? Brushes.Green : Brushes.White;
                child.Background = next % 4 == 0 ? Brushes.Red : Brushes.Blue;
                child.RenderTransform = DrawingTransform.Translation(offset, 4.25);
                stack.InvalidateVisual();
                Assert.IsNotNull(scene.PendingDamage);
                Assert.IsTrue(scene.PendingDamage.Value.Width <= 100 && scene.PendingDamage.Value.Height <= 70);
                surface.Render(renderer, new(next++, TimeSpan.Zero, TimeSpan.Zero, scene.PendingDamage));
                var partial = surface.Image!.CopyRgba32Pixels();
                scene.InvalidateVisual(); surface.Render(renderer, new(next++, TimeSpan.Zero, TimeSpan.Zero));
                CollectionAssert.AreEqual(partial, surface.Image!.CopyRgba32Pixels(), "Offset " + offset);
            }
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void ExpandingEffectsRetainLiveDescendantTraversal()
    {
        using var scene = new DrawingScene(null); using var panel = new CountingPanel(); using var child = new DrawingPanel();
        scene.Children.Add(panel); panel.Children.Add(child);
        panel.Effects = new MicroSugar.Mxui.Rendering.DrawingEffectChain(new MicroSugar.Mxui.Rendering.DrawingBlurEffect(1));
        scene.Arrange(new Rect(0, 0, 300, 200)); panel.Arrange(new Rect(10, 10, 80, 50)); child.Arrange(new Rect(0, 0, 10, 10));
        var tracker = new DrawingDamageTracker(); tracker.Capture(scene, tracker.Version); tracker.Record(scene, child);
        panel.Reads = 0; tracker.Record(scene, panel);
        Assert.IsTrue(panel.Reads > 0, "Effects that expand output must use full live subtree geometry.");
    }
    [TestMethod]
    public void NormalUnboundedDrawingFallsBackWithoutThrowingPerFrameExceptions()
    {
        using var scene = new DrawingScene(null);
        using var child = new DrawingPanel { ClipToBounds = false, Theme = null };
        scene.Children.Add(child); scene.Arrange(new Rect(0, 0, 300, 200)); child.Arrange(new Rect(20, 30, 100, 50));
        var tracker = new DrawingDamageTracker(); var exceptions = 0; var thread = Environment.CurrentManagedThreadId;
        EventHandler<FirstChanceExceptionEventArgs> observed = (_, _) =>
        { if (Environment.CurrentManagedThreadId == thread) exceptions++; };
        AppDomain.CurrentDomain.FirstChanceException += observed;
        try { for (var frame = 0; frame < 100; frame++) tracker.Capture(scene, tracker.Version); }
        finally { AppDomain.CurrentDomain.FirstChanceException -= observed; }
        Assert.AreEqual(0, exceptions, "Unsupported partial-damage bounds are a normal full-repaint branch.");
        Assert.IsNull(tracker.Pending);
        child.LocalInkBounds = new Rect(0, 0, 100, 50);
        tracker.Capture(scene, tracker.Version); tracker.Record(scene, child);
        Assert.AreEqual(new Rect(20, 30, 100, 50), tracker.Pending, "Adding conservative bounds restores partial damage.");
        child.LocalInkBounds = null; tracker.Record(scene, child);
        Assert.IsNull(tracker.Pending, "A later unbounded change must still force full repaint.");
    }
}
