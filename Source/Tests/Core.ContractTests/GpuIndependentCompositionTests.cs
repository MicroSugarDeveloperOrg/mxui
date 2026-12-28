using System.Collections.Concurrent;
using System.Diagnostics;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.IndependentGpu;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class GpuIndependentCompositionTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void X11OnlyTransientCoverageLossAllowsImmediateRetry(bool overlay)
    {
        using var host = new Host();
        using var feature = Create(host, new Presenter(), new ConcurrentQueue<Action>());
        feature.RequiresBackdrop = true;
        Wait(() => feature.IsReady);
        using var layer = feature.CreateLayer(new Rect(0, 0, 8, 8), _ => { });
        if (overlay) feature.RejectBackdrop("Visible overlay");
        else
        {
            var pixels = Enumerable.Repeat(byte.MaxValue, host.Info.PixelWidth * host.Info.PixelHeight * 4).ToArray();
            pixels[^1] = 254;
            feature.CommitBackdrop(pixels);
        }
        Assert.IsInstanceOfType<NotSupportedException>(feature.RenderError);
        Assert.AreEqual(overlay, feature.CoverageLost);
    }

    [TestMethod]
    public void InterleavedRootsBecomeVisibleAndStartOneClockInTheSameMailboxRevision()
    {
        using var host = new Host(); var gpu = new Presenter(); var callbacks = new ConcurrentQueue<Action>();
        using var feature = Create(host, gpu, callbacks); Wait(() => feature.IsReady);
        using var a = feature.CreateLayer(new Rect(0, 0, 20, 20), _ => { });
        using var b = feature.CreateLayer(new Rect(5, 5, 10, 10), _ => { });
        a.SetValue(CompositionVisual.OpacityProperty, 0); b.SetValue(CompositionVisual.OpacityProperty, 0);
        feature.SetTree(new(new[] { new IndependentCompositionTreeNode(a), new IndependentCompositionTreeNode(b) }));
        Wait(() => gpu.TreeFrames.Length == 2); while (gpu.TreeHistory.TryDequeue(out _)) { }
        using var animation = feature.StartAnimationGroup(a, new(new[] { new IndependentDoubleAnimation(CompositionVisual.OpacityProperty, 1, .2, TimeSpan.FromMilliseconds(80), holdFinalValue: true) },
            new[] { new IndependentCompositionBaseline(CompositionVisual.OpacityProperty, 1) }),
            new[] { new IndependentCompositionInitialValue(a, CompositionVisual.OpacityProperty, 1), new IndependentCompositionInitialValue(b, CompositionVisual.OpacityProperty, .6) });
        Wait(() => gpu.Last.Opacity == .2);
        foreach (var frame in gpu.TreeHistory.Where(frame => frame[0].Opacity > 0)) Assert.AreEqual(.6, frame[1].Opacity);
    }

    [TestMethod]
    public void OpacitySpringClampsOnlyDisplayAndRetainsPhysicalMomentum()
    {
        var request = new IndependentSpringAnimation(CompositionVisual.OpacityProperty, 0, 1,
            new MicroSugar.Mxui.Animations.SpringParameters(3, .1, maximumDuration: TimeSpan.FromSeconds(1)), 0, TimeSpan.FromMilliseconds(30));
        Assert.AreEqual(0d, request.DisplayValue(TimeSpan.Zero));
        var elapsed = TimeSpan.FromMilliseconds(200); var sample = request.Sample(elapsed);
        Assert.IsTrue(sample.Position > 1); Assert.AreEqual(1d, request.DisplayValue(elapsed));
        var next = new IndependentSpringAnimation(request.Property, sample.Position, .3, request.Parameters, sample.Velocity);
        Assert.AreEqual(sample.Velocity, next.Sample(TimeSpan.Zero).Velocity, 1e-12);
        Assert.AreEqual(sample.Position, next.Sample(TimeSpan.Zero).Position, 1e-12);
        Assert.AreEqual(1d, next.DisplayValue(TimeSpan.Zero));
    }
    [TestMethod]
    public void ViewportBudgetOnUnfoldedPhoneLeavesRoomForTheNextUpload()
    {
        using var host = new Host();
        host.Resize(new RenderSurfaceInfo(new Size(2208 / 2.625, 1682 / 2.625), 2208, 1682, 2.625, 1));
        using var feature = Create(host, new Presenter(), new ConcurrentQueue<Action>());
        Wait(() => feature.IsReady);
        var budget = (IIndependentScrollBudget)feature;
        // Pixel Fold: 683 physical pixels wide and 1,501,500 bytes of clip and bars.
        var window = IndependentScrollWindow.Plan(new(0, 80), new(0, 4000), new(260, 200),
            new(260, 9600), 8, true, 2.625, 2.625, 3003000, 64L << 20, budget);
        Assert.IsTrue(window.Height > 400 && window.Height < 750);
        var rows = (long)Math.Ceiling(window.Height * 2.625);
        Assert.IsTrue(budget.FitsWindow(683 * rows * 4, 1501500, false));
        Assert.IsFalse(budget.FitsWindow(683 * (rows + 1) * 4, 1501500, false));
    }

    [TestMethod]
    public void ViewportBudgetResizesThePixelsAndWindowTogether()
    {
        using var host = new Host(); var gpu = new Presenter(); var callbacks = new ConcurrentQueue<Action>();
        var fail = false;
        using var feature = Create(host, gpu, callbacks, () => { if (fail) throw new FormatException(); });
        Wait(() => feature.IsReady);
        using var layer = feature.CreateLayer(new Rect(0, 0, 80, 180), _ => { });
        using var motion = feature.StartScroll(layer, new(default, new(0, 5000), new(0, 10000), new(0, 0, 80, 180), new(80, 80)));
        IndependentScrollPresentation shown = default;
        Wait(() => motion.TryGetPresentation(out shown) && shown.Sample.NeedsContent);
        var next = new IndependentScrollAnimation(shown.Sample.Offset, shown.Sample.Velocity, new(0, 10000), new(0, 80, 80, 160), new(80, 80));
        fail = true;
        Assert.ThrowsExactly<FormatException>(() => motion.UpdateWindow(next, _ => { }));
        Assert.AreEqual(180d, layer.Bounds.Height);
        fail = false;
        motion.UpdateWindow(next, _ => { });
        Wait(() => motion.TryGetPresentation(out shown) && shown.WindowVersion == 2);
        Assert.AreEqual(next.Window, shown.Window);
        Assert.AreEqual(160d, layer.Bounds.Height);
    }

    [TestMethod]
    public void ScrollingStopsAtPreparedBoundaryAndAtomicallyResumesOnlyAfterContentCommit()
    {
        using var host = new Host(); var gpu = new Presenter(); var callbacks = new ConcurrentQueue<Action>(); var fail = false;
        using var feature = Create(host, gpu, callbacks, () => { if (fail) throw new FormatException("next viewport"); }); Wait(() => feature.IsReady);
        using var layer = feature.CreateLayer(new Rect(0, 0, 80, 180), _ => { });
        using var motion = feature.StartScroll(layer, new(default, new(0, 5000), new(0, 10000), new(0, 0, 80, 180), new(80, 80)));
        IndependentScrollPresentation shown = default;
        Wait(() => motion.TryGetPresentation(out shown) && shown.Sample.NeedsContent);
        Assert.AreEqual(100d, shown.Sample.Offset.Y, 1e-8); var stopped = shown; var frames = gpu.Count;
        Thread.Sleep(60); Assert.IsTrue(motion.TryGetPresentation(out shown)); Assert.AreEqual(stopped.Frame, shown.Frame);
        var next = new IndependentScrollAnimation(shown.Sample.Offset, shown.Sample.Velocity, new(0, 10000), new(0, 80, 80, 180), new(80, 80));
        fail = true; Assert.ThrowsExactly<FormatException>(() => motion.UpdateWindow(next, _ => { }));
        Assert.IsTrue(motion.TryGetPresentation(out shown)); Assert.AreEqual(stopped.WindowVersion, shown.WindowVersion); Assert.AreEqual(frames, gpu.Count);
        fail = false; motion.UpdateWindow(next, _ => { });
        Wait(() => motion.TryGetPresentation(out shown) && shown.WindowVersion == 2);
        Assert.AreEqual(next.Window, shown.Window); Assert.IsTrue(shown.Sample.Offset.Y >= stopped.Sample.Offset.Y);
        Assert.AreEqual(0, host.FrameRequests);
    }

    [TestMethod]
    public void ScrollFinalBoundaryRetriesSubmissionAndNeverPublishesDroppedInputGeometry()
    {
        using var host = new Host(); var gpu = new Presenter { DropFrames = true }; var callbacks = new ConcurrentQueue<Action>();
        using var feature = Create(host, gpu, callbacks); Wait(() => feature.IsReady);
        using var layer = feature.CreateLayer(new Rect(0, 0, 80, 180), _ => { });
        using var motion = feature.StartScroll(layer, new(default, new(0, 5000), new(0, 10000), new(0, 0, 80, 180), new(80, 80)));
        Wait(() => gpu.Count >= 3); Assert.IsFalse(motion.TryGetPresentation(out _));
        gpu.DropFrames = false;
        Wait(() => motion.TryGetPresentation(out var shown) && shown.Sample.NeedsContent);
        Assert.AreEqual(0, host.FrameRequests);
    }
    [TestMethod]
    public void PresentationObservationCoalescesSuccessfulSubmissionsWithoutSceneFrames()
    {
        using var host = new Host(); var gpu = new Presenter(); var callbacks = new ConcurrentQueue<Action>();
        using var feature = Create(host, gpu, callbacks); Wait(() => feature.IsReady); Drain(callbacks);
        var notifications = 0; using var observer = feature.ObservePresentation(() => notifications++);
        using var layer = feature.CreateLayer(new Rect(0, 0, 4, 4), _ => { });
        Wait(() => feature.PresentedFrames > 0); Wait(() => callbacks.Count > 0);
        for (var i = 1; i <= 4; i++) layer.SetValue(CompositionVisual.OffsetXProperty, i);
        var presentation = (IIndependentCompositionPresentationLayer)layer;
        Wait(() => presentation.TryGetPresentation(out var shown) && shown.Transform.TransformPoint(Point.Zero).X == 4);
        var submitted = feature.PresentedFrames;
        gpu.DropFrames = true;
        layer.SetValue(CompositionVisual.OffsetXProperty, 8);
        // The same worker must finish publishing the previous frame before it
        // can attempt this frame. Observe the retry before draining the UI queue.
        Wait(() => gpu.Last.OffsetX == 8);
        var rejectedAttempt = gpu.Count;
        Wait(() => gpu.Count >= rejectedAttempt + 2);
        Assert.AreEqual(submitted, feature.PresentedFrames);
        Assert.AreEqual(1, callbacks.Count);
        Drain(callbacks); Assert.AreEqual(1, notifications);
        observer.Dispose(); gpu.DropFrames = false; layer.SetValue(CompositionVisual.OffsetXProperty, 9);
        Wait(() => gpu.Last.OffsetX == 9); Drain(callbacks); Assert.AreEqual(1, notifications);
        Assert.AreEqual(0, host.FrameRequests);
    }
    [TestMethod]
    public void InputGeometryTracksOnlySubmittedFramesAndNeverARejectedPresentation()
    {
        using var host = new Host(); var gpu = new Presenter(); var callbacks = new ConcurrentQueue<Action>();
        using var feature = Create(host, gpu, callbacks); Wait(() => feature.IsReady);
        using var layer = feature.CreateLayer(new Rect(3, 5, 4, 4), _ => { });
        var source = (IIndependentCompositionPresentationLayer)layer;
        IndependentCompositionPresentation state = default;
        Wait(() => source.TryGetPresentation(out state)); var first = state;
        Assert.AreEqual(new Point(3, 5), first.Transform.TransformPoint(new Point(0, 0)));
        gpu.DropFrames = true; var count = gpu.Count; layer.SetValue(CompositionVisual.OffsetXProperty, 20); Wait(() => gpu.Count > count);
        Assert.IsTrue(source.TryGetPresentation(out state)); Assert.AreEqual(first.Frame, state.Frame);
        Assert.AreEqual(first.Transform, state.Transform, "Unsubmitted geometry must not move hit testing ahead of the displayed frame.");
        gpu.DropFrames = false; layer.SetValue(CompositionVisual.OffsetXProperty, 30);
        Wait(() => source.TryGetPresentation(out state) && state.Frame > first.Frame);
        Assert.AreEqual(new Point(33, 5), state.Transform.TransformPoint(new Point(0, 0)));
        layer.Dispose(); Assert.ThrowsExactly<ObjectDisposedException>(() => source.TryGetPresentation(out _));
        Assert.AreEqual(0, host.FrameRequests);
    }
    [TestMethod]
    public void PhysicalSpringRetargetsOnWorkerWithoutUiFramesAndKeepsPauseAndBaseline()
    {
        using var host = new Host(); var gpu = new Presenter(); var callbacks = new ConcurrentQueue<Action>();
        using var feature = Create(host, gpu, callbacks); Wait(() => feature.IsReady);
        using var layer = feature.CreateLayer(new Rect(0, 0, 4, 4), _ => { });
        layer.SetValue(CompositionVisual.OffsetXProperty, 7);
        using var motion = feature.StartSpring(layer, new(CompositionVisual.OffsetXProperty, 0, 100,
            new MicroSugar.Mxui.Animations.SpringParameters(2, .5, maximumDuration: TimeSpan.FromMilliseconds(350)), 600));
        // The baseline (7) is not evidence that the spring has started: wait for a
        // sampled spring frame above it. After Pause the worker may still present
        // one frame from the unpaused snapshot it was already drawing, so wait for
        // the paused position itself (fixed once paused) rather than the next frame.
        Wait(() => gpu.Last.OffsetX > 20); motion.Pause(); Assert.IsTrue(motion.IsPaused);
        var paused = ((IIndependentSpringStateAnimation)motion).CurrentState.Position;
        Wait(() => Math.Abs(gpu.Last.OffsetX - paused) < 1e-5);
        var count = gpu.Count; motion.Retarget(-10); Assert.IsTrue(motion.IsPaused);
        Assert.AreEqual(paused, ((IIndependentSpringStateAnimation)motion).CurrentState.Position, 1e-5);
        Wait(() => gpu.Count > count);
        Assert.AreEqual(paused, gpu.Last.OffsetX, 1e-5, "Retarget must not jump or resume a paused curve.");
        motion.Resume();
        Wait(() => gpu.History.Any(frame => frame.OffsetX > paused + .05));
        Wait(() => Math.Abs(gpu.Last.OffsetX + 10) < 1e-8);
        Assert.IsFalse(motion.IsCompleted, "Completion callbacks have deliberately not been dispatched on UI.");
        Assert.AreEqual(0, host.FrameRequests); Assert.AreNotEqual(Environment.CurrentManagedThreadId, gpu.ThreadId);
        while (callbacks.TryDequeue(out var callback)) callback();
        Assert.IsTrue(motion.IsCompleted);
        motion.Dispose(); Wait(() => Math.Abs(gpu.Last.OffsetX - 7) < 1e-8);
        Assert.ThrowsExactly<ObjectDisposedException>(() => motion.Retarget(20));
    }
    [TestMethod]
    public void SpringRequestRejectsInvalidDomainsAndSamplesPhysicalVelocity()
    {
        var parameters = new MicroSugar.Mxui.Animations.SpringParameters(3, .6, maximumDuration: TimeSpan.FromSeconds(1));
        var request = new IndependentSpringAnimation(CompositionVisual.OffsetYProperty, 2, 80, parameters, 40);
        var first = request.Sample(TimeSpan.Zero); Assert.AreEqual(2, first.Position); Assert.AreEqual(40, first.Velocity);
        var state = request.Sample(TimeSpan.FromMilliseconds(123));
        var continued = new IndependentSpringAnimation(request.Property, state.Position, -20, parameters, state.Velocity);
        Assert.AreEqual(state.Position, continued.Sample(TimeSpan.Zero).Position, 1e-9);
        Assert.AreEqual(state.Velocity, continued.Sample(TimeSpan.Zero).Velocity, 1e-9);
        Assert.AreEqual(-20, continued.Sample(TimeSpan.MaxValue).Position);
        Assert.ThrowsExactly<NotSupportedException>(() => new IndependentSpringAnimation(CompositionVisual.ScaleXProperty, 0, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new IndependentSpringAnimation(request.Property, 0, 1, velocity: double.NaN));
    }
    [TestMethod]
    public void TreePublicationPreservesOrderClipsPlaybackAndRetiresDescendants()
    {
        using var host = new Host(); var gpu = new Presenter(); var callbacks = new ConcurrentQueue<Action>();
        using var feature = Create(host, gpu, callbacks); Wait(() => feature.IsReady);
        Assert.IsTrue(feature.NativeLayers.TryReserveTree(out var reservation, out _));
        using var lease = reservation!;
        var root = lease.Publish(() => feature.CreateLayer(new Rect(3, 5, 20, 20), _ => { }));
        var child = lease.Publish(() => feature.CreateLayer(new Rect(7, 9, 5, 5), _ => { }));
        var sibling = lease.Publish(() => feature.CreateLayer(new Rect(11, 13, 4, 4), _ => { }));
        var clip = new Rect(1, 2, 12, 14);
        feature.SetTree(new(new[] { new IndependentCompositionTreeNode(root, clip: clip),
            new IndependentCompositionTreeNode(sibling, root), new IndependentCompositionTreeNode(child, root) }));
        Wait(() => gpu.TreeFrames is { Length: 3 } tree && tree[0].Clip == clip);
        var frames = gpu.TreeFrames;
        Assert.AreEqual(frames[0].Id, frames[1].ParentId); Assert.AreEqual(frames[0].Id, frames[2].ParentId);
        Assert.AreEqual(sibling.Bounds, frames[1].Bounds); Assert.AreEqual(child.Bounds, frames[2].Bounds);
        using var group = ((IIndependentCompositionGroupLayer)root).StartAnimationGroup(Group(paused: true));
        ((IIndependentCompositionMutableContentLayer)child).UpdateContent(_ => { });
        feature.SetTree(new(new[] { new IndependentCompositionTreeNode(root),
            new IndependentCompositionTreeNode(child, root), new IndependentCompositionTreeNode(sibling, root) }));
        Wait(() => gpu.TreeFrames is { Length: 3 } tree && tree[1].Bounds == child.Bounds && tree[0].Clip is null);
        Assert.IsTrue(group.IsPaused); Assert.IsFalse(group.IsCanceled);
        Assert.ThrowsExactly<ArgumentException>(() => feature.SetTree(new(new[] { new IndependentCompositionTreeNode(root) })));
        Assert.ThrowsExactly<ArgumentException>(() => new IndependentCompositionTree(new[] { new IndependentCompositionTreeNode(child, root) }));
        Assert.ThrowsExactly<ArgumentException>(() => new IndependentCompositionTree(new[] { new IndependentCompositionTreeNode(root, root) }));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new IndependentCompositionTreeNode(root, clip: new Rect(0, 0, double.MaxValue, 1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new IndependentCompositionTreeNode(root, clip: new Rect(double.NaN, 0, 1, 1)));
        root.Dispose();
        Assert.IsTrue(child.IsDisposed); Assert.IsTrue(sibling.IsDisposed); Assert.AreEqual(0, feature.NativeLayers.ActiveLayerCount);
        Assert.AreEqual(0, host.FrameRequests);
    }

    [TestMethod]
    public void ContentBatchPublishesOnlyCompleteDensitiesAndPreservesPausedGroup()
    {
        using var host = new Host(); var gpu = new Presenter(); var callbacks = new ConcurrentQueue<Action>();
        var batchPaints = 0; var failSecond = false;
        using var feature = Create(host, gpu, callbacks, () => { if (failSecond && ++batchPaints == 2) throw new FormatException("second painter"); });
        Wait(() => feature.IsReady);
        using var a = feature.CreateLayer(new Rect(0, 0, 10, 10), _ => { });
        using var b = feature.CreateLayer(new Rect(12, 0, 5, 5), _ => { });
        feature.SetTree(new(new[] { new IndependentCompositionTreeNode(a), new IndependentCompositionTreeNode(b, a) }));
        using var group = ((IIndependentCompositionGroupLayer)a).StartAnimationGroup(Group(paused: true));
        Wait(() => gpu.WidthFrames.Any(frame => frame.SequenceEqual(new[] { 10, 5 })));
        var updates = new[] { new IndependentCompositionContentUpdate(a, _ => { }, new(2, 2)), new IndependentCompositionContentUpdate(b, _ => { }, new(2, 2)) };
        failSecond = true;
        Assert.ThrowsExactly<FormatException>(() => feature.UpdateContents(updates));
        Assert.AreEqual(new Point(1, 1), ((IIndependentCompositionRasterizationLayer)a).RasterScale);
        Assert.AreEqual(new Point(1, 1), ((IIndependentCompositionRasterizationLayer)b).RasterScale);
        failSecond = false; feature.UpdateContents(updates);
        Wait(() => gpu.WidthFrames.Any(frame => frame.SequenceEqual(new[] { 20, 10 })));
        Assert.IsFalse(gpu.WidthFrames.Any(frame => frame.SequenceEqual(new[] { 20, 5 }) || frame.SequenceEqual(new[] { 10, 10 })), "No submitted frame may mix old and new densities.");
        Assert.IsTrue(group.IsPaused); Assert.IsFalse(group.IsCanceled); Assert.AreEqual(0, host.FrameRequests);
        Assert.ThrowsExactly<ArgumentException>(() => feature.UpdateContents(new[] { updates[0], updates[0] }));
    }
    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void ContentBatchReservesAndLocksAllParticipantsBeforePainting(bool exceedBudget)
    {
        using var host = new Host(); var gpu = new Presenter(); var callbacks = new ConcurrentQueue<Action>(); Action? paint = null;
        using var feature = Create(host, gpu, callbacks, () => paint?.Invoke()); Wait(() => feature.IsReady);
        using var a = feature.CreateLayer(new Rect(0, 0, 10, 10), _ => { });
        using var b = feature.CreateLayer(new Rect(0, 0, 1000, 1000), _ => { });
        var paints = 0;
        paint = () => { paints++; if (!exceedBudget) ((IIndependentCompositionMutableContentLayer)b).UpdateContent(_ => { }); };
        var updates = new[] { new IndependentCompositionContentUpdate(a, _ => { }, new(2, 2)), new IndependentCompositionContentUpdate(b, _ => { }, new(exceedBudget ? 4 : 1, exceedBudget ? 4 : 1)) };
        Assert.ThrowsExactly<InvalidOperationException>(() => feature.UpdateContents(updates));
        Assert.AreEqual(exceedBudget ? 0 : 1, paints);
        Assert.AreEqual(new Point(1, 1), ((IIndependentCompositionRasterizationLayer)a).RasterScale);
        paint = null; feature.UpdateContents(new[] { new IndependentCompositionContentUpdate(a, _ => { }), new IndependentCompositionContentUpdate(b, _ => { }) });
        Assert.IsFalse(a.IsDisposed || b.IsDisposed); Assert.AreEqual(0, host.FrameRequests);
    }

    [TestMethod]
    public void TreeLeaseOwnsEveryPublishedLayerAndRejectsForeignHost()
    {
        using var host = new Host(); var gpu = new Presenter(); var callbacks = new ConcurrentQueue<Action>();
        using var feature = Create(host, gpu, callbacks); Wait(() => feature.IsReady);
        Assert.IsTrue(feature.NativeLayers.TryReserveTree(out var reservation, out _));
        var a = reservation!.Publish(() => feature.CreateLayer(new Rect(0, 0, 3, 3), _ => { }));
        var b = reservation.Publish(() => feature.CreateLayer(new Rect(0, 0, 3, 3), _ => { }));
        using var otherHost = new Host(); var otherGpu = new Presenter();
        using var other = Create(otherHost, otherGpu, callbacks); Wait(() => other.IsReady);
        using var foreign = other.CreateLayer(new Rect(0, 0, 3, 3), _ => { });
        Assert.ThrowsExactly<ArgumentException>(() => feature.SetTree(new(new[] { new IndependentCompositionTreeNode(a), new IndependentCompositionTreeNode(foreign) })));
        reservation.Dispose(); Assert.IsTrue(a.IsDisposed); Assert.IsTrue(b.IsDisposed);
        Assert.AreEqual(0, feature.NativeLayers.ActiveLayerCount);
        Assert.IsTrue(feature.NativeLayers.TryReserveTree(out var replacement, out _)); replacement!.Dispose();
    }
    [TestMethod]
    public void ContentReplacementKeepsPausedTimelineAndRollsBackPaintFailure()
    {
        using var host = new Host(); var gpu = new Presenter(); var callbacks = new ConcurrentQueue<Action>();
        var fail = false;
        using var feature = Create(host, gpu, callbacks, () => { if (fail) throw new InvalidOperationException("paint failed"); });
        using var layer = feature.CreateLayer(new Rect(0, 0, 10, 10), _ => { });
        var mutable = layer as IIndependentCompositionMutableContentLayer;
        Assert.IsNotNull(mutable, "Registry must preserve the actual optional layer capability.");
        using var group = ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(Group(paused: true));
        Wait(() => gpu.Uploads == 1 && gpu.Count > 0);
        var uploads = gpu.Uploads; var frames = gpu.Count;
        mutable.UpdateContent(_ => { }); Wait(() => gpu.Uploads == uploads + 1 && gpu.Count > frames);
        Assert.IsTrue(group.IsPaused); Assert.IsFalse(group.IsCanceled); Assert.AreEqual(0d, gpu.Last.OffsetX);
        fail = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => mutable.UpdateContent(_ => { }));
        Assert.AreEqual(uploads + 1, gpu.Uploads); Assert.IsTrue(group.IsPaused); Assert.IsFalse(group.IsCanceled);
        fail = false; group.Resume();
        Wait(() => gpu.Last.OffsetX == 40); Drain(callbacks);
        Assert.IsTrue(group.IsCompleted); Assert.AreEqual(0, host.FrameRequests);
        mutable.UpdateContent(_ => { }); Wait(() => gpu.Uploads == uploads + 2);
        Assert.AreEqual(40d, gpu.Last.OffsetX, "Held endpoint must survive a content update.");
    }
    [TestMethod]
    public void RefreshPacedSwapHasNoAdditionalSixtyHertzCeiling()
    {
        Assert.AreEqual(0, GpuIndependentCompositionFeature.FrameWait(true, true, 1000d / 120));
        Assert.AreEqual(0, GpuIndependentCompositionFeature.FrameWait(true, true, 1000d / 144));
        Assert.AreEqual(1, GpuIndependentCompositionFeature.FrameWait(true, true, 0));
        Assert.AreEqual(17, GpuIndependentCompositionFeature.FrameWait(true, false, 0));
        Assert.AreEqual(Timeout.Infinite, GpuIndependentCompositionFeature.FrameWait(false, true, 0));
    }
    private static IndependentCompositionAnimationGroup Group(bool paused = false, bool mixedDurations = false, CompositionEasing easing = CompositionEasing.Linear)
        => new(new[] {
            new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, 40, TimeSpan.FromMilliseconds(260), easing, holdFinalValue: true),
            new IndependentDoubleAnimation(CompositionVisual.OffsetYProperty, 0, 80, TimeSpan.FromMilliseconds(260), easing, holdFinalValue: true),
            new IndependentDoubleAnimation(CompositionVisual.OpacityProperty, 1, .5, TimeSpan.FromMilliseconds(mixedDurations ? 70 : 260), easing, holdFinalValue: true) },
            new[] { new IndependentCompositionBaseline(CompositionVisual.OffsetXProperty, 7),
                new IndependentCompositionBaseline(CompositionVisual.OffsetYProperty, 14), new IndependentCompositionBaseline(CompositionVisual.OpacityProperty, .8) }, paused);

    [TestMethod]
    [DataRow(CompositionEasing.Linear)] [DataRow(CompositionEasing.EaseIn)] [DataRow(CompositionEasing.EaseOut)] [DataRow(CompositionEasing.EaseInOut)]
    public void WholeGroupSharesOnePhaseAndNeverPublishesPartialAxesOrOpacity(CompositionEasing easing)
    {
        using var host = new Host(); var gpu = new Presenter(); var callbacks = new ConcurrentQueue<Action>();
        using var feature = Create(host, gpu, callbacks); Wait(() => feature.IsReady);
        Assert.AreEqual(IndependentCompositionGroupGuarantees.ExactProjection, feature.GroupGuarantees); // Timing + coordinates + projection; no translated-pixel equivalence.
        Assert.AreEqual(IndependentCompositionRoute.Shared, IndependentCompositionSelection.SelectExactTranslationGroup(feature, null, Group().Animations).Route,
            "Timing support must not implicitly certify raster equivalence.");
        using var layer = feature.CreateLayer(new Rect(13, 17, 10, 10), _ => { });
        using var group = ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(Group(easing: easing));
        Wait(() => gpu.Last.OffsetX == 40); Drain(callbacks); Assert.IsTrue(group.IsCompleted);
        var frames = gpu.History.ToArray().Where(frame => frame.OffsetX > 0).ToArray(); Assert.IsTrue(frames.Length > 1);
        foreach (var frame in frames)
        {
            Assert.AreEqual(2 * frame.OffsetX, frame.OffsetY, 1e-12);
            Assert.AreEqual(1 - frame.OffsetX / 80, frame.Opacity, 1e-12);
            Assert.AreEqual(new Rect(13, 17, 10, 10), frame.Bounds);
        }
        group.Dispose(); Wait(() => gpu.Last.OffsetX == 7);
        Assert.AreEqual(14d, gpu.Last.OffsetY); Assert.AreEqual(.8, gpu.Last.Opacity);
        Assert.AreEqual(1, gpu.Uploads); Assert.AreEqual(0, host.FrameRequests);
    }

    [TestMethod]
    public void CompletedNoFillMemberRestoresBaselineWithoutWaitingForUiWhileOtherAxesRun()
    {
        using var host = new Host(); var gpu = new Presenter(); var callbacks = new ConcurrentQueue<Action>();
        using var feature = Create(host, gpu, callbacks); using var layer = feature.CreateLayer(new Rect(0, 0, 8, 8), _ => { });
        var original = Group(mixedDurations: true);
        var curves = original.Animations.Select(curve => curve.Property == CompositionVisual.OpacityProperty ?
            new IndependentDoubleAnimation(curve.Property, curve.From, curve.To, curve.Duration) : curve).ToArray();
        using var group = ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(new(curves, original.Baselines));
        Wait(() => gpu.Last.Opacity == .8 && gpu.Last.OffsetX > 0 && gpu.Last.OffsetX < 40);
        Assert.IsFalse(group.IsCompleted); Assert.IsTrue(callbacks.Count > 0); group.Pause();
        Thread.Sleep(40); var x = gpu.Last.OffsetX; Thread.Sleep(80); Assert.AreEqual(x, gpu.Last.OffsetX); Assert.AreEqual(.8, gpu.Last.Opacity);
        Drain(callbacks); Assert.IsFalse(group.IsCompleted);
        var notifications = 0; group.Completed += (_, _) => { notifications++; throw new FormatException("completion observer"); };
        group.Resume(); Wait(() => gpu.Last.OffsetX == 40); Drain(callbacks);
        Assert.IsTrue(group.IsCompleted); Assert.AreEqual(1, notifications); Assert.IsInstanceOfType<FormatException>(layer.LastCallbackError);
        Drain(callbacks); Assert.AreEqual(1, notifications);
    }

    [TestMethod]
    public void BlockedInitializationCoalescesWholeGroupAndTeardownDoesNotWait()
    {
        using var host = new Host(); var gpu = new Presenter { BlockInitialize = new(false) }; var callbacks = new ConcurrentQueue<Action>();
        using var feature = Create(host, gpu, callbacks); Wait(() => gpu.ThreadId != 0);
        using var layer = feature.CreateLayer(new Rect(0, 0, 8, 8), _ => { });
        using var first = ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(Group(paused: true)); first.Dispose();
        using var replacement = ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(Group(paused: true));
        try
        {
            gpu.BlockInitialize.Set(); Wait(() => gpu.Count > 0);
            Assert.AreEqual(0d, gpu.Last.OffsetX); Assert.AreEqual(0d, gpu.Last.OffsetY); Assert.AreEqual(1d, gpu.Last.Opacity); Assert.AreEqual(1, gpu.Uploads);
        }
        finally { gpu.BlockInitialize.Set(); }
        feature.Dispose(); Wait(() => feature.IsWorkerStopped); Assert.IsTrue(replacement.IsCanceled); Assert.IsTrue(layer.IsDisposed);
    }

    [TestMethod]
    public void PausedZeroGroupWaitsAndMixedDurationHeldMembersRemainOwned()
    {
        using var host = new Host(); var gpu = new Presenter(); var callbacks = new ConcurrentQueue<Action>();
        using var feature = Create(host, gpu, callbacks); Wait(() => feature.IsReady);
        using var layer = feature.CreateLayer(new Rect(0, 0, 8, 8), _ => { });
        using var group = ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(Group(paused: true, mixedDurations: true));
        Wait(() => gpu.Last.Opacity == 1); Thread.Sleep(100);
        Assert.AreEqual(0d, gpu.Last.OffsetX); Assert.AreEqual(0d, gpu.Last.OffsetY); Assert.IsTrue(group.IsPaused); Assert.IsFalse(group.IsCompleted);
        group.Resume(); Wait(() => gpu.Last.Opacity == .5 && gpu.Last.OffsetX < 40); Drain(callbacks); group.Pause();
        Wait(() => gpu.Last.OffsetX > 0); Thread.Sleep(40); var frozen = gpu.Last; var count = gpu.Count;
        Thread.Sleep(80); Assert.AreEqual(frozen.OffsetX, gpu.Last.OffsetX); Assert.AreEqual(count, gpu.Count);
        Assert.AreEqual(.5, gpu.Last.Opacity); Assert.IsTrue(group.IsPaused);
        group.Resume(); Wait(() => gpu.Last.OffsetX == 40); Drain(callbacks); Assert.IsTrue(group.IsCompleted);
        group.Pause(); Assert.IsTrue(group.IsPaused); group.Resume(); Assert.IsFalse(group.IsPaused);
        group.Dispose(); Wait(() => gpu.Last.Opacity == .8); Assert.AreEqual(7d, gpu.Last.OffsetX); Assert.AreEqual(14d, gpu.Last.OffsetY);
    }

    [TestMethod]
    public void GroupCancellationInvalidatesPendingCallbacksAndDoesNotCancelReplacement()
    {
        using var host = new Host(); var gpu = new Presenter(); var callbacks = new ConcurrentQueue<Action>();
        using var feature = Create(host, gpu, callbacks); using var layer = feature.CreateLayer(new Rect(0, 0, 8, 8), _ => { });
        using var group = ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(Group());
        var completed = 0; group.Completed += (_, _) => completed++;
        Wait(() => gpu.Last.OffsetX == 40); group.Dispose();
        using var replacement = ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(Group(paused: true));
        group.Dispose(); Drain(callbacks); Wait(() => gpu.Last.OffsetX == 0 && gpu.Last.Opacity == 1);
        Assert.AreEqual(0, completed); Assert.IsTrue(group.IsCanceled); Assert.IsFalse(replacement.IsCanceled); Assert.IsFalse(replacement.IsCompleted);
        layer.SetValue(CompositionVisual.OffsetXProperty, 9); Wait(() => gpu.Last.OffsetX == 9);
        Assert.IsTrue(replacement.IsCanceled); Assert.AreEqual(14d, gpu.Last.OffsetY); Assert.AreEqual(.8, gpu.Last.Opacity);
    }

    [TestMethod]
    public void GroupRequiresIdleLayerAndRejectsUpdatesBeforePainting()
    {
        using var host = new Host(); var gpu = new Presenter(); var callbacks = new ConcurrentQueue<Action>(); var paints = 0;
        using var feature = Create(host, gpu, callbacks, () => paints++); using var layer = feature.CreateLayer(new Rect(0, 0, 8, 8), _ => { });
        using var scalar = layer.StartAnimation(new(CompositionVisual.OpacityProperty, 1, .5, TimeSpan.FromSeconds(10)));
        Assert.ThrowsExactly<InvalidOperationException>(() => ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(Group()));
        Assert.IsFalse(scalar.IsCanceled); scalar.Dispose();
        using var group = ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(Group(paused: true));
        Assert.ThrowsExactly<InvalidOperationException>(() => layer.Update(new Rect(2, 3, 8, 8), _ => { })); Assert.AreEqual(1, paints);
        Assert.ThrowsExactly<InvalidOperationException>(() => ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(Group()));
        host.Resize(new(new Size(100, 100), 150, 150, 1.5, 2));
        Assert.IsTrue(layer.IsDisposed); Assert.IsTrue(group.IsCanceled); Drain(callbacks);
        Assert.AreEqual(0, feature.NativeLayers.ActiveLayerCount);
    }
    private static void Drain(ConcurrentQueue<Action> callbacks) { while (callbacks.TryDequeue(out var callback)) callback(); }
    [TestMethod]
    public void AnalyzedDeclarationRestoresItsStyleBaselineWithoutUiCompletionDispatch()
    {
        using var target = new DrawingBorder { IsHitTestVisible = false };
        target.SetValueFromProvider(DrawingElement.OpacityProperty, .6, BindableValuePriority.Style, new object());
        var declaration = DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty,
            new(new[] { new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, .35) }, TimeSpan.FromMilliseconds(100)))
            .WithFillMode(DrawingAnimationFillMode.None);
        var plan = DrawingAnimationOffloadPlan.Analyze(new[] { declaration }, target, CompositionContentRequirements.None);
        using var host = new Host(); var gpu = new Presenter(); var callbacks = new ConcurrentQueue<Action>(); var paints = 0;
        using var feature = Create(host, gpu, callbacks, () => paints++); Wait(() => feature.IsReady);
        var selection = plan.SelectBackend(feature); Assert.AreEqual(IndependentCompositionRoute.Independent, selection.Route);
        Assert.IsTrue(selection.TryStart(new Rect(0, 0, 10, 10), _ => { }, plan.Baselines, out var playback, out var error), error?.ToString());
        using (playback)
        {
            Wait(() => callbacks.Count > 0); Wait(() => gpu.Last.Opacity == .6);
            Assert.AreEqual(.6, target.Opacity); Assert.AreEqual(ValueSource.Style, target.GetValueSource(DrawingElement.OpacityProperty));
            Assert.AreEqual(1, paints); Assert.AreEqual(0, host.FrameRequests);
        }
    }
    [TestMethod]
    public void WorkerAnimatesAndRestoresBaselineWithoutUiFramesOrCompletionDispatch()
    {
        using var host = new Host(); var gpu = new Presenter(); var callbacks = new ConcurrentQueue<Action>(); var paints = 0;
        using var feature = Create(host, gpu, callbacks, () => paints++);
        using var layer = feature.CreateLayer(new Rect(2, 3, 10, 10), _ => { });
        Wait(() => gpu.Count >= 1); Thread.Sleep(40); var idle = gpu.Count; Thread.Sleep(60); Assert.AreEqual(idle, gpu.Count);
        layer.SetValue(CompositionVisual.OffsetXProperty, 9);
        using var animation = layer.StartAnimation(new(CompositionVisual.OffsetXProperty, 0, 30, TimeSpan.FromMilliseconds(160)));
        var completed = 0; animation.Completed += (_, _) => completed++;
        // This test/UI thread does not dispatch any completion or scene frame while rendering runs.
        Wait(() => callbacks.Count > 0); Wait(() => gpu.Last.OffsetX == 9);
        Assert.AreEqual(0, completed); Assert.IsFalse(animation.IsCompleted); Assert.IsTrue(gpu.Count > idle + 2);
        Assert.AreEqual(1, paints); Assert.AreEqual(1, gpu.Uploads); Assert.AreEqual(0, host.FrameRequests);
        Assert.AreNotEqual(Environment.CurrentManagedThreadId, gpu.ThreadId);
        while (callbacks.TryDequeue(out var action)) action(); Assert.AreEqual(1, completed); Assert.IsTrue(animation.IsCompleted);
        feature.Dispose(); Wait(() => feature.IsWorkerStopped); Assert.IsTrue(gpu.Disposed); Assert.AreEqual(gpu.ThreadId, gpu.DisposalThread);
    }
    [TestMethod]
    public void PauseSleepsResumeCompletesAndOldHandleCannotCancelItsReplacement()
    {
        using var host = new Host(); var gpu = new Presenter(); var callbacks = new ConcurrentQueue<Action>();
        using var feature = Create(host, gpu, callbacks); using var layer = feature.CreateLayer(new Rect(0, 0, 8, 8), _ => { });
        using var first = layer.StartAnimation(new(CompositionVisual.OffsetXProperty, 0, 20, TimeSpan.FromMilliseconds(100)));
        using var replacement = layer.StartAnimation(new(CompositionVisual.OffsetXProperty, 1, 50, TimeSpan.FromMilliseconds(180), holdFinalValue: true));
        first.Dispose(); Wait(() => gpu.Last.OffsetX > 1); replacement.Pause();
        Thread.Sleep(40); var value = gpu.Last.OffsetX; var count = gpu.Count; Thread.Sleep(80);
        Assert.AreEqual(value, gpu.Last.OffsetX); Assert.AreEqual(count, gpu.Count); Assert.IsTrue(replacement.IsPaused);
        replacement.Resume(); Wait(() => gpu.Last.OffsetX == 50); while (callbacks.TryDequeue(out var action)) action();
        Assert.IsTrue(replacement.IsCompleted); Assert.IsTrue(first.IsCanceled);
    }
    [TestCategory("Performance")]
    [TestMethod]
    public void LatestMailboxCoalescesUpdatesAndDisposeNeverWaitsForBlockedNativeInitialization()
    {
        using var host = new Host(); var gpu = new Presenter { BlockInitialize = new(false) }; var callbacks = new ConcurrentQueue<Action>();
        using var feature = Create(host, gpu, callbacks); Wait(() => gpu.ThreadId != 0);
        Assert.AreEqual(IndependentCompositionExecution.DedicatedGpuThread, feature.IndependentCapabilities.Execution);
        Assert.AreEqual(IndependentCompositionProperties.All | IndependentCompositionProperties.Projection, feature.IndependentCapabilities.Properties);
        Assert.AreEqual(IndependentCompositionCapabilities.DedicatedGpuThread.ExactEasings, feature.IndependentCapabilities.ExactEasings);
        var requests = new[] { new IndependentDoubleAnimation(CompositionVisual.OpacityProperty, 1, .5, TimeSpan.FromSeconds(1)) };
        // Diagnostics are discovered on the feature itself, even when a caller omits them.
        Assert.AreEqual(IndependentCompositionRoute.Shared, IndependentCompositionSelection.Select(feature, null, requests).Route);
        using var layer = feature.CreateLayer(new Rect(0, 0, 4, 4), _ => { });
        for (var i = 1; i < 200; i++) layer.Update(new Rect(i, 0, 4, 4), _ => { });
        gpu.BlockInitialize.Set(); Wait(() => gpu.Count > 0); Assert.AreEqual(199d, gpu.Last.Bounds.X); Assert.AreEqual(1, gpu.Uploads);
        Assert.AreEqual(IndependentCompositionRoute.Independent, IndependentCompositionSelection.Select(feature, null, requests).Route);
        using var blockedGpu = new Presenter { BlockInitialize = new(false) }; using var closing = Create(host, blockedGpu, callbacks);
        Wait(() => blockedGpu.ThreadId != 0); var timer = Stopwatch.StartNew(); closing.Dispose(); timer.Stop();
        Assert.IsTrue(timer.ElapsedMilliseconds < 200, "UI Dispose must not wait for native initialization.");
        try { Assert.IsFalse(closing.IsWorkerStopped); } finally { blockedGpu.BlockInitialize.Set(); }
        Wait(() => closing.IsWorkerStopped); Assert.IsTrue(blockedGpu.Disposed);
        feature.Dispose(); Wait(() => feature.IsWorkerStopped);
    }
    [TestMethod]
    public void PainterFailureBudgetAndNativeFailureLeaveCleanupSafe()
    {
        using var host = new Host(); var gpu = new Presenter(); var callbacks = new ConcurrentQueue<Action>(); var paintFailure = false; var paints = 0;
        using var feature = Create(host, gpu, callbacks, () => { paints++; if (paintFailure) throw new FormatException("paint"); });
        using var layer = feature.CreateLayer(new Rect(1, 2, 8, 8), _ => { }); Wait(() => gpu.Count > 0); var bounds = layer.Bounds;
        paintFailure = true; Assert.ThrowsExactly<FormatException>(() => layer.Update(new Rect(10, 10, 8, 8), _ => { })); Assert.AreEqual(bounds, layer.Bounds);
        var before = paints; Assert.ThrowsExactly<InvalidOperationException>(() => layer.Update(new Rect(0, 0, 8000, 8000), _ => { })); Assert.AreEqual(before, paints);
        using var failing = new Presenter { FailInitialize = true }; using var faulted = Create(host, failing, callbacks);
        Wait(() => faulted.IsWorkerStopped); Assert.IsNotNull(faulted.RenderError); faulted.Dispose(); faulted.Dispose();
        host.Dispose(); Wait(() => feature.IsWorkerStopped); Assert.IsTrue(layer.IsDisposed);
    }
    [TestMethod]
    public void MovingAFailedOrDisposedTargetIsIgnoredWhileCreatingContentStillReportsTheFailure()
    {
        // The worker fails between a host's own check and this call; GTK ends the process when the callback throws.
        using var host = new Host(); var callbacks = new ConcurrentQueue<Action>();
        using var failing = new Presenter { FailInitialize = true, BlockInitialize = new(false) }; using var feature = Create(host, failing, callbacks);
        feature.InvalidatePresentation(); Assert.IsNull(feature.RenderError);
        failing.BlockInitialize.Set(); Wait(() => feature.RenderError is not null);
        feature.InvalidatePresentation();
        Wait(() => feature.IsWorkerStopped); feature.InvalidatePresentation();
        Assert.ThrowsExactly<NotSupportedException>(() => feature.CreateLayer(new Rect(0, 0, 4, 4), _ => { }));
        Exception? foreign = null; var thread = new Thread(() => { try { feature.InvalidatePresentation(); } catch (Exception error) { foreign = error; } }); thread.Start(); thread.Join();
        Assert.IsInstanceOfType<InvalidOperationException>(foreign);
        feature.Dispose(); feature.InvalidatePresentation();
        using var working = Create(host, new Presenter(), callbacks); host.Dispose(); working.InvalidatePresentation();
    }
    [TestMethod]
    public void ConfigurationSelectionSkipsVisualsTheWindowCannotUse()
    {
        // As reported by the NVIDIA driver: RGBA8888 on a 24-bit visual comes first.
        var visuals = new Dictionary<nint, int> { [1] = 0x2c, [2] = 0x2c, [3] = 0x72, [4] = 0x73 };
        var filter = new Filter(0x72, 0x73);
        Assert.AreEqual(((nint)3, 0x72), OpenGlesCompositionPresenter.SelectConfig(visuals.Keys, config => visuals[config], filter));
        Assert.AreEqual(((nint)1, 0x2c), OpenGlesCompositionPresenter.SelectConfig(visuals.Keys, config => visuals[config], null));
        Assert.AreEqual("needs alpha", Assert.ThrowsExactly<NotSupportedException>(() =>
            OpenGlesCompositionPresenter.SelectConfig(visuals.Keys, config => visuals[config], new Filter())).Message);
    }
    [TestMethod]
    public void OnlyAWindowThatNamesALibraryChangesTheGlesLibrary()
    {
        Assert.AreEqual("libGLESv2.so", EglNativeApi.GlesLibrary(new EglWindow(true)));
        Assert.AreEqual("libGLESv2.so.2", EglNativeApi.GlesLibrary(new EglWindow(false)));
        Assert.AreEqual("libGLESv3.so", EglNativeApi.GlesLibrary(new NamedEglWindow()));
        foreach (var window in new[] { typeof(X11CompositionWindow), typeof(WaylandCompositionWindow) })
            Assert.IsFalse(typeof(IEglLibraryCompositionWindow).IsAssignableFrom(window), window.Name);
    }
    private class EglWindow(bool android) : IEglCompositionWindow
    {
        public bool IsAndroid => android;
        public nint OpenDisplay() => 0;
        public nint CreateWindow(int nativeVisualId, RenderSurfaceInfo info) => 0;
        public void Resize(RenderSurfaceInfo info) { }
        public void Dispose() { }
    }
    private sealed class NamedEglWindow() : EglWindow(true), IEglLibraryCompositionWindow
    { public string GlesLibrary => "libGLESv3.so"; }
    [TestMethod]
    public void AMissingRendererNameIsNotReportedAsASoftwareRenderer()
    {
        OpenGlesCompositionPresenter.RequireHardware("Mali-G720");
        var silent = Assert.ThrowsExactly<NotSupportedException>(() => OpenGlesCompositionPresenter.RequireHardware("")).Message;
        StringAssert.Contains(silent, "returned nothing"); Assert.IsFalse(silent.Contains("software", StringComparison.OrdinalIgnoreCase));
        foreach (var name in new[] { "llvmpipe (LLVM 17)", "softpipe", "Google SwiftShader" })
            StringAssert.EndsWith(Assert.ThrowsExactly<NotSupportedException>(() => OpenGlesCompositionPresenter.RequireHardware(name)).Message, name);
    }
    private sealed class Filter(params int[] accepted) : IEglVisualFilter
    { public bool AcceptsVisual(int nativeVisualId) => accepted.Contains(nativeVisualId); public string VisualRequirement => "needs alpha"; }
    [TestMethod]
    public void RecreatedLayerHasStableTopmostOrderAndCompletionIsIsolatedFromCanceledHandles()
    {
        using var host = new Host(); var gpu = new Presenter(); var callbacks = new ConcurrentQueue<Action>();
        using var feature = Create(host, gpu, callbacks);
        using var first = feature.CreateLayer(new Rect(1, 0, 4, 4), _ => { });
        using var second = feature.CreateLayer(new Rect(2, 0, 4, 4), _ => { }); first.Dispose();
        using var top = feature.CreateLayer(new Rect(3, 0, 4, 4), _ => { }); Wait(() => gpu.LastTopX == 3);
        Assert.AreEqual(2d, gpu.Last.Bounds.X);
        using var canceled = top.StartAnimation(new(CompositionVisual.OffsetXProperty, 0, 10, TimeSpan.FromMilliseconds(40)));
        var completions = 0; canceled.Completed += (_, _) => completions++; Wait(() => callbacks.Count > 0); canceled.Dispose();
        using var replacement = top.StartAnimation(new(CompositionVisual.OffsetXProperty, 5, 20, TimeSpan.FromMilliseconds(50),
            delay: TimeSpan.FromMilliseconds(30), iterationCount: 2, autoReverse: true, holdFinalValue: true));
        while (callbacks.TryDequeue(out var stale)) stale(); Assert.AreEqual(0, completions); Assert.IsFalse(replacement.IsCompleted);
        Wait(() => callbacks.Count > 0); while (callbacks.TryDequeue(out var action)) action(); Assert.IsTrue(replacement.IsCompleted);
    }
    [TestMethod]
    public void OversizedResizeDisablesOnlyIndependentTargetWithoutThrowingFromHostEvent()
    {
        using var host = new Host(); var gpu = new Presenter(); var callbacks = new ConcurrentQueue<Action>();
        using var feature = Create(host, gpu, callbacks); using var layer = feature.CreateLayer(new Rect(0, 0, 4, 4), _ => { });
        Wait(() => gpu.Count > 0); host.Resize(new(new Size(6000, 100), 6000, 100, 1, 2));
        Assert.IsTrue(layer.IsDisposed); Assert.IsNotNull(feature.RenderError); Assert.IsTrue(host.IsVisible); Wait(() => feature.IsWorkerStopped);
    }
    [TestMethod]
    public void FullyClippedNativeTargetDoesNotReportUnsubmittedFramesAsPresented()
    {
        using var host = new Host(); var gpu = new Presenter { DropFrames = true }; var callbacks = new ConcurrentQueue<Action>();
        using var feature = Create(host, gpu, callbacks); using var layer = feature.CreateLayer(new Rect(0, 0, 4, 4), _ => { });
        Wait(() => gpu.Count > 0); Assert.AreEqual(0L, feature.PresentedFrames);
        gpu.DropFrames = false; layer.Update(new Rect(1, 0, 4, 4), _ => { }); Wait(() => feature.PresentedFrames > 0);
    }
    private static GpuIndependentCompositionFeature Create(Host host, Presenter gpu, ConcurrentQueue<Action> callbacks, Action? paint = null)
        => new(host, "test worker", () => gpu, (info, _) => { paint?.Invoke(); return new byte[checked(info.PixelWidth * info.PixelHeight * 4)]; }, callbacks.Enqueue);
    private static void Wait(Func<bool> predicate) { Assert.IsTrue(SpinWait.SpinUntil(predicate, 5000), "GPU worker did not reach the expected state."); }
    private sealed class Host : IRenderSurfaceHost, IRenderSurface
    {
        public IRenderSurface Surface => this; public IPlatformView PlatformView => null!;
        public bool IsVisible { get; private set; } = true; public bool IsAvailable => IsVisible;
        public RenderSurfaceInfo Info { get; private set; } = new(new Size(100, 100), 100, 100, 1, 1);
        public int FrameRequests;
        public event EventHandler? StateChanged; public event EventHandler? Frame { add { } remove { } }
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => null;
        public void SetFrame(Rect rect) { } public void RequestFrame() => FrameRequests++; public void CancelFrame() { }
        public void Resize(RenderSurfaceInfo info) { Info = info; StateChanged?.Invoke(this, EventArgs.Empty); }
        public void Dispose() { if (!IsVisible) return; IsVisible = false; StateChanged?.Invoke(this, EventArgs.Empty); }
    }
    private sealed class Presenter : IGpuCompositionPresenter, IGpuCompositionPresentationStatus, IGpuCompositionTreePresenter
    {
        private readonly object _gate = new(); private GpuCompositionLayerFrame _last; private int _count; private double _topX;
        public ManualResetEventSlim? BlockInitialize; public bool FailInitialize; public volatile bool DropFrames;
        public bool LastFramePresented => !DropFrames;
        public int ThreadId, DisposalThread, Uploads; public bool Disposed;
        internal readonly ConcurrentQueue<GpuCompositionLayerFrame> History = new();
        internal readonly ConcurrentQueue<GpuCompositionLayerFrame[]> TreeHistory = new();
        internal readonly ConcurrentQueue<int[]> WidthFrames = new();
        private readonly Dictionary<int, int> _widths = new();
        private GpuCompositionLayerFrame[] _treeFrames = [];
        public GpuCompositionLayerFrame[] TreeFrames { get { lock (_gate) return _treeFrames; } }
        public void PresentTree(GpuCompositionLayerFrame[] layers, int count, RenderSurfaceInfo info)
        { lock (_gate) { _treeFrames = layers.Take(count).ToArray(); TreeHistory.Enqueue(_treeFrames); } Present(layers, count, info); }
        public int Count => Volatile.Read(ref _count); public GpuCompositionLayerFrame Last { get { lock (_gate) return _last; } }
        public double LastTopX { get { lock (_gate) return _topX; } }
        public void Initialize(RenderSurfaceInfo info) { ThreadId = Environment.CurrentManagedThreadId; BlockInitialize?.Wait(); if (FailInitialize) throw new InvalidOperationException("native"); }
        public void Resize(RenderSurfaceInfo info) { Assert.AreEqual(ThreadId, Environment.CurrentManagedThreadId); }
        public void Upload(int id, int width, int height, byte[] pixels) { Assert.AreEqual(ThreadId, Environment.CurrentManagedThreadId); _widths[id] = width; Interlocked.Increment(ref Uploads); }
        public void Remove(int id) { Assert.AreEqual(ThreadId, Environment.CurrentManagedThreadId); }
        public void Present(GpuCompositionLayerFrame[] layers, int count, RenderSurfaceInfo info) { lock (_gate) { WidthFrames.Enqueue(layers.Take(count).Select(layer => _widths[layer.Id]).ToArray()); if (count > 0) { _last = layers[0]; _topX = layers[count - 1].Bounds.X; History.Enqueue(layers[0]); } } Interlocked.Increment(ref _count); }
        public void Dispose() { DisposalThread = Environment.CurrentManagedThreadId; Disposed = true; }
    }
}
