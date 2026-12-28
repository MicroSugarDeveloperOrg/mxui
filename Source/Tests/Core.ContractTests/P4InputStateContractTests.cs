using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4: standard InputElement state members (IsPointerOver, IsKeyboardFocusWithin, IsEffectivelyEnabled).</summary>
[TestClass]
public class P4InputStateContractTests
{
    [TestMethod]
    public void PointerOverFollowsTheHoveredPathAndNotifies()
    {
        using var scene = new DrawingScene(); scene.Arrange(new Rect(0, 0, 300, 100));
        using var panel = new DrawingBorder(); panel.Arrange(new Rect(0, 0, 100, 60));
        using var other = new DrawingButton(); other.Arrange(new Rect(150, 0, 100, 60));
        using var button = new DrawingButton(); button.Arrange(new Rect(0, 0, 50, 40));
        scene.Children.Add(panel); scene.Children.Add(other); panel.Child = button;
        var changes = 0;
        button.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(DrawingControl.IsPointerOver)) changes++; };

        scene.OnPointerMoved(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 10, Y = 10 });
        Assert.IsTrue(button.IsPointerOver);
        Assert.IsTrue(panel.IsPointerOver, "Ancestors of the hovered element are pointer-over too.");
        Assert.IsFalse(other.IsPointerOver);
        scene.OnPointerMoved(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 200, Y = 10 });
        Assert.IsFalse(button.IsPointerOver);
        Assert.IsFalse(panel.IsPointerOver);
        Assert.IsTrue(other.IsPointerOver);
        Assert.AreEqual(2, changes, "Bindings see each change.");
    }

    [TestMethod]
    public void KeyboardFocusWithinFollowsFocus()
    {
        using var scene = new DrawingScene(); scene.Arrange(new Rect(0, 0, 300, 100));
        using var first = new DrawingBorder(); first.Arrange(new Rect(0, 0, 100, 60));
        using var second = new DrawingBorder(); second.Arrange(new Rect(100, 0, 100, 60));
        using var a = new DrawingButton(); a.Arrange(new Rect(0, 0, 50, 40));
        using var b = new DrawingButton(); b.Arrange(new Rect(0, 0, 50, 40));
        scene.Children.Add(first); scene.Children.Add(second);
        first.Child = a; second.Child = b;
        scene.OnGotFocus(EventArgs.Empty);
        a.Focus();
        Assert.IsTrue(a.IsKeyboardFocusWithin);
        Assert.IsTrue(first.IsKeyboardFocusWithin);
        Assert.IsFalse(second.IsKeyboardFocusWithin);
        b.Focus();
        Assert.IsFalse(a.IsKeyboardFocusWithin);
        Assert.IsFalse(first.IsKeyboardFocusWithin);
        Assert.IsTrue(second.IsKeyboardFocusWithin);
        Assert.IsTrue(b.IsKeyboardFocusWithin);
    }

    [TestMethod]
    public void EffectivelyEnabledIncludesAncestors()
    {
        using var panel = new DrawingBorder();
        using var button = new DrawingButton();
        panel.Child = button;
        Assert.IsTrue(button.IsEffectivelyEnabled);
        panel.IsEnabled = false;
        Assert.IsFalse(button.IsEffectivelyEnabled, "A disabled ancestor disables the control.");
        panel.IsEnabled = true;
        Assert.IsTrue(button.IsEffectivelyEnabled);
        button.IsEnabled = false;
        Assert.IsFalse(button.IsEffectivelyEnabled);
    }
}
