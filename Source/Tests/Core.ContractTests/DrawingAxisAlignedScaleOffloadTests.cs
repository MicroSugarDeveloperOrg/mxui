using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using Fixture = MicroSugar.Mxui.ContractTests.DrawingSubtreeSnapshotTests.Fixture;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingAxisAlignedScaleOffloadTests
{
    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void StableCachedScaleRecapturesAtActualDensityWithoutChangingNativeOriginOrClock(bool pause)
    {
        using var tree = new Fixture(1.5, scaleY: 2); tree.Feature.MutableContent = true;
        tree.Feature.Groups = IndependentCompositionGroupGuarantees.ExactTranslation & ~IndependentCompositionGroupGuarantees.ExactTranslationPixels;
        DrawingComposition.SetRasterization(tree.Target, DrawingAnimationRasterization.CachedPixels);
        var declaration = DrawingStyleAnimation.ForTransform(DrawingElement.RenderTransformProperty,
            new(new[] { new DrawingKeyframe<DrawingTransform>(0, DrawingTransform.Identity),
                new DrawingKeyframe<DrawingTransform>(1, DrawingTransform.Scaling(1.5, 1.25)) }, TimeSpan.FromSeconds(1)))
            .WithFillMode(DrawingAnimationFillMode.Forward);
        tree.Render();
        using var session = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { declaration }); tree.Render();
        Assert.AreEqual(DrawingDecorationState.Native, session.State, session.Reason);
        var layer = (DrawingSubtreeSnapshotTests.MutableLayer)tree.Feature.Layers.Single();
        var original = layer.Bounds;
        if (pause) { tree.Now = TimeSpan.FromSeconds(.5); session.Pause(); }
        else layer.GroupHandle!.Complete();
        Assert.AreEqual(0, layer.Updates); tree.Render(); Assert.AreEqual(1, layer.Updates);
        var sx = pause ? 1.25 : 1.5; var sy = pause ? 1.125 : 1.25;
        Assert.AreEqual(new Point(sx, sy), layer.RasterScale);
        Assert.AreEqual((int)Math.Ceiling(original.Width * 1.5 * sx), layer.Image!.PixelWidth);
        Assert.AreEqual((int)Math.Ceiling(original.Height * 2 * sy), layer.Image.PixelHeight);
        Assert.AreEqual(original, layer.Bounds); Assert.AreEqual(1, layer.GroupStarts); Assert.IsTrue(tree.Target.RenderTransform.IsIdentity);
        tree.Child.InvalidateVisual(); tree.Render(); Assert.AreEqual(2, layer.Updates); Assert.AreEqual(new Point(sx, sy), layer.RasterScale);
    }
    private static DrawingStyleAnimation Scale(double end = 1.1) => DrawingStyleAnimation.ForTransform(DrawingElement.RenderTransformProperty,
        new(new[] { new DrawingKeyframe<DrawingTransform>(0, new(.9, 0, 0, .8, -2, 1)),
            new DrawingKeyframe<DrawingTransform>(1, new(end, 0, 0, 1.2, 4, 3)) }, TimeSpan.FromSeconds(1)))
        .WithFillMode(DrawingAnimationFillMode.None);

    [TestMethod]
    [DataRow(1d)] [DataRow(1.5d)] [DataRow(2d)]
    public void ScaleOriginAndAlignedInkCompensateNativeTopLeftExactly(double dpi)
    {
        using var tree = new Fixture(dpi, effects: true, scaleY: 2);
        tree.Target.RenderTransformOrigin = RelativePoint.Center;
        var baseline = new DrawingTransform(1.05, 0, 0, .95, 2, -1);
        tree.Target.SetValueFromProvider(DrawingElement.RenderTransformProperty, baseline, BindableValuePriority.Style, new object());
        var plan = DrawingAxisAlignedScaleOffloadPlan.Analyze(tree.Scene, tree.Target, new[] { Scale() });
        Assert.IsTrue(plan.IsEligible, plan.Reason); Assert.AreEqual(5, plan.Requests.Count);
        var local = plan.LocalBounds; var origin = new Point(35, 25);
        var x = plan.Requests.Single(request => request.Property == CompositionVisual.OffsetXProperty);
        var y = plan.Requests.Single(request => request.Property == CompositionVisual.OffsetYProperty);
        Assert.AreEqual(-2 + (.9 - 1) * (local.X - origin.X), x.From, 1e-9);
        Assert.AreEqual(4 + (.1) * (local.X - origin.X), x.To, 1e-9);
        Assert.AreEqual(1 + (.8 - 1) * (local.Y - origin.Y), y.From, 1e-9);
        var cancel = plan.Baselines.Single(request => request.Property == CompositionVisual.OffsetXProperty);
        Assert.AreEqual(2 + .05 * (local.X - origin.X), cancel.Value, 1e-9);
        foreach (var matrix in new[] { new DrawingTransform(.9, 0, 0, .8, -2, 1), new(1.1, 0, 0, 1.2, 4, 3), baseline })
        {
            var moved = new Rect(30 + origin.X + matrix.M11 * (local.X - origin.X) + matrix.OffsetX,
                30 + origin.Y + matrix.M22 * (local.Y - origin.Y) + matrix.OffsetY, local.Width * matrix.M11, local.Height * matrix.M22);
            Assert.IsTrue(plan.MovementBounds.Contains(moved.Left, moved.Top));
            Assert.IsTrue(plan.MovementBounds.Right >= moved.Right && plan.MovementBounds.Bottom >= moved.Bottom);
        }
        Assert.AreEqual(IndependentCompositionRoute.Shared, plan.SelectBackend(tree.Feature).Route);
        tree.Feature.Groups = IndependentCompositionGroupGuarantees.ExactTranslation;
        Assert.AreEqual(IndependentCompositionRoute.Shared, plan.SelectBackend(tree.Feature).Route, "Translation proof is not scale proof.");
    }

    [TestMethod]
    public void CompleteScaleGroupStartsAfterPresentationAndHandsOffAtOriginalPhase()
    {
        TestSnapshots.RequireBackend();
        using var tree = new Fixture(); tree.Feature.Groups = IndependentCompositionGroupGuarantees.ExactAxisAlignedTransform;
        tree.Target.RenderTransformOrigin = RelativePoint.Center;
        using var playback = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { Scale() });
        Assert.AreEqual(DrawingDecorationState.AwaitingPresentation, playback.State, playback.Reason);
        var layer = tree.Feature.Layers.Single(); Assert.AreEqual(0, layer.GroupStarts);
        tree.Render(); Assert.AreEqual(5, layer.Group!.Animations.Count); Assert.AreEqual(1, layer.GroupStarts); Assert.AreEqual(0, layer.Starts);
        Assert.IsTrue(tree.Target.RenderTransform.IsIdentity);
        tree.Now = TimeSpan.FromMilliseconds(400); playback.Invalidate();
        Assert.AreEqual(DrawingDecorationState.Shared, playback.State);
        Assert.AreEqual(.98, tree.Target.RenderTransform.M11, 1e-9); Assert.AreEqual(.96, tree.Target.RenderTransform.M22, 1e-9);
        Assert.AreEqual(.4, tree.Target.RenderTransform.OffsetX, 1e-9); Assert.IsFalse(tree.Scene.Decorations.Suppresses(tree.Target));
        tree.AssertHandsOver();
        playback.Dispose(); Assert.IsTrue(tree.Target.RenderTransform.IsIdentity);
    }

    [TestMethod]
    public void EveryMissingGuaranteeRejectsWholeGroupWithoutCapture()
    {
        using var tree = new Fixture();
        for (var bit = 1; bit <= 64; bit *= 2)
        {
            tree.Feature.Groups = IndependentCompositionGroupGuarantees.ExactAxisAlignedTransform & ~(IndependentCompositionGroupGuarantees)bit;
            using var playback = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { Scale() });
            Assert.AreEqual(DrawingDecorationState.Shared, playback.State); Assert.AreEqual(0, tree.Feature.Creates);
        }
    }

    [TestMethod]
    public void OriginOrSizeChangesRevokeEntireSnapshotAndNeverRepromote()
    {
        using var tree = new Fixture(); tree.Feature.Groups = IndependentCompositionGroupGuarantees.ExactAxisAlignedTransform;
        using var playback = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { Scale() }); tree.Render();
        tree.Now = TimeSpan.FromMilliseconds(250); tree.Target.RenderTransformOrigin = RelativePoint.Center;
        Assert.AreEqual(DrawingDecorationState.Shared, playback.State); Assert.AreEqual(1, tree.Feature.NativeLayers.ActiveLayerCount);
        tree.Target.Arrange(new Rect(30, 30, 75, 50)); tree.Render(); tree.Render(); Assert.AreEqual(1, tree.Feature.Creates);
        Assert.IsTrue(tree.Feature.Layers.Single().IsDisposed);
    }

    [TestMethod]
    public void OversizedReflectedLiveAndInteractiveContentRemainShared()
    {
        using var tree = new Fixture();
        Assert.IsFalse(DrawingAxisAlignedScaleOffloadPlan.Analyze(tree.Scene, tree.Target, new[] { Scale(5) }).IsEligible);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Scale(-1)); // Crossing singular scale is rejected by the shared timeline itself.
        tree.Target.RenderTransformSource = new ScaleTransform();
        Assert.IsFalse(DrawingAxisAlignedScaleOffloadPlan.Analyze(tree.Scene, tree.Target, new[] { Scale() }).IsEligible);
        tree.Target.RenderTransformSource = null; tree.Target.IsHitTestVisible = true;
        Assert.IsFalse(DrawingAxisAlignedScaleOffloadPlan.Analyze(tree.Scene, tree.Target, new[] { Scale() }).IsEligible);
    }
}
