using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Focused source contracts for this work package; not a device/performance acceptance suite.</summary>
[TestClass]
public class DrawingCompositionContractTests
{
    [TestMethod]
    public void IndependentRequestsValidateFinitePresentationAndNeverClaimSharedOffload()
    {
        var request = new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, 90, TimeSpan.FromSeconds(2),
            CompositionEasing.EaseInOut, iterationCount: 3, autoReverse: true);
        Assert.AreEqual(3, request.IterationCount); Assert.IsTrue(request.AutoReverse); Assert.IsFalse(request.HoldFinalValue);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new IndependentDoubleAnimation(CompositionVisual.OpacityProperty, 0, 2, TimeSpan.FromSeconds(1)));
        Assert.ThrowsExactly<ArgumentException>(() => new IndependentDoubleAnimation(CompositionVisual.ScaleXProperty, -1, 1, TimeSpan.FromSeconds(1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, double.NaN, TimeSpan.FromSeconds(1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, 1, TimeSpan.Zero));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, 1, TimeSpan.FromTicks(1), iterationCount: int.MaxValue, autoReverse: true));
        using var compositor = new MxuiCompositor(); Assert.IsFalse(compositor.Capabilities.IndependentAnimations);
    }
    [TestMethod]
    public void VisualOwnershipRejectsCrossSessionCyclesAndDoubleParent()
    {
        using var a = new MxuiCompositor(1); using var b = new MxuiCompositor(1);
        var parent = a.CreateContainerVisual(); var child = a.CreateContainerVisual();
        a.Root.Children.Add(parent); parent.Children.Add(child);
        Assert.ThrowsExactly<InvalidOperationException>(() => child.Children.Add(parent));
        Assert.ThrowsExactly<InvalidOperationException>(() => a.Root.Children.Add(child));
        Assert.ThrowsExactly<InvalidOperationException>(() => parent.Children.Add(b.CreateContainerVisual()));
        parent.Children.Remove(child); a.Root.Children.Add(child); Assert.AreSame(a.Root, child.Parent);
    }
    [TestMethod]
    public void CommitIsImmutableAndBatchCannotPublishHalfATree()
    {
        using var compositor = new MxuiCompositor(17);
        var visual = compositor.CreateContainerVisual(); compositor.Root.Children.Add(visual);
        var first = compositor.Commit();
        using (compositor.BeginUpdate())
        { visual.OffsetX = 12; Assert.ThrowsExactly<InvalidOperationException>(() => compositor.Commit()); }
        var second = compositor.Commit();
        Assert.AreEqual(0d, first.Visuals[1].Transform.OffsetX); Assert.AreEqual(12d, second.Visuals[1].Transform.OffsetX);
        Assert.AreEqual(17L, second.Generation); Assert.IsTrue(second.Version > first.Version);
    }
    [TestMethod]
    public void RetargetUsesCurrentValueButCancelRestoresOriginalBase()
    {
        using var compositor = new MxuiCompositor(); var visual = compositor.CreateContainerVisual();
        using var timeline = compositor.CreateDoubleKeyFrameAnimation(); timeline.Duration = TimeSpan.FromSeconds(1);
        timeline.InsertKeyFrame(1, 100); using var first = visual.StartAnimation(CompositionVisual.OffsetXProperty, timeline);
        compositor.Tick(TimeSpan.FromMilliseconds(500)); Assert.AreEqual(50d, visual.OffsetX, 0.001);
        timeline.InsertKeyFrame(1, 200); using var next = visual.StartAnimation(CompositionVisual.OffsetXProperty, timeline);
        Assert.IsTrue(first.IsCanceled); Assert.AreEqual(50d, visual.OffsetX, 0.001);
        compositor.Tick(TimeSpan.FromMilliseconds(500)); Assert.AreEqual(125d, visual.OffsetX, 0.001);
        next.Dispose(); Assert.AreEqual(0d, visual.OffsetX); Assert.IsFalse(compositor.HasActiveAnimations);
    }
    [TestMethod]
    public void PausedAndHeldAnimationsDoNotRequireIdleFrames()
    {
        using var compositor = new MxuiCompositor(); var visual = compositor.CreateContainerVisual();
        using var timeline = compositor.CreateDoubleKeyFrameAnimation(); timeline.Duration = TimeSpan.FromSeconds(1); timeline.HoldFinalValue = true;
        timeline.InsertKeyFrame(1, 0.5); using var handle = visual.StartAnimation(CompositionVisual.OpacityProperty, timeline);
        compositor.IsPaused = true; compositor.Tick(TimeSpan.FromSeconds(4)); Assert.AreEqual(1d, visual.Opacity); Assert.IsFalse(compositor.HasActiveAnimations);
        compositor.IsPaused = false; compositor.Tick(TimeSpan.FromSeconds(1)); Assert.AreEqual(0.5, visual.Opacity); Assert.IsTrue(handle.IsCompleted);
        Assert.IsFalse(compositor.HasActiveAnimations); handle.Dispose(); Assert.AreEqual(1d, visual.Opacity);
    }
    [TestMethod]
    public void ScaleTimelineRejectsSingularIntermediateValues()
    {
        using var compositor = new MxuiCompositor(); var visual = compositor.CreateContainerVisual();
        using var timeline = compositor.CreateDoubleKeyFrameAnimation(); timeline.InsertKeyFrame(1, -1);
        Assert.ThrowsExactly<ArgumentException>(() => visual.StartAnimation(CompositionVisual.ScaleXProperty, timeline));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => visual.ScaleX = 0);
    }
    [TestMethod]
    public void PresentationUsesSameTransformForInputAndSemanticBounds()
    {
        using var scene = new DrawingScene(null); using var button = new DrawingButton { Width = 80, Height = 40 };
        scene.Children.Add(button); scene.Arrange(new Rect(0, 0, 300, 200)); scene.OnLoaded();
        button.Arrange(new Rect(0, 0, 80, 40));
        var renderer = scene.CreateRenderer(); renderer.Attach(new Surface()); renderer.Resize(new(new Size(300, 200), 300, 200, 1, 1));
        try
        {
            var visual = DrawingComposition.GetElementVisual(button); visual.OffsetX = 100;
            Assert.AreEqual(0d, button.RenderTransform.OffsetX); Assert.AreEqual(80d, button.Width);
            Assert.AreSame(button, scene.HitTest(new Point(110, 10))); Assert.IsNull(scene.HitTest(new Point(10, 10)));
            Assert.AreEqual(100d, DrawingSemanticTree.GetBounds(scene, button)!.Value.X);
        }
        finally { renderer.Detach(); }
        Assert.IsNull(DrawingComposition.TryGetElementVisual(button));
    }
    [TestMethod]
    public void PresentationClipSharesOneGeometryAcrossHitTestingAndSemanticBounds()
    {
        using var scene = new DrawingScene(null);
        using var parent = new DrawingPanel { Width = 120, Height = 80 };
        using var button = new DrawingButton { Width = 80, Height = 40 };
        parent.Children.Add(button); scene.Children.Add(parent); scene.Arrange(new Rect(0, 0, 300, 200)); scene.OnLoaded();
        var renderer = scene.CreateRenderer(); renderer.Attach(new Surface()); renderer.Resize(new(new Size(300, 200), 300, 200, 1, 1));
        try
        {
            parent.Arrange(new Rect(0, 0, 120, 80)); button.Arrange(new Rect(0, 0, 80, 40));
            var visual = DrawingComposition.GetElementVisual(parent); visual.OffsetX = 100; visual.Clip = new Rect(0, 0, 40, 30);
            Assert.AreSame(button, scene.HitTest(new Point(110, 10)));
            Assert.IsNull(scene.HitTest(new Point(150, 10)));
            Assert.AreEqual(new Rect(100, 0, 40, 30), DrawingSemanticTree.GetBounds(scene, button));
            Assert.IsTrue(DrawingVisualGeometry.ContainsPoint(scene, button, new Point(110, 10)));
            Assert.IsFalse(DrawingVisualGeometry.ContainsPoint(scene, button, new Point(150, 10)));
            var first = scene.Compositor!.Commit(); visual.Clip = Rect.Zero;
            Assert.AreEqual(new Rect(0, 0, 40, 30), first.Visuals.Single(item => item.Id == visual.Id).Clip);
            Assert.IsNull(scene.HitTest(new Point(110, 10)));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => visual.Clip = new Rect(double.NaN, 0, 1, 1));
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void GpuReadWriteLeaseIsNonblockingAndDisposeWaitsForReader()
    {
        var released = 0; var resource = new object();
        var descriptor = new GpuSurfaceDescriptor(GpuBackend.Direct3D, Guid.NewGuid(), 3, 32, 32);
        using var surface = new GpuSurfaceLease<object>(descriptor, resource, _ => released++, () => true, new OrderedGpuQueueSynchronization());
        Assert.IsFalse(surface.TryAcquireRead(out _)); Assert.IsTrue(surface.TryBeginWrite(out var writer));
        Assert.IsFalse(surface.TryAcquireRead(out _)); writer!.Publish(); writer.Dispose();
        Assert.IsTrue(surface.TryAcquireRead(out var reader)); Assert.AreSame(resource, reader!.GetResource<object>());
        Assert.IsFalse(surface.TryBeginWrite(out _)); surface.Dispose(); Assert.AreEqual(0, released);
        Assert.ThrowsExactly<ObjectDisposedException>(() => reader.GetResource<object>());
        reader.Dispose(); Assert.AreEqual(1, released);
    }
    [TestMethod]
    public void AbortedGpuWriterCannotExposePreviousPixels()
    {
        var current = true; var descriptor = new GpuSurfaceDescriptor(GpuBackend.Direct3D, Guid.NewGuid(), 2, 10, 10);
        using var surface = new GpuSurfaceLease<object>(descriptor, new(), _ => { }, () => current, new OrderedGpuQueueSynchronization());
        surface.TryBeginWrite(out var writing); writing!.Publish(); writing.Dispose(); Assert.AreEqual(1L, surface.FrameVersion);
        surface.TryBeginWrite(out writing); writing!.Dispose(); Assert.AreEqual(0L, surface.FrameVersion); Assert.IsFalse(surface.TryAcquireRead(out _));
        surface.TryBeginWrite(out writing); writing!.Publish(); writing.Dispose(); Assert.AreEqual(2L, surface.FrameVersion, "An aborted overwrite must not recycle a published version used by import caches.");
        current = false; Assert.IsFalse(surface.IsValid); Assert.IsFalse(surface.TryBeginWrite(out _));
    }
    private sealed class Surface : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(300, 200), 300, 200, 1, 1);
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => this as TFeature;
        public IDrawingSession BeginDraw() => throw new NotSupportedException("This coordinate contract does not render.");
    }
}
