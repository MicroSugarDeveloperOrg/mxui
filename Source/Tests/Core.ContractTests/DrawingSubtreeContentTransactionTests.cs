using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.ContractTests;

public sealed partial class DrawingSubtreeSnapshotTests
{
    [TestMethod]
    public void NativeTreeCoalescesContentsAndKeepsAllOldImagesOnPainterFailure()
    {
        using var tree = new Fixture(batch: true); tree.Feature.TreeEnabled = true; tree.Render();
        using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations()); tree.Render(); session.Pause();
        var batch = (BatchFeature)tree.Feature; Assert.AreEqual(2, batch.Layers.Count);
        var images = batch.Layers.Select(layer => layer.Image).ToArray();
        tree.Child.OnPaint = () => throw new FormatException("child painter");
        tree.Child.Background = Brushes.Green; tree.Render();
        Assert.AreEqual(DrawingDecorationState.Native, session.State); Assert.IsNotNull(session.LastError); Assert.AreEqual(0, batch.Commits);
        CollectionAssert.AreEqual(images, batch.Layers.Select(layer => layer.Image).ToArray());
        tree.Child.OnPaint = null; tree.Child.Background = Brushes.Blue; tree.Child.Background = Brushes.Green; tree.Render();
        Assert.AreEqual(1, batch.Commits); Assert.IsTrue(session.IsPaused); Assert.AreEqual(1, batch.Layers[0].Starts);
        Assert.IsFalse(batch.Layers[0].IsDisposed);
        Assert.AreNotSame(images[0], batch.Layers[0].Image); Assert.AreNotSame(images[1], batch.Layers[1].Image);
        // Repainting the parent must not duplicate the child's semi-transparent pixels.
        Assert.IsTrue(batch.Layers[0].Image!.CopyRgba32Pixels().Where((_, i) => i % 4 == 3).All(alpha => alpha == 0));
        using var added = new DrawingBorder(); tree.Target.Children.Add(added);
        Assert.AreEqual(DrawingDecorationState.Shared, session.State, "Topology still requires a new geometry publication.");
    }

    [TestMethod]
    [DataRow(false, 1d)] [DataRow(true, 1d)] [DataRow(false, 1.25d)] [DataRow(true, 1.25d)]
    public void NativeTreeStableDensityUpdatesEveryLayerAndLaterContentsKeepDensity(bool pause, double childScale)
    {
        using var tree = new Fixture(1.5, scaleY: 2, batch: true); tree.Feature.TreeEnabled = true;
        tree.Child.RenderTransform = DrawingTransform.Translation(3, 2).Concat(DrawingTransform.Scaling(childScale, childScale));
        tree.Feature.Groups = IndependentCompositionGroupGuarantees.ExactTranslation & ~IndependentCompositionGroupGuarantees.ExactTranslationPixels;
        DrawingComposition.SetRasterization(tree.Target, DrawingAnimationRasterization.CachedPixels);
        var animation = DrawingStyleAnimation.ForTransform(DrawingElement.RenderTransformProperty,
            new(new[] { new DrawingKeyframe<DrawingTransform>(0, DrawingTransform.Identity),
                new DrawingKeyframe<DrawingTransform>(1, DrawingTransform.Scaling(1.5, 1.25)) }, TimeSpan.FromSeconds(1))).WithFillMode(DrawingAnimationFillMode.Forward);
        tree.Render(); using var session = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { animation }); tree.Render();
        var batch = (BatchFeature)tree.Feature; Assert.AreEqual(2, batch.Layers.Count); Assert.AreEqual(DrawingDecorationState.Native, session.State, session.Reason);
        if (pause) { tree.Now = TimeSpan.FromSeconds(.5); session.Pause(); } else batch.Layers[0].GroupHandle!.Complete();
        tree.Render(); Assert.AreEqual(1, batch.Commits);
        var density = pause ? new Point(1.25, 1.125) : new Point(1.5, 1.25);
        for (var i = 0; i < batch.Layers.Count; i++)
        {
            var layer = batch.Layers[i]; var localScale = i == 0 ? 1 : childScale;
            Assert.AreEqual((int)Math.Ceiling(layer.Bounds.Width * 1.5 * density.X * localScale), layer.Image!.PixelWidth);
            Assert.AreEqual((int)Math.Ceiling(layer.Bounds.Height * 2 * density.Y * localScale), layer.Image.PixelHeight);
        }
        tree.Child.Background = Brushes.Blue; tree.Render(); Assert.AreEqual(2, batch.Commits);
        Assert.AreEqual(1, batch.Layers[0].GroupStarts); Assert.IsTrue(tree.Target.RenderTransform.IsIdentity);
        session.Dispose(); Assert.IsTrue(batch.Layers.All(layer => layer.IsDisposed)); Assert.AreEqual(0, batch.NativeLayers.ActiveLayerCount);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void NativeTreeLocalPresentationChangesWithdrawInsteadOfFreezingOldState(bool transform)
    {
        using var tree = new Fixture(batch: true); tree.Feature.TreeEnabled = true; tree.Render();
        using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations()); tree.Render();
        Assert.AreEqual(DrawingDecorationState.Native, session.State);
        if (transform) tree.Child.RenderTransform = DrawingTransform.Translation(4, 3); else tree.Child.Opacity = .75;
        Assert.AreEqual(DrawingDecorationState.Shared, session.State); Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
    }
    [TestMethod]
    public void NativeTreeDensityHonorsSceneBudgetBeforeAnyPainterAndCanRetry()
    {
        using var tree = new Fixture(batch: true); tree.Feature.TreeEnabled = true;
        tree.Feature.Groups = IndependentCompositionGroupGuarantees.ExactTranslation & ~IndependentCompositionGroupGuarantees.ExactTranslationPixels;
        DrawingComposition.SetRasterization(tree.Target, DrawingAnimationRasterization.CachedPixels);
        var animation = DrawingStyleAnimation.ForTransform(DrawingElement.RenderTransformProperty,
            new(new[] { new DrawingKeyframe<DrawingTransform>(0, DrawingTransform.Identity),
                new DrawingKeyframe<DrawingTransform>(1, DrawingTransform.Scaling(1.5, 1.25)) }, TimeSpan.FromSeconds(1))).WithFillMode(DrawingAnimationFillMode.Forward);
        tree.Render(); using var session = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { animation }); tree.Render();
        var batch = (BatchFeature)tree.Feature; var images = batch.Layers.Select(layer => layer.Image).ToArray();
        tree.Scene.LayerBudgetBytes = 40000; tree.Now = TimeSpan.FromSeconds(1); session.Pause(); tree.Render();
        Assert.IsNotNull(session.LastError); Assert.AreEqual(0, batch.Commits); Assert.AreEqual(DrawingDecorationState.Native, session.State);
        CollectionAssert.AreEqual(images, batch.Layers.Select(layer => layer.Image).ToArray());
        tree.Scene.LayerBudgetBytes = 256L * 1024 * 1024; tree.Child.InvalidateVisual(); tree.Render();
        Assert.AreEqual(1, batch.Commits); Assert.IsTrue(session.IsPaused);
    }
}
