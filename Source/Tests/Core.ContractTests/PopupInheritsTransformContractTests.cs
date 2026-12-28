using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class PopupInheritsTransformContractTests
{
    // An anchor inside a 2x / 1.5x scaled panel at (10, 10); the panel's top-left stays at the origin.
    private static (DrawingScene Scene, DrawingButton Anchor) Mount()
    {
        var scene = new DrawingScene(null);
        AntDesignStyles.Attach(scene);
        var zoom = new DrawingCanvas { RenderTransform = DrawingTransform.Scaling(2, 1.5) };
        var anchor = new DrawingButton { Content = "A", Width = 80, Height = 30 }; zoom.Children.Add(anchor);
        scene.Children.Add(zoom);
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); scene.Measure(800, 600); scene.Arrange(new Rect(0, 0, 800, 600)); scene.UpdateLayout();
        zoom.Arrange(new Rect(0, 0, 300, 200)); anchor.Arrange(new Rect(10, 10, 80, 30));
        return (scene, anchor);
    }

    private static DrawingPopup Open(DrawingScene scene, DrawingButton anchor, bool inherits)
    {
        var popup = new DrawingPopup { PlacementTarget = anchor, MatchTargetWidth = false, Placement = PopupPlacement.Bottom, InheritsTransform = inherits,
            Content = new DrawingBorder { Width = 60, Height = 40 }, Padding = new Thickness(0), BorderThickness = 0 };
        anchor.LogicalOnlyChildren.Add(popup);
        popup.IsOpen = true; scene.HitTest(new Point(1, 1));
        return popup;
    }

    [TestMethod]
    public void InheritingPopupIsDrawnAtTheTargetScaleBelowTheScaledAnchor()
    {
        var (scene, anchor) = Mount(); using var _ = scene;
        var anchorBounds = DrawingVisualGeometry.GetBounds(scene, anchor)!.Value;
        Assert.AreEqual(new Rect(20, 15, 160, 45), anchorBounds, "Fixture: the anchor is drawn at 2x / 1.5x.");
        var plain = Open(scene, anchor, inherits: false);
        var plainBounds = DrawingVisualGeometry.GetBounds(scene, plain)!.Value;
        plain.IsOpen = false; scene.HitTest(new Point(1, 1));
        var popup = Open(scene, anchor, inherits: true);
        var bounds = DrawingVisualGeometry.GetBounds(scene, popup)!.Value;
        Assert.AreEqual(plainBounds.Width * 2, bounds.Width, 0.5, "Drawn at the target's horizontal scale.");
        Assert.AreEqual(plainBounds.Height * 1.5, bounds.Height, 0.5, "Drawn at the target's vertical scale.");
        Assert.AreEqual(plainBounds.Width, popup.LayoutRect.Width, 0.5, "Laid out in the target's unscaled units.");
        Assert.AreEqual(anchorBounds.Bottom, bounds.Top, 0.5, "Still attached below the scaled anchor.");
        Assert.AreEqual(anchorBounds.Left, bounds.Left, 0.5);
        Assert.IsTrue(popup.RenderTransform.IsIdentity, "The application's RenderTransform is untouched.");
        Assert.AreSame(popup, Owner(scene.HitTest(new Point(bounds.Right - 4, bounds.Bottom - 4)), popup), "Hit testing follows the drawn scale.");
        popup.InheritsTransform = false; scene.HitTest(new Point(1, 1));
        Assert.AreEqual(plainBounds.Width, DrawingVisualGeometry.GetBounds(scene, popup)!.Value.Width, 0.5, "Turning it off restores the unscaled popup.");
    }

    [TestMethod]
    public void InheritsTransformUsesTheSceneLayerEvenWhenNativePopupsAreRequested()
    {
        var (scene, anchor) = Mount(); using var _ = scene;
        var popup = new DrawingPopup { PlacementTarget = anchor, InheritsTransform = true, PresentationMode = DrawingPopupPresentationMode.Native, Content = new DrawingBorder { Width = 60, Height = 40 } };
        anchor.LogicalOnlyChildren.Add(popup); popup.IsOpen = true; scene.HitTest(new Point(1, 1));
        Assert.IsTrue(popup.IsUsingOverlayLayer, "A native window cannot be scaled.");
    }

    private static DrawingPopup? Owner(IDrawingElement? hit, DrawingPopup popup)
    {
        for (var node = hit; node is not null; node = node.VisualParent) if (ReferenceEquals(node, popup)) return popup;
        return null;
    }
}
