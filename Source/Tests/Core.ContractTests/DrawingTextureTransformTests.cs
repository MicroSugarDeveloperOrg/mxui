using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using Fixture = MicroSugar.Mxui.ContractTests.DrawingSubtreeSnapshotTests.Fixture;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingTextureTransformTests
{
    private static DrawingStyleAnimation Scale(double scale) => DrawingStyleAnimation.ForTransform(DrawingElement.RenderTransformProperty,
        new(new[] { new DrawingKeyframe<DrawingTransform>(0, DrawingTransform.Identity),
            new DrawingKeyframe<DrawingTransform>(1, DrawingTransform.Scaling(scale, scale)) }, TimeSpan.FromSeconds(1)));

    [TestMethod]
    [DataRow(1d)] [DataRow(1.75d)]
    public void ExplicitCachedPixelsStartsAtomicTransformWithoutClaimingExactPixels(double dpi)
    {
        TestSnapshots.RequireBackend();
        using var tree = new Fixture(dpi);
        tree.Feature.Groups = IndependentCompositionGroupGuarantees.ExactTranslation & ~IndependentCompositionGroupGuarantees.ExactTranslationPixels;
        var declaration = DrawingTranslationOffloadTests.Move(10, 0);
        Assert.AreEqual(IndependentCompositionRoute.Shared,
            DrawingTranslationOffloadPlan.Analyze(tree.Scene, tree.Target, new[] { declaration }).SelectBackend(tree.Feature).Route);
        DrawingComposition.SetRasterization(tree.Target, DrawingAnimationRasterization.CachedPixels);
        using var playback = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { declaration }, DrawingAnimationMode.IndependentRequired);
        Assert.AreEqual(DrawingDecorationState.AwaitingPresentation, playback.State, playback.Reason);
        tree.Render(); Assert.AreEqual(DrawingDecorationState.Native, playback.State, playback.Reason);
        Assert.AreEqual(1, tree.Feature.Layers.Single().GroupStarts);
        Assert.IsTrue(tree.Target.RenderTransform.IsIdentity);
        DrawingComposition.SetRasterization(tree.Target, DrawingAnimationRasterization.Exact);
        Assert.AreEqual(DrawingDecorationState.Rejected, playback.State);
        tree.AssertHandsOver();
    }

    [TestMethod]
    public void SamplingOptInNeverWaivesMovementClipsInputOrQualityEnvelope()
    {
        TestSnapshots.RequireBackend();
        using var tree = new Fixture();
        tree.Feature.Groups = (IndependentCompositionGroupGuarantees)31;
        DrawingComposition.SetRasterization(tree.Target, DrawingAnimationRasterization.CachedPixels);
        using (var playback = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { Scale(1.2) }, DrawingAnimationMode.IndependentRequired))
        { Assert.AreEqual(DrawingDecorationState.AwaitingPresentation, playback.State, playback.Reason); tree.Render(); }
        var captures = tree.Feature.Creates;
        foreach (var scale in new[] { .49, 2.01 })
        {
            using var playback = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { Scale(scale) }, DrawingAnimationMode.IndependentRequired);
            Assert.AreEqual(DrawingDecorationState.Rejected, playback.State);
        }
        tree.Target.IsHitTestVisible = true;
        using var interactive = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { Scale(1.1) }, DrawingAnimationMode.IndependentRequired);
        Assert.AreEqual(DrawingDecorationState.Rejected, interactive.State);
        Assert.AreEqual(captures, tree.Feature.Creates);
    }
}
