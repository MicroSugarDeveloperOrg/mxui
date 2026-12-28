using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard FlyoutShowMode: Standard keeps the focus-taking policy, Transient leaves focus on the target (both light-dismiss), and
/// TransientWithDismissOnPointerMoveAway closes when a hovering pointer leaves the flyout and its target.</summary>
[TestClass]
public sealed class FlyoutShowModeTests
{
    private static (DrawingScene Scene, DrawingButton Target, DrawingFlyout Flyout, DrawingButton Inner) Mount(FlyoutShowMode mode)
    {
        var scene = new DrawingScene();
        AntDesignStyles.Attach(scene);
        var target = new DrawingButton { Content = "Target", Width = 100, Height = 30, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var inner = new DrawingButton { Content = "Inner", Width = 80, Height = 24 };
        var flyout = new DrawingFlyout { Content = inner, ShowMode = mode };
        scene.Content = target; scene.OnLoaded(); scene.Measure(800, 600); scene.Arrange(new Rect(0, 0, 800, 600)); scene.UpdateLayout();
        scene.OnGotFocus(EventArgs.Empty); target.Focus();
        target.LogicalOnlyChildren.Add(flyout);
        Assert.IsTrue(flyout.ShowAt(target)); scene.UpdateLayout();
        return (scene, target, flyout, inner);
    }
    private static PointerEventArgs Mouse(double x, double y) => new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = x, Y = y, PointerId = 0 };

    [TestMethod]
    public void StandardTakesFocusPolicyAndTransientLeavesFocusOnTheTarget()
    {
        var (scene, target, flyout, inner) = Mount(FlyoutShowMode.Standard); using var _ = scene;
        Assert.IsTrue(flyout.TakesFocusOnOpen, "Standard keeps the flyout's focus policy.");
        Assert.IsTrue(inner.IsFocused, "Standard moves focus into the flyout.");
        scene.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = 50, Y = 15, PointerId = 0, Button = MouseButton.Left });
        Assert.IsFalse(flyout.IsOpen, "Pressing the target light-dismisses a Standard flyout.");
        Assert.IsTrue(target.IsFocused, "Light dismissal restores the trigger.");
        var (transientScene, transientTarget, transient, _) = Mount(FlyoutShowMode.Transient); using var __ = transientScene;
        Assert.IsFalse(transient.TakesFocusOnOpen);
        Assert.IsTrue(transientTarget.IsFocused, "Transient leaves focus on the target.");
        Assert.IsTrue(new DrawingMenuFlyout { ShowMode = FlyoutShowMode.Transient }.TakesFocusOnOpen == false, "Menu flyouts follow the same mode.");
    }

    [TestMethod]
    public void PointerMoveAwayClosesOnlyTheMatchingModeAndOnlyFarAway()
    {
        var (scene, _, flyout, _) = Mount(FlyoutShowMode.TransientWithDismissOnPointerMoveAway); using var _s = scene;
        var (other, _, transient, _) = Mount(FlyoutShowMode.Transient); using var _o = other;
        scene.OnPointerMoved(Mouse(50, 15)); Assert.IsTrue(flyout.IsOpen, "Over the target it stays open.");
        scene.OnPointerMoved(Mouse(130, 40)); Assert.IsTrue(flyout.IsOpen, "Within the margin it stays open.");
        other.OnPointerMoved(Mouse(700, 500)); Assert.IsTrue(transient.IsOpen, "Plain Transient ignores pointer moves.");
        scene.OnPointerMoved(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Touch) { X = 700, Y = 500, PointerId = 1 });
        Assert.IsTrue(flyout.IsOpen, "Touch has no hover; moving away is not a dismissal.");
        scene.OnPointerMoved(Mouse(700, 500)); Assert.IsFalse(flyout.IsOpen, "Far away it closes.");
    }
}
