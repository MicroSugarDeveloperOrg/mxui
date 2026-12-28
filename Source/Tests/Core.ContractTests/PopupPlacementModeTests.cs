using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard PlacementMode on drawn popups: Pointer opens at the pointer position; an explicit anchor edge with
/// gravity gives the edge-aligned and centred placements.</summary>
[TestClass]
public sealed class PopupPlacementModeTests
{
    private static (DrawingScene Scene, DrawingButton Target) Mount()
    {
        var scene = new DrawingScene();
        var target = new DrawingButton { Content = "Target", Width = 200, Height = 40, Margin = new Thickness(100, 100, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        scene.Content = target; scene.OnLoaded(); scene.Measure(800, 600); scene.Arrange(new Rect(0, 0, 800, 600)); scene.UpdateLayout();
        return (scene, target);
    }
    private static Rect Open(DrawingScene scene, DrawingButton target, DrawingFlyout popup)
    {
        popup.Content = new DrawingBorder { Width = 60, Height = 30 };
        Assert.IsTrue(popup.ShowAt(target)); scene.HitTest(Point.Zero); // settles popup placement
        return popup.LayoutRect;
    }

    [TestMethod]
    public void PointerPlacementOpensAtThePointer()
    {
        var (scene, target) = Mount(); using var _ = scene;
        scene.OnPointerMoved(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 250, Y = 120, PointerId = 0 });
        var bounds = Open(scene, target, new DrawingFlyout { Placement = PopupPlacement.Pointer });
        Assert.AreEqual(250, bounds.X, 1, $"The popup's corner is at the pointer ({bounds}).");
        Assert.AreEqual(120, bounds.Y, 1);
        TestAppContext.EnsureInitialized();
        Assert.AreEqual(PopupPlacement.Bottom, new Popup { Placement = PopupPlacement.Pointer }.Placement, "The native Popup control rejects Pointer (invalid values are not applied).");
    }

    [TestMethod]
    public void AnchorEdgeAndGravityAlignToTheChosenCorner()
    {
        var (scene, target) = Mount(); using var _ = scene;
        var right = Open(scene, target, new DrawingFlyout { Placement = PopupPlacement.Bottom, PlacementAnchorEdge = PopupAnchor.BottomRight, PlacementGravity = PopupGravity.BottomLeft });
        Assert.AreEqual(300, right.Right, 1, $"BottomEdgeAlignedRight: right edges aligned ({right}; target {DrawingVisualGeometry.GetBounds(scene, target)}).");
        Assert.AreEqual(140, right.Y, 1, "Below the target.");
        var (scene2, target2) = Mount(); using var __ = scene2;
        var centred = Open(scene2, target2, new DrawingFlyout { Placement = PopupPlacement.Bottom, PlacementAnchorEdge = PopupAnchor.Bottom, PlacementGravity = PopupGravity.Bottom });
        Assert.AreEqual(200, centred.X + centred.Width / 2, 1, "Standard Bottom: centred under the target.");
    }
}
