using System.Collections.Concurrent;
using System.Windows.Forms;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.NativeWindows;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class WindowsCompositionGroupTests
{
    [TestMethod]
    public void DensityReplacementKeepsNativeBoundsAndPausedGroupAndRestoresPreviousPixelsOnFailure()
    {
        using var fixture = new Fixture(); using var layer = fixture.Feature.CreateLayer(new Rect(2, 3, 8, 8), _ => { });
        using var group = ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(Request(true));
        var raster = (IIndependentCompositionRasterizationLayer)layer;
        raster.RasterizeContent(new Point(2, 3), _ => { });
        Assert.AreEqual(new Point(2, 3), raster.RasterScale); Assert.AreEqual(16L * 24 * 4, fixture.Feature.AllocatedPixelBytes);
        Assert.AreEqual(new Rect(2, 3, 8, 8), layer.Bounds); Assert.IsTrue(group.IsPaused); Assert.IsFalse(group.IsCanceled);
        var failure = new FormatException("replacement commit");
        fixture.Feature.BeforeNativeCommit = () => { fixture.Feature.BeforeNativeCommit = null; throw failure; };
        Assert.AreSame(failure, Assert.ThrowsExactly<FormatException>(() => raster.RasterizeContent(new Point(3, 2), _ => { })));
        Assert.AreEqual(new Point(2, 3), raster.RasterScale); Assert.IsTrue(group.IsPaused); Assert.IsFalse(layer.IsDisposed);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => raster.RasterizeContent(new Point(double.NaN, 1), _ => Assert.Fail()));
    }
    [TestMethod]
    public void NativeTreeReparentAndClipAreOneCommitAndDoNotRestartPlayback()
    {
        using var fixture = new Fixture(); var feature = fixture.Feature;
        Assert.IsTrue(feature.NativeLayers.TryReserveTree(out var reservation, out _));
        using var lease = reservation!;
        var root = lease.Publish(() => feature.CreateLayer(new Rect(2, 3, 24, 24), _ => { }));
        var child = lease.Publish(() => feature.CreateLayer(new Rect(4, 5, 6, 6), _ => { }));
        using var group = ((IIndependentCompositionGroupLayer)root).StartAnimationGroup(Request(true));
        var commits = feature.NativeCommitCount;
        feature.SetTree(new(new[] { new IndependentCompositionTreeNode(root, clip: new Rect(1, 2, 16, 17)), new IndependentCompositionTreeNode(child, root) }));
        Assert.AreEqual(commits + 1, feature.NativeCommitCount); Assert.IsTrue(group.IsPaused); Assert.IsFalse(group.IsCanceled);
        ((IIndependentCompositionMutableContentLayer)child).UpdateContent(_ => { });
        Assert.IsTrue(group.IsPaused); Assert.IsFalse(group.IsCanceled);
        feature.SetTree(new(new[] { new IndependentCompositionTreeNode(child), new IndependentCompositionTreeNode(root, child) }));
        child.Dispose(); Assert.IsTrue(root.IsDisposed); Assert.IsTrue(group.IsCanceled);
        Assert.AreEqual(0, feature.NativeLayers.ActiveLayerCount); Assert.AreEqual(0L, feature.AllocatedPixelBytes);
    }

    [TestMethod]
    public void NativeTreeFailedCommitRestoresPreviousParentAndClip()
    {
        using var fixture = new Fixture(); var feature = fixture.Feature;
        using var root = feature.CreateLayer(new Rect(0, 0, 24, 24), _ => { });
        using var child = feature.CreateLayer(new Rect(2, 3, 6, 6), _ => { });
        feature.SetTree(new(new[] { new IndependentCompositionTreeNode(root, clip: new Rect(0, 0, 12, 12)), new IndependentCompositionTreeNode(child, root) }));
        var failure = new FormatException("tree commit"); var commits = feature.NativeCommitCount;
        feature.BeforeNativeCommit = () => { feature.BeforeNativeCommit = null; throw failure; };
        var error = Assert.ThrowsExactly<FormatException>(() => feature.SetTree(new(new[] { new IndependentCompositionTreeNode(child), new IndependentCompositionTreeNode(root, child) })));
        Assert.AreSame(failure, error); Assert.AreEqual(commits + 1, feature.NativeCommitCount);
        Assert.IsFalse(feature.IsDisposed); Assert.IsFalse(root.IsDisposed); Assert.IsFalse(child.IsDisposed);
        root.Dispose(); Assert.IsTrue(child.IsDisposed, "Disposal must follow the restored hierarchy.");
    }

    [TestMethod]
    public void NativeTreeRollbackFailureRetiresTheTarget()
    {
        using var fixture = new Fixture(); var feature = fixture.Feature;
        var root = feature.CreateLayer(new Rect(0, 0, 8, 8), _ => { });
        feature.BeforeNativeCommit = () => throw new FormatException("lost device");
        var failure = Assert.ThrowsExactly<AggregateException>(() => feature.SetTree(new(new[] { new IndependentCompositionTreeNode(root) })));
        Assert.AreEqual(2, failure.InnerExceptions.Count); Assert.IsTrue(feature.IsDisposed); Assert.IsTrue(root.IsDisposed);
        feature.BeforeNativeCommit = null;
    }
    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void LinearNativeSegmentsSplitAtExactReversalAndResetBoundaries(bool reverse)
    {
        var request = new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, 20,
            TimeSpan.FromSeconds(1), iterationCount: 5, autoReverse: reverse);
        var segments = new List<(double Time, float Value, float Slope)>();
        WindowsCompositionCurve.EmitSegments(request, .2, 2, .25, 1,
            (time, value, slope) => segments.Add((time, value, slope)));
        Assert.AreEqual(3, segments.Count);
        Assert.AreEqual(.2, segments[0].Time); Assert.AreEqual(.95, segments[1].Time, 1e-12);
        Assert.AreEqual(1.95, segments[2].Time, 1e-12);
        for (var i = 0; i < segments.Count; i++)
        {
            var time = segments[i].Time + .01;
            var expected = WindowsCompositionCurve.Value(request, .25 + time - .2);
            Assert.AreEqual(expected, segments[i].Value + segments[i].Slope * .01, 1e-5);
        }
        Assert.AreEqual(reverse ? 20f : 0f, segments[1].Value);
        Assert.AreEqual(reverse ? -20f : 20f, segments[1].Slope);
    }

    [TestMethod]
    [DataRow(CompositionEasing.EaseIn)] [DataRow(CompositionEasing.EaseOut)] [DataRow(CompositionEasing.EaseInOut)]
    public void ApproximateNonlinearNativeSegmentsPreserveEndpointsButDoNotClaimExactEasing(CompositionEasing easing)
    {
        var request = new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, 20,
            TimeSpan.FromSeconds(1), easing, iterationCount: 2, autoReverse: true);
        var segments = new List<(double Time, float Value, float Slope)>();
        WindowsCompositionCurve.EmitSegments(request, 0, 1.75, .25, 1,
            (time, value, slope) => segments.Add((time, value, slope)));
        Assert.AreEqual(128, segments.Count); Assert.AreEqual(.75, segments[64].Time, 1e-12);
        Assert.AreEqual(20f, segments[64].Value); Assert.AreEqual(WindowsCompositionCurve.Value(request, .25), segments[0].Value, 1e-5);
        var last = segments[^1];
        Assert.AreEqual(0d, last.Value + last.Slope * (1.75 - last.Time), 1e-5);
        Assert.IsTrue(IndependentCompositionCapabilities.PlatformClock.Supports(request));
        Assert.AreEqual(IndependentCompositionEasings.Linear, IndependentCompositionCapabilities.PlatformClock.ExactEasings);
    }

    private static IndependentCompositionAnimationGroup Request(bool paused = false, int milliseconds = 200)
        => new(new[] {
            new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, 20, TimeSpan.FromMilliseconds(milliseconds), holdFinalValue: true),
            new IndependentDoubleAnimation(CompositionVisual.OffsetYProperty, 0, 40, TimeSpan.FromMilliseconds(milliseconds), holdFinalValue: true),
            new IndependentDoubleAnimation(CompositionVisual.OpacityProperty, 1, .5, TimeSpan.FromMilliseconds(milliseconds)) }, new[] {
            new IndependentCompositionBaseline(CompositionVisual.OffsetXProperty, 3),
            new IndependentCompositionBaseline(CompositionVisual.OffsetYProperty, 6),
            new IndependentCompositionBaseline(CompositionVisual.OpacityProperty, .8) }, paused);

    [TestMethod]
    public void WholePausedGroupAndEveryControlPublishExactlyOneNativeTransaction()
    {
        using var fixture = new Fixture(); var feature = fixture.Feature;
        using var layer = feature.CreateLayer(new Rect(2.25, 3.5, 32, 24), _ => { });
        var count = feature.NativeCommitCount;
        using var group = (WindowsIndependentCompositionFeature.Layer.Group)((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(Request(true));
        Assert.AreEqual(count + 1, feature.NativeCommitCount); Assert.IsTrue(group.IsPaused);
        Thread.Sleep(40); Assert.AreEqual(0d, group.Position);
        group.Resume(); Assert.AreEqual(count + 2, feature.NativeCommitCount); Assert.IsTrue(group.BeginTimestamp > 0);
        group.Pause(); Assert.AreEqual(count + 3, feature.NativeCommitCount);
        var position = group.Position; Thread.Sleep(30); Assert.AreEqual(position, group.Position);
        Assert.AreEqual(group.Sample(CompositionVisual.OffsetXProperty, position) * 2, group.Sample(CompositionVisual.OffsetYProperty, position));
        group.Resume(); Assert.AreEqual(count + 4, feature.NativeCommitCount);
        group.Dispose(); Assert.AreEqual(count + 5, feature.NativeCommitCount); Assert.IsTrue(group.IsCanceled);
        group.Dispose(); Assert.AreEqual(count + 5, feature.NativeCommitCount);
        Assert.AreEqual(new Rect(2.25, 3.5, 32, 24), layer.Bounds);
        Assert.AreEqual(IndependentCompositionGroupGuarantees.ExactProjection, feature.GroupGuarantees,
            "Exact timing / coordinates and projection sampling; translated pixels are not raster-equivalent.");
        Assert.AreEqual(IndependentCompositionRoute.Shared, IndependentCompositionSelection.SelectExactTranslationGroup(feature, null, Request().Animations).Route);
    }

    /// <summary>Scroll bars above moving content become visible with the first frame of the motion.</summary>
    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void ActivationPublishesAllInitialValuesAndTheClockInOneCommit(bool spring)
    {
        using var fixture = new Fixture(); var feature = fixture.Feature; var activation = (IRenderSurfaceIndependentCompositionActivationFeature)feature;
        using var root = feature.CreateLayer(new Rect(0, 0, 32, 24), _ => { }); using var bar = feature.CreateLayer(new Rect(28, 0, 4, 24), _ => { });
        root.SetValue(CompositionVisual.OpacityProperty, 0); bar.SetValue(CompositionVisual.OpacityProperty, 0);
        var values = new IndependentCompositionInitialValue[] { new(root, CompositionVisual.OpacityProperty, 1), new(bar, CompositionVisual.OpacityProperty, .75) };
        var commits = feature.NativeCommitCount; var move = new IndependentDoubleAnimation(CompositionVisual.OffsetYProperty, 0, 40, TimeSpan.FromMilliseconds(400), holdFinalValue: true);
        using var handle = spring ? activation.StartSpring(root, new IndependentSpringAnimation(CompositionVisual.OffsetYProperty, 0, 40, new()), values)
            : activation.StartAnimationGroup(root, new(new[] { move }, new[] { new IndependentCompositionBaseline(CompositionVisual.OffsetYProperty, 0) }), values);
        Assert.AreEqual(commits + 1, feature.NativeCommitCount); Assert.IsFalse(handle.IsCanceled || handle.IsPaused || handle.IsCompleted);
        var native = (WindowsIndependentCompositionFeature.Layer)feature.NativeLayers.Resolve(bar);
        Assert.AreEqual(.75, native.ReadInitial(CompositionVisual.OpacityProperty));
        Assert.ThrowsExactly<InvalidOperationException>(() => activation.StartAnimationGroup(root, new(new[] { move }, new[] { new IndependentCompositionBaseline(CompositionVisual.OffsetYProperty, 0) }), values));
        Assert.AreEqual(commits + 1, feature.NativeCommitCount); Assert.IsFalse(handle.IsCanceled, "A rejected activation must not touch the running one.");
    }
    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void AFailedActivationCommitRestoresEveryLayerOrRetiresTheTarget(bool lost)
    {
        using var fixture = new Fixture(); var feature = fixture.Feature; var activation = (IRenderSurfaceIndependentCompositionActivationFeature)feature;
        var root = feature.CreateLayer(new Rect(0, 0, 32, 24), _ => { }); var bar = feature.CreateLayer(new Rect(28, 0, 4, 24), _ => { });
        root.SetValue(CompositionVisual.OpacityProperty, 0); bar.SetValue(CompositionVisual.OpacityProperty, 0); root.SetValue(CompositionVisual.OffsetYProperty, 7);
        var values = new IndependentCompositionInitialValue[] { new(root, CompositionVisual.OpacityProperty, 1), new(bar, CompositionVisual.OpacityProperty, 1) };
        var group = new IndependentCompositionAnimationGroup(new[] { new IndependentDoubleAnimation(CompositionVisual.OffsetYProperty, 0, 40, TimeSpan.FromSeconds(1)) },
            new[] { new IndependentCompositionBaseline(CompositionVisual.OffsetYProperty, 3) });
        var failure = new FormatException("activation commit");
        feature.BeforeNativeCommit = () => { if (!lost) feature.BeforeNativeCommit = null; throw failure; };
        Assert.AreSame(failure, Assert.ThrowsExactly<FormatException>(() => activation.StartAnimationGroup(root, group, values))); feature.BeforeNativeCommit = null;
        Assert.AreEqual(lost, feature.IsDisposed); Assert.AreEqual(lost, root.IsDisposed); if (lost) return;
        double Value(IIndependentCompositionLayer layer, CompositionProperty<double> property) => ((WindowsIndependentCompositionFeature.Layer)feature.NativeLayers.Resolve(layer)).ReadInitial(property);
        Assert.AreEqual(0d, Value(root, CompositionVisual.OpacityProperty)); Assert.AreEqual(0d, Value(bar, CompositionVisual.OpacityProperty)); Assert.AreEqual(7d, Value(root, CompositionVisual.OffsetYProperty));
        using var retry = activation.StartAnimationGroup(root, group, values); Assert.IsFalse(retry.IsCanceled); root.Dispose(); bar.Dispose();
    }
    /// <summary>Two commits could show the first offset of the old motion for a frame.</summary>
    [TestMethod]
    public void RetargetingASpringIsOneCommit()
    {
        using var fixture = new Fixture(); var feature = fixture.Feature; using var layer = feature.CreateLayer(new Rect(0, 0, 8, 8), _ => { });
        var motion = new IndependentSpringAnimation(CompositionVisual.OffsetXProperty, 0, 80, new());
        using var spring = new ClockSpring(layer, motion, 1, MotionTracks.Spring(motion, 1)!); var commits = feature.NativeCommitCount;
        spring.Retarget(5); Assert.AreEqual(commits + 1, feature.NativeCommitCount); Assert.IsFalse(spring.IsCanceled || spring.IsPaused);
        // A step that fails keeps nothing pending for a later, unrelated commit to publish by accident.
        Assert.ThrowsExactly<FormatException>(() => layer.InOneCommit(() => { layer.SetValue(CompositionVisual.OpacityProperty, .5); throw new FormatException(); }));
        Assert.AreEqual(commits + 2, feature.NativeCommitCount);
    }
    [TestMethod]
    public void NestedLayersReportSurfaceCoordinates()
    {
        using var fixture = new Fixture(); var feature = fixture.Feature;
        using var root = feature.CreateLayer(new Rect(10, 20, 40, 30), _ => { }); using var child = feature.CreateLayer(new Rect(3, 4, 8, 8), _ => { });
        feature.SetTree(new(new[] { new IndependentCompositionTreeNode(root), new IndependentCompositionTreeNode(child, root) }));
        root.SetValue(CompositionVisual.ScaleXProperty, 2); child.SetValue(CompositionVisual.OffsetYProperty, 5);
        feature.PresentationTimestampOverride = () => long.MaxValue;
        Assert.IsTrue(((IIndependentCompositionPresentationLayer)child).TryGetPresentation(out var shown));
        Assert.AreEqual(new Point(10 + 2 * 3, 20 + 4 + 5), shown.Transform.TransformPoint(new Point(0, 0))); Assert.AreEqual(new Point(10 + 2 * 4, 29), shown.Transform.TransformPoint(new Point(1, 0)));
    }
    [TestMethod]
    public void ActivationRejectsForeignAndRepeatedValuesBeforeAnyWrite()
    {
        using var fixture = new Fixture(); using var other = new Fixture(); var feature = fixture.Feature; var activation = (IRenderSurfaceIndependentCompositionActivationFeature)feature;
        using var root = feature.CreateLayer(new Rect(0, 0, 8, 8), _ => { }); using var foreign = other.Feature.CreateLayer(new Rect(0, 0, 8, 8), _ => { });
        var commits = feature.NativeCommitCount; var value = new IndependentCompositionInitialValue(root, CompositionVisual.ScaleXProperty, 2);
        foreach (var values in new[] { new[] { value, value }, new[] { value, new(foreign, CompositionVisual.ScaleXProperty, 2) }, Enumerable.Repeat(value, 97).ToArray() })
            Assert.ThrowsExactly<ArgumentException>(() => activation.StartAnimationGroup(root, Request(), values));
        Assert.ThrowsExactly<ArgumentException>(() => activation.StartAnimationGroup(foreign, Request(), []));
        Assert.AreEqual(commits, feature.NativeCommitCount);
        Assert.AreEqual(1d, ((WindowsIndependentCompositionFeature.Layer)feature.NativeLayers.Resolve(root)).ReadInitial(CompositionVisual.ScaleXProperty));
    }

    [TestMethod]
    public void ShortHeldAndNonFillMembersSurviveLongGroupPauseResumeWithoutCompletionDelivery()
    {
        using var fixture = new Fixture(); using var layer = fixture.Feature.CreateLayer(new Rect(0, 0, 8, 8), _ => { });
        var request = new IndependentCompositionAnimationGroup(new[] {
            new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, 20, TimeSpan.FromMilliseconds(20), holdFinalValue: true),
            new IndependentDoubleAnimation(CompositionVisual.OpacityProperty, 1, .2, TimeSpan.FromMilliseconds(20)),
            new IndependentDoubleAnimation(CompositionVisual.OffsetYProperty, 0, 40, TimeSpan.FromSeconds(2)) }, new[] {
            new IndependentCompositionBaseline(CompositionVisual.OffsetXProperty, 3),
            new IndependentCompositionBaseline(CompositionVisual.OpacityProperty, .8),
            new IndependentCompositionBaseline(CompositionVisual.OffsetYProperty, 6) });
        using var group = (WindowsIndependentCompositionFeature.Layer.Group)((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(request);
        // Pause samples the last presented timestamp, not elapsed wall time.
        // Resume re-bases BeginTimestamp, so hold the second sample at that origin.
        var elapsed = System.Diagnostics.Stopwatch.Frequency * 70 / 1000;
        fixture.Feature.PresentationTimestampOverride = () => group.BeginTimestamp + elapsed;
        group.Pause();
        var position = group.Position;
        elapsed = 0;
        Assert.AreEqual(20d, group.Sample(CompositionVisual.OffsetXProperty, position));
        Assert.AreEqual(.8, group.Sample(CompositionVisual.OpacityProperty, position));
        Assert.IsFalse(group.IsCompleted); Assert.IsTrue(position < 2);
        var count = fixture.Feature.NativeCommitCount;
        group.Resume(); group.Pause(); Assert.AreEqual(count + 2, fixture.Feature.NativeCommitCount);
        Assert.AreEqual(20d, group.Sample(CompositionVisual.OffsetXProperty, group.Position));
        Assert.AreEqual(.8, group.Sample(CompositionVisual.OpacityProperty, group.Position));
    }

    [TestMethod]
    [DataRow(CompositionEasing.Linear)] [DataRow(CompositionEasing.EaseIn)]
    [DataRow(CompositionEasing.EaseOut)] [DataRow(CompositionEasing.EaseInOut)]
    public void NativeResumeAcceptsDelayedRepeatedReversingCurvesWithOnePhase(CompositionEasing easing)
    {
        using var fixture = new Fixture(); using var layer = fixture.Feature.CreateLayer(new Rect(0, 0, 8, 8), _ => { });
        var request = new IndependentCompositionAnimationGroup(new[] {
            new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, 20, TimeSpan.FromMilliseconds(45), easing,
                TimeSpan.FromMilliseconds(20), 5, true, true),
            new IndependentDoubleAnimation(CompositionVisual.OffsetYProperty, 0, 40, TimeSpan.FromMilliseconds(45), easing,
                TimeSpan.FromMilliseconds(20), 5, true, true) }, new[] {
            new IndependentCompositionBaseline(CompositionVisual.OffsetXProperty, 3),
            new IndependentCompositionBaseline(CompositionVisual.OffsetYProperty, 6) });
        using var group = (WindowsIndependentCompositionFeature.Layer.Group)((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(request);
        for (var i = 0; i < 4; i++)
        {
            Thread.Sleep(28); group.Pause();
            var position = group.Position;
            Assert.AreEqual(group.Sample(CompositionVisual.OffsetXProperty, position) * 2, group.Sample(CompositionVisual.OffsetYProperty, position));
            var commits = fixture.Feature.NativeCommitCount; group.Resume(); Assert.AreEqual(commits + 1, fixture.Feature.NativeCommitCount);
        }
        // Pure timing expectations; these are not a readback/raster-equivalence test.
        Assert.AreEqual(0d, group.Sample(CompositionVisual.OffsetXProperty, .01));
        Assert.AreEqual(20d, group.Sample(CompositionVisual.OffsetXProperty, .065), 1e-8);
        Assert.AreEqual(0d, group.Sample(CompositionVisual.OffsetXProperty, .47), 1e-8);
    }

    [TestMethod]
    public void CompleteGroupNotifiesOnceAndCompletedMembersRemainControllable()
    {
        using var fixture = new Fixture(); using var layer = fixture.Feature.CreateLayer(new Rect(0, 0, 8, 8), _ => { });
        using var group = ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(Request(milliseconds: 30));
        var completed = 0; group.Completed += (_, _) => completed++;
        fixture.WaitForCallback(); Assert.IsFalse(group.IsCompleted); fixture.Drain();
        Assert.IsTrue(group.IsCompleted); Assert.AreEqual(1, completed);
        var count = fixture.Feature.NativeCommitCount;
        group.Pause(); Assert.IsTrue(group.IsPaused); group.Resume(); Assert.IsFalse(group.IsPaused);
        group.Dispose(); Assert.AreEqual(count + 3, fixture.Feature.NativeCommitCount);
        fixture.Drain(); Assert.AreEqual(1, completed); Assert.IsTrue(group.IsCanceled);
    }

    [TestMethod]
    public void StaleCompletionAndObserverExceptionsCannotDamageReplacement()
    {
        using var fixture = new Fixture(); using var layer = fixture.Feature.CreateLayer(new Rect(0, 0, 8, 8), _ => { });
        using var old = ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(Request(milliseconds: 30));
        var notifications = 0; old.Completed += (_, _) => notifications++;
        fixture.WaitForCallback(); old.Dispose();
        using var current = ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(Request(true, 30));
        fixture.Drain(); Assert.AreEqual(0, notifications); Assert.IsFalse(current.IsCompleted); Assert.IsTrue(current.IsPaused);
        var error = new FormatException("observer"); current.Completed += (_, _) => throw error;
        current.Resume(); fixture.WaitForCallback(); fixture.Drain();
        Assert.IsTrue(current.IsCompleted); Assert.AreSame(error, layer.LastCallbackError);
        current.Pause(); current.Dispose(); Assert.IsFalse(layer.IsDisposed);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void ExplicitScalarReplacementWithdrawsEntireGroupInTheFinalCommit(bool animate)
    {
        using var fixture = new Fixture(); using var layer = fixture.Feature.CreateLayer(new Rect(0, 0, 8, 8), _ => { });
        using var group = ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(Request(true));
        var count = fixture.Feature.NativeCommitCount;
        if (animate)
        {
            using var scalar = layer.StartAnimation(new(CompositionVisual.OffsetXProperty, 7, 15, TimeSpan.FromSeconds(1)));
            Assert.AreEqual(count + 1, fixture.Feature.NativeCommitCount); Assert.IsTrue(group.IsCanceled);
            scalar.Pause(); scalar.Resume();
        }
        else
        {
            layer.SetValue(CompositionVisual.OffsetXProperty, 7);
            Assert.AreEqual(count + 1, fixture.Feature.NativeCommitCount); Assert.IsTrue(group.IsCanceled);
        }
    }

    [TestMethod]
    public void GroupCannotStealScalarOwnershipOrRepaintAnActiveSnapshot()
    {
        using var fixture = new Fixture(); using var layer = fixture.Feature.CreateLayer(new Rect(0, 0, 8, 8), _ => { });
        using var scalar = layer.StartAnimation(new(CompositionVisual.OffsetXProperty, 0, 10, TimeSpan.FromSeconds(1)));
        var count = fixture.Feature.NativeCommitCount;
        Assert.ThrowsExactly<InvalidOperationException>(() => ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(Request()));
        Assert.IsFalse(scalar.IsCanceled); Assert.AreEqual(count, fixture.Feature.NativeCommitCount); scalar.Dispose();
        using var group = ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(Request(true)); count = fixture.Feature.NativeCommitCount;
        Assert.ThrowsExactly<InvalidOperationException>(() => layer.Update(layer.Bounds, _ => Assert.Fail("Painter must not run.")));
        Assert.ThrowsExactly<InvalidOperationException>(() => ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(Request()));
        Assert.AreEqual(count, fixture.Feature.NativeCommitCount); Assert.IsFalse(group.IsCanceled);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void FailedGroupCommitRollsBackWholePendingBatchAndPreservesTheOriginalError(bool paused)
    {
        using var fixture = new Fixture(); using var layer = fixture.Feature.CreateLayer(new Rect(0, 0, 8, 8), _ => { });
        layer.SetValue(CompositionVisual.OpacityProperty, 0);
        var count = fixture.Feature.NativeCommitCount; var original = new FormatException("commit");
        fixture.Feature.BeforeNativeCommit = () => { fixture.Feature.BeforeNativeCommit = null; throw original; };
        Assert.AreSame(original, Assert.ThrowsExactly<FormatException>(() => ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(Request(paused))));
        Assert.AreEqual(count + 1, fixture.Feature.NativeCommitCount); Assert.IsFalse(layer.IsDisposed);
        using var retry = ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(Request(true));
        Assert.IsTrue(retry.IsPaused); Assert.IsTrue(fixture.Feature.AllocatedPixelBytes > 0);
    }

    [TestMethod]
    public void FailedPauseWithdrawsWholeGroupInsteadOfRetainingSomeAxes()
    {
        using var fixture = new Fixture(); using var layer = fixture.Feature.CreateLayer(new Rect(0, 0, 8, 8), _ => { });
        using var group = ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(Request());
        var error = new FormatException("pause commit");
        fixture.Feature.BeforeNativeCommit = () => { fixture.Feature.BeforeNativeCommit = null; throw error; };
        Assert.AreSame(error, Assert.ThrowsExactly<FormatException>(() => group.Pause()));
        Assert.IsTrue(group.IsCanceled); Assert.IsFalse(layer.IsDisposed);
        using var retry = ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(Request(true));
    }

    [TestMethod]
    public void PersistentNativeFailureRetiresFeatureAndAllPixelOwnership()
    {
        using var fixture = new Fixture(); using var layer = fixture.Feature.CreateLayer(new Rect(0, 0, 8, 8), _ => { });
        fixture.Feature.BeforeNativeCommit = () => throw new FormatException("device failed");
        Assert.ThrowsExactly<FormatException>(() => ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(Request()));
        Assert.IsTrue(layer.IsDisposed); Assert.IsTrue(fixture.Feature.IsDisposed); Assert.AreEqual(0L, fixture.Feature.AllocatedPixelBytes);
        fixture.Feature.BeforeNativeCommit = null;
    }

    [TestMethod]
    public void HostDpiChangeCancelsWholeGroupAndReleasesTheSingleSnapshot()
    {
        using var fixture = new Fixture();
        using var layer = fixture.Feature.CreateLayer(new Rect(0, 0, 8, 8), _ => { });
        using var group = ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(Request(true));
        fixture.Host.Resize(new(new Size(128, 96), 192, 144, 1.5, 2));
        Assert.IsTrue(layer.IsDisposed); Assert.IsTrue(group.IsCanceled); Assert.AreEqual(0L, fixture.Feature.AllocatedPixelBytes);
        Assert.AreEqual(1, fixture.Paints); Assert.AreEqual(0, fixture.Feature.NativeLayers.ActiveLayerCount);
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly Form Window = new();
        internal readonly Host Host = new();
        internal readonly ConcurrentQueue<Action> Callbacks = new();
        internal readonly WindowsIndependentCompositionFeature Feature;
        internal int Paints;
        internal Fixture()
        {
            if (!WindowsIndependentCompositionFeature.IsAvailable) Assert.Inconclusive("DWM unavailable.");
            Feature = new(Host, Window.Handle, (info, _) => { Paints++; return new byte[checked(info.PixelWidth * info.PixelHeight * 4)]; }, Callbacks.Enqueue);
        }
        internal void WaitForCallback() => Assert.IsTrue(SpinWait.SpinUntil(() => !Callbacks.IsEmpty, 5000), "Native group completion timer did not post.");
        internal void Drain() { while (Callbacks.TryDequeue(out var callback)) callback(); }
        public void Dispose() { Feature.Dispose(); Host.Dispose(); Window.Dispose(); }
    }
    private sealed class Host : IRenderSurfaceHost, IRenderSurface
    {
        public IRenderSurface Surface => this; public IPlatformView PlatformView => null!;
        public bool IsVisible { get; private set; } = true; public bool IsAvailable => IsVisible;
        public RenderSurfaceInfo Info { get; private set; } = new(new Size(128, 96), 128, 96, 1, 1);
        public event EventHandler? StateChanged; public event EventHandler? Frame { add { } remove { } }
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => null;
        public void SetFrame(Rect rect) { } public void RequestFrame() { } public void CancelFrame() { }
        internal void Resize(RenderSurfaceInfo info) { Info = info; StateChanged?.Invoke(this, EventArgs.Empty); }
        public void Dispose() { if (!IsVisible) return; IsVisible = false; StateChanged?.Invoke(this, EventArgs.Empty); }
    }
}
