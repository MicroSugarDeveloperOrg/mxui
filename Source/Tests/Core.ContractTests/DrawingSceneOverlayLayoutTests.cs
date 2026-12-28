using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingSceneOverlayLayoutTests
{
    [TestMethod]
    public void StartingSnapshotPreparesANewOverlayWithoutApplicationLayoutCalls()
    {
        using var scene = new DrawingScene(); scene.Measure(400, 250); scene.Arrange(new Rect(0, 0, 400, 250));
        var overlay = new DrawingCanvas { Width = 180, Height = 64, IsHitTestVisible = false };
        var child = new DrawingBorder { Width = 96, Height = 44, Background = MicroSugar.Mxui.Media.Brushes.Red };
        overlay.Children.Add(child); scene.OverlayContent = overlay;
        var declarations = new[] { DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty,
            new(new[] { new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, .5) }, TimeSpan.FromSeconds(1))) };
        using var animation = scene.Decorations.StartSubtree(overlay, declarations, DrawingDecorationMode.SharedOnly);
        Assert.AreEqual(180, overlay.LayoutRect.Width); Assert.AreEqual(96, child.LayoutRect.Width);
    }
    [TestMethod]
    public void OverlayIsLaidOutWithoutUnmountingTheMainContentAndCanBeReused()
    {
        using var scene = new DrawingScene(); var content = new DrawingStack(); scene.Content = content;
        var unmounted = 0; content.Unloaded += (_, _) => unmounted++;
        var overlay = new DrawingCanvas { Width = 180, Height = 64, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 12, 12, 0) };
        var child = new DrawingBorder { Width = 96, Height = 44 }; DrawingCanvas.SetLeft(child, 4); DrawingCanvas.SetTop(child, 6); overlay.Children.Add(child);
        scene.OverlayContent = overlay; scene.Measure(400, 250); scene.Arrange(new Rect(0, 0, 400, 250));
        Assert.AreEqual(0, unmounted); Assert.AreEqual(new Rect(208, 12, 180, 64), overlay.LayoutRect); Assert.AreEqual(new Rect(4, 6, 96, 44), child.LayoutRect);
        var next = new DrawingStack(); scene.Content = next;
        Assert.AreSame(overlay, scene.Children[^1]); Assert.AreSame(next, scene.Children[0]);
        scene.OverlayContent = null; Assert.IsNull(overlay.VisualParent); Assert.IsFalse(overlay.IsDisposed);
        using var other = new DrawingScene(); other.OverlayContent = overlay; other.Measure(600, 300); other.Arrange(new Rect(0, 0, 600, 300));
        Assert.AreEqual(408, overlay.LayoutRect.X);
    }
}
