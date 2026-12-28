using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class CaptureHoverTests
{
    private static PointerEventArgs Mouse(PointerPhase phase, int x, MouseButton button = MouseButton.Left) =>
        new(phase, PointerDeviceType.Mouse) { PointerId = 7, X = x, Y = 12, Button = button };

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DragAcrossSiblingsRetainsOnlyCommonAncestorUntilFinalReleaseOrLoss(bool cancel)
    {
        using var scene = new DrawingScene();
        using var panel = new DrawingStack { Orientation = Orientation.Horizontal };
        using var a = new DrawingButton { Width = 80, Height = 40 };
        using var b = new DrawingButton { Width = 80, Height = 40 };
        panel.Children.Add(a); panel.Children.Add(b); scene.Children.Add(panel);
        scene.Arrange(new Rect(0, 0, 200, 40));
        panel.Measure(200, 40); panel.Arrange(new Rect(0, 0, 200, 40)); panel.UpdateLayout();
        int entered = 0, clicked = 0;
        b.PointerEntered += (_, _) => entered++;
        a.Click += (_, _) => clicked++;
        b.Click += (_, _) => clicked++;
        scene.OnPointerPressed(Mouse(PointerPhase.Pressed, 12));
        Assert.IsTrue(a.IsPointerOver);
        scene.OnPointerPressed(Mouse(PointerPhase.Pressed, 12, MouseButton.Right));
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 120));
        Assert.IsTrue(panel.IsPointerOver);
        Assert.IsFalse(a.IsPointerOver);
        Assert.IsFalse(b.IsPointerOver);
        scene.OnPointerReleased(Mouse(PointerPhase.Released, 120, MouseButton.Right));
        Assert.AreEqual(0, entered);
        if (cancel) scene.OnPointerCancelled(Mouse(PointerPhase.Cancelled, 120));
        else scene.OnPointerReleased(Mouse(PointerPhase.Released, 120));
        Assert.AreEqual(1, entered);
        Assert.IsTrue(b.IsPointerOver);
        Assert.AreEqual(0, clicked);
    }

    [TestMethod]
    public void TransferringCaptureToContainerSuppressesItsChildUntilRelease()
    {
        using var scene = new DrawingScene();
        using var other = new DrawingScene();
        using var panel = new DrawingBorder();
        using var child = new DrawingButton();
        panel.Child = child; scene.Children.Add(panel);
        scene.Arrange(new Rect(0, 0, 200, 60));
        panel.Arrange(new Rect(0, 0, 120, 40)); child.Arrange(new Rect(0, 0, 80, 40));
        scene.OnPointerPressed(Mouse(PointerPhase.Pressed, 10));
        Assert.IsFalse(scene.TryTransferPointerCapture(7, child, other));
        Assert.IsTrue(scene.TryTransferPointerCapture(7, child, panel));
        Assert.IsTrue(panel.IsPointerOver);
        Assert.IsFalse(child.IsPointerOver);
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 15));
        Assert.IsFalse(child.IsPointerOver);
        scene.OnPointerReleased(Mouse(PointerPhase.Released, 15));
        Assert.IsTrue(child.IsPointerOver);
    }

    [TestMethod]
    public void CaptureLostAfterLeavingWindowDoesNotReenterOldScene()
    {
        using var first = new DrawingScene();
        using var second = new DrawingScene();
        using var a = new DrawingButton();
        using var b = new DrawingButton();
        first.Children.Add(a); second.Children.Add(b);
        var bounds = new Rect(0, 0, 120, 40);
        first.Arrange(bounds); second.Arrange(bounds);
        a.Arrange(bounds); b.Arrange(bounds);
        first.OnPointerPressed(Mouse(PointerPhase.Pressed, 10));
        Assert.IsTrue(a.IsPointerOver);
        first.OnPointerExited();
        second.OnPointerMoved(Mouse(PointerPhase.Moved, 10));
        first.OnPointerCancelled();
        Assert.IsFalse(a.IsPointerOver);
        Assert.IsTrue(b.IsPointerOver);
    }
}
