using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class PopupOverlayBehaviorContractTests
{
    private static PointerEventArgs Mouse(PointerPhase phase, double x, double y) => new(phase, PointerDeviceType.Mouse) { X = x, Y = y, PointerId = 3, Button = MouseButton.Left };

    private static (DrawingScene Scene, DrawingButton Anchor, DrawingButton Other) Mount()
    {
        var scene = new DrawingScene(null);
        AntDesignStyles.Attach(scene);
        var anchor = new DrawingButton { Content = "A", Width = 80, Height = 30 }; var other = new DrawingButton { Content = "B", Width = 80, Height = 30 };
        scene.Children.Add(anchor); scene.Children.Add(other);
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); scene.Measure(400, 300); scene.Arrange(new Rect(0, 0, 400, 300)); scene.UpdateLayout();
        anchor.Arrange(new Rect(10, 10, 80, 30)); other.Arrange(new Rect(300, 250, 80, 30));
        return (scene, anchor, other);
    }

    private static DrawingPopup Open(DrawingScene scene, DrawingButton anchor, Action<DrawingPopup>? configure = null)
    {
        var popup = new DrawingPopup { PlacementTarget = anchor, MatchTargetWidth = false, Content = new DrawingBorder { Width = 60, Height = 40 } };
        configure?.Invoke(popup);
        anchor.LogicalOnlyChildren.Add(popup);
        popup.IsOpen = true; scene.HitTest(new Point(1, 1));
        return popup;
    }

    [TestMethod]
    public void BottomDockChangesPlacementOfTheSameOpenPopup()
    {
        var (scene, anchor, _) = Mount();
        using var owner = scene;
        DrawingPopup.SetDockToViewportBottom(anchor, true);
        var popup = Open(scene, anchor);
        Assert.AreEqual(scene.LayoutRect.Width, popup.LayoutRect.Width, .001);
        Assert.AreEqual(scene.LayoutRect.Height, popup.LayoutRect.Bottom, .001);

        DrawingPopup.SetDockToViewportBottom(anchor, false);
        scene.UpdateLayout();
        scene.HitTest(new Point(1, 1));
        Assert.IsTrue(popup.IsOpen);
        Assert.IsLessThan(scene.LayoutRect.Height, popup.LayoutRect.Bottom);
        Assert.IsLessThan(scene.LayoutRect.Width, popup.LayoutRect.Width);
    }

    [TestMethod]
    public void DismissPassThroughClosesThePopupAndStillPressesTheElementBelow()
    {
        var (scene, anchor, other) = Mount(); using var _ = scene;
        var pressed = 0; other.PointerPressed += (_, _) => pressed++;
        var blocking = Open(scene, anchor);
        scene.OnPointerPressed(Mouse(PointerPhase.Pressed, 340, 265)); scene.OnPointerReleased(Mouse(PointerPhase.Released, 340, 265));
        Assert.IsFalse(blocking.IsOpen); Assert.AreEqual(0, pressed, "An ordinary light dismissal consumes the press.");
        var passing = Open(scene, anchor, p => p.OverlayDismissEventPassThrough = true);
        scene.OnPointerPressed(Mouse(PointerPhase.Pressed, 340, 265)); scene.OnPointerReleased(Mouse(PointerPhase.Released, 340, 265));
        Assert.IsFalse(passing.IsOpen); Assert.AreEqual(1, pressed, "The dismissing press reaches the element below.");
    }

    [TestMethod]
    public void InputPassThroughElementKeepsThePopupOpen()
    {
        var (scene, anchor, other) = Mount(); using var _ = scene;
        var pressed = 0; other.PointerPressed += (_, _) => pressed++;
        var popup = Open(scene, anchor, p => p.OverlayInputPassThroughElement = other);
        scene.OnPointerPressed(Mouse(PointerPhase.Pressed, 340, 265)); scene.OnPointerReleased(Mouse(PointerPhase.Released, 340, 265));
        Assert.IsTrue(popup.IsOpen); Assert.AreEqual(1, pressed);
    }

    [TestMethod]
    public void TopmostPopupsStayAboveLaterOrdinaryPopups()
    {
        var (scene, anchor, _) = Mount(); using var __ = scene;
        var top = Open(scene, anchor, p => { p.Topmost = true; p.IsLightDismissEnabled = false; });
        var ordinary = Open(scene, anchor, p => p.IsLightDismissEnabled = false);
        var layer = (IDrawingContainer)top.VisualParent!;
        Assert.IsTrue(layer.Children.IndexOf(ordinary) < layer.Children.IndexOf(top));
        Assert.IsTrue(top.IsUsingOverlayLayer);
    }
}
