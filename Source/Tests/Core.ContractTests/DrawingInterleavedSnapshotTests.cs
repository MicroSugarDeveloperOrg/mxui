using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.ContractTests;

public sealed partial class DrawingSubtreeSnapshotTests
{
    [TestMethod]
    public void InterleavedForegroundIsHiddenUntilRemovalFrameAndKeepsOriginalOrder()
    {
        using var tree = new Fixture(batch: true); tree.Feature.TreeEnabled = true;
        using var foreground = new DrawingBorder { Background = Brushes.Blue, Opacity = .4 };
        tree.Scene.Children.Add(foreground); foreground.Arrange(new Rect(35, 35, 30, 25)); tree.Render();
        using var animation = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations());
        Assert.AreEqual(DrawingDecorationState.AwaitingPresentation, animation.State, animation.Reason);
        Assert.AreEqual(2, tree.Feature.TreeParts.Length);
        Assert.IsTrue(tree.Feature.TreeParts.All(part => part.Parent is null));
        Assert.IsTrue(tree.Feature.Layers.All(layer => layer.Opacity == 0));
        tree.Render(); Assert.AreEqual(DrawingDecorationState.Native, animation.State);
        Assert.AreEqual(.4, tree.Feature.Layers[1].Opacity);
        var before = tree.Feature.Layers[1].Image;
        foreground.Background = Brushes.Green; tree.Render();
        Assert.AreEqual(DrawingDecorationState.Native, animation.State);
        Assert.AreNotSame(before, tree.Feature.Layers[1].Image);
        Assert.AreEqual(1, ((BatchFeature)tree.Feature).Commits);
        foreground.Arrange(new Rect(36, 35, 30, 25));
        Assert.AreEqual(DrawingDecorationState.Shared, animation.State);
        Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount); tree.Render();
    }

    [TestMethod]
    public void InterleavedPublicationRejectsInsufficientBudgetWithoutReorderingSharedContent()
    {
        using var tree = new Fixture(batch: true); tree.Feature.TreeEnabled = true;
        using var foreground = new DrawingBorder { Background = Brushes.Blue };
        tree.Scene.Children.Add(foreground); foreground.Arrange(new Rect(35, 35, 90, 60)); tree.Render();
        tree.Scene.LayerBudgetBytes = 70 * 50 * 8;
        using var animation = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations());
        Assert.AreEqual(DrawingDecorationState.Shared, animation.State);
        Assert.AreEqual(0, tree.Feature.Creates); Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
    }
}
