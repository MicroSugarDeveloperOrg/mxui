using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class PopupPositionerContractTests
{
    private static (DrawingScene Scene, DrawingPopup Popup) Open(double anchorTop, Action<DrawingPopup> configure)
    {
        var scene = new DrawingScene(null);
        AntDesignStyles.Attach(scene); // Scene disposal releases the attached theme.
        var anchor = new DrawingButton { Content = "A", Width = 80, Height = 30 };
        scene.Children.Add(anchor);
        scene.OnLoaded(); scene.Measure(400, 300); scene.Arrange(new Rect(0, 0, 400, 300)); scene.UpdateLayout();
        anchor.Arrange(new Rect(100, anchorTop, 80, 30));
        var popup = new DrawingPopup { PlacementTarget = anchor, MatchTargetWidth = false, Content = new DrawingBorder { Width = 60, Height = 40 } };
        configure(popup);
        anchor.LogicalOnlyChildren.Add(popup);
        popup.IsOpen = true; scene.Measure(400, 300); scene.Arrange(new Rect(0, 0, 400, 300)); scene.UpdateLayout();
        scene.HitTest(new Point(1, 1)); // Popups are positioned when the scene prepares input or a frame.
        return (scene, popup);
    }

    [TestMethod]
    public void GravityExtendsFromTheAnchorEdgeChosenByPlacement()
    {
        var (scene, popup) = Open(100, p => { p.Placement = PopupPlacement.Right; p.PlacementGravity = PopupGravity.TopRight; });
        using var _ = scene;
        var size = popup.LayoutRect; // The theme adds its border to the 60 x 40 content.
        Assert.AreEqual(new Point(180, 115 - size.Height), new Point(size.X, size.Y));
    }

    [TestMethod]
    public void ConstraintAdjustmentControlsFlipSlideAndResize()
    {
        var (flipScene, flipped) = Open(260, p => p.PlacementConstraintAdjustment = PopupPositionerConstraintAdjustment.FlipY);
        using (flipScene) Assert.AreEqual(new Point(100, 260 - flipped.LayoutRect.Height), new Point(flipped.LayoutRect.X, flipped.LayoutRect.Y), "FlipY moves the popup above the anchor.");
        var (keepScene, kept) = Open(260, p => p.PlacementConstraintAdjustment = PopupPositionerConstraintAdjustment.None);
        using (keepScene) Assert.AreEqual(290, kept.LayoutRect.Y, "No adjustment leaves the popup where it was positioned.");
        var (resizeScene, resized) = Open(260, p => p.PlacementConstraintAdjustment = PopupPositionerConstraintAdjustment.ResizeY);
        using (resizeScene) { Assert.AreEqual(290, resized.LayoutRect.Y); Assert.AreEqual(10, resized.LayoutRect.Height, "ResizeY shrinks it to the viewport."); }
    }

    [TestMethod]
    public void CallbackAndPlacementRectChangeTheAnchor()
    {
        var (callbackScene, custom) = Open(100, p => p.CustomPopupPlacementCallback = parameters =>
        {
            Assert.IsTrue(parameters.PopupSize.Width >= 60 && parameters.PopupSize.Height >= 40);
            Assert.AreEqual(new Rect(0, 0, 80, 30), parameters.AnchorRectangle);
            parameters.Anchor = PopupAnchor.TopLeft; parameters.Gravity = PopupGravity.TopLeft; parameters.Offset = new Point(5, 5);
        });
        using (callbackScene) Assert.AreEqual(new Point(100 - custom.LayoutRect.Width + 5, 100 - custom.LayoutRect.Height + 5), new Point(custom.LayoutRect.X, custom.LayoutRect.Y));
        var (rectScene, anchored) = Open(100, p => p.PlacementRect = new Rect(10, 10, 20, 5));
        using (rectScene) Assert.AreEqual(new Point(110, 115), new Point(anchored.LayoutRect.X, anchored.LayoutRect.Y), "PlacementRect replaces the target bounds as the anchor.");
    }

    [TestMethod]
    public void ExplicitPositionerSettingsOverrideAPopupsOwnAnchoredPlacement()
    {
        var scene = new DrawingScene(null);
        AntDesignStyles.Attach(scene);
        var anchor = new DrawingButton { Content = "A", Width = 80, Height = 30 };
        scene.Children.Add(anchor);
        scene.OnLoaded(); scene.Measure(400, 300); scene.Arrange(new Rect(0, 0, 400, 300)); scene.UpdateLayout();
        anchor.Arrange(new Rect(100, 100, 80, 30));
        var tip = new DrawingToolTip { PlacementTarget = anchor, Content = "Tip", Placement = PopupPlacement.Right, PlacementGravity = PopupGravity.BottomRight };
        anchor.LogicalOnlyChildren.Add(tip);
        using var _ = scene;
        tip.IsOpen = true; scene.Measure(400, 300); scene.Arrange(new Rect(0, 0, 400, 300)); scene.UpdateLayout(); scene.HitTest(new Point(1, 1));
        Assert.AreEqual(new Point(180, 115), new Point(tip.LayoutRect.X, tip.LayoutRect.Y), "Gravity BottomRight from the right-middle anchor point.");
    }
}
