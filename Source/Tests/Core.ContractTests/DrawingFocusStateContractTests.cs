using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingFocusStateContractTests
{
    [TestMethod]
    public void FocusWithinTracksVisualAncestorsAndNotifiesStyleChanges()
    {
        using var scene = new DrawingScene(); scene.Arrange(new Rect(0, 0, 300, 100));
        using var first = new DrawingPanel(); first.Arrange(new Rect(0, 0, 100, 60));
        using var second = new DrawingPanel(); second.Arrange(new Rect(100, 0, 100, 60));
        using var a = new DrawingButton(); a.Arrange(new Rect(0, 0, 50, 40));
        using var b = new DrawingButton(); b.Arrange(new Rect(0, 0, 50, 40));
        scene.Children.Add(first); scene.Children.Add(second);
        first.Children.Add(a); second.Children.Add(b);
        var firstChanges = 0; var secondChanges = 0;
        first.StyleChanged += (_, _) => firstChanges++;
        second.StyleChanged += (_, _) => secondChanges++;

        scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(DrawingFocus.IsFocusWithin(scene));
        Assert.IsTrue(DrawingFocus.IsFocusWithin(first));
        Assert.IsFalse(DrawingFocus.IsFocusWithin(second));
        CollectionAssert.Contains(first.StyleStates.ToArray(), "focus-within");
        b.Focus();
        CollectionAssert.DoesNotContain(first.StyleStates.ToArray(), "focus-within");
        CollectionAssert.Contains(second.StyleStates.ToArray(), "focus-within");
        Assert.IsTrue(firstChanges > 0); Assert.IsTrue(secondChanges > 0);
        scene.OnLostFocus(EventArgs.Empty);
        Assert.IsFalse(DrawingFocus.IsFocusWithin(scene));
        CollectionAssert.DoesNotContain(second.StyleStates.ToArray(), "focus-within");
    }

    [TestMethod]
    public void FocusVisibleTracksKeyboardAndPointerModalityWithoutChangingFocusedLeaf()
    {
        using var scene = new DrawingScene(); scene.Arrange(new Rect(0, 0, 200, 100));
        using var button = new DrawingButton(); button.Arrange(new Rect(0, 0, 80, 40));
        scene.Children.Add(button);
        scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(DrawingFocus.IsFocusVisible(button));
        CollectionAssert.Contains(button.StyleStates.ToArray(), "focus-visible");
        var changes = 0; button.StyleChanged += (_, _) => changes++;

        scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse)
            { X = 10, Y = 10, PointerId = 0, Button = MouseButton.Left });
        Assert.AreSame(button, scene.FocusedElement);
        Assert.IsTrue(button.IsFocused);
        Assert.IsFalse(DrawingFocus.IsFocusVisible(button));
        CollectionAssert.DoesNotContain(button.StyleStates.ToArray(), "focus-visible");
        scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse)
            { X = 10, Y = 10, PointerId = 0, Button = MouseButton.Left });

        scene.OnKeyDown(new(Key.A));
        scene.OnKeyUp(new(Key.A));
        Assert.IsFalse(DrawingFocus.IsFocusVisible(button));
        scene.OnKeyUp(new(Key.Tab));
        Assert.IsFalse(DrawingFocus.IsFocusVisible(button));
        scene.OnKeyDown(new(Key.Right));
        Assert.IsTrue(DrawingFocus.IsFocusVisible(button));
        CollectionAssert.Contains(button.StyleStates.ToArray(), "focus-visible");
        Assert.IsTrue(changes >= 2);
    }

    [TestMethod]
    [DataRow(Key.Space), DataRow(Key.Return)]
    public void KeyboardActivationStillShowsFocusAfterPointerClick(Key key)
    {
        using var scene = new DrawingScene(); scene.Arrange(new Rect(0, 0, 200, 100));
        using var button = new DrawingButton(); button.Arrange(new Rect(0, 0, 80, 40));
        scene.Children.Add(button); scene.OnGotFocus(EventArgs.Empty);
        scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse)
            { X = 10, Y = 10, PointerId = 0, Button = MouseButton.Left });
        scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse)
            { X = 10, Y = 10, PointerId = 0, Button = MouseButton.Left });
        Assert.IsFalse(DrawingFocus.IsFocusVisible(button));
        var clicks = 0; button.Click += (_, args) => { Assert.IsTrue(args.IsKeyboardOriginated); clicks++; };
        scene.OnKeyDown(new(key)); scene.OnKeyUp(new(key));
        Assert.IsTrue(DrawingFocus.IsFocusVisible(button));
        Assert.AreEqual(1, clicks);
    }

    [TestMethod]
    public void StandaloneFocusDefaultsToVisibleAndDetachedBranchLosesFocusWithin()
    {
        using var standalone = new DrawingButton();
        standalone.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(DrawingFocus.IsFocusWithin(standalone));
        Assert.IsTrue(DrawingFocus.IsFocusVisible(standalone));
        standalone.OnLostFocus(EventArgs.Empty);
        Assert.IsFalse(DrawingFocus.IsFocusWithin(standalone));

        using var scene = new DrawingScene(); scene.Arrange(new Rect(0, 0, 100, 60));
        using var panel = new DrawingPanel(); panel.Arrange(new Rect(0, 0, 100, 60));
        using var button = new DrawingButton(); button.Arrange(new Rect(0, 0, 50, 40));
        scene.Children.Add(panel); panel.Children.Add(button); scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(DrawingFocus.IsFocusWithin(panel));
        scene.Children.Remove(panel);
        Assert.IsFalse(DrawingFocus.IsFocusWithin(panel));
        Assert.IsNull(scene.FocusedElement);
    }

    [TestMethod]
    public void FocusAdornerCanUseExistingOverlayLayerWithoutOwningItsTarget()
    {
        using var scene = new DrawingScene(); using var scope = new DrawingAdornerDecorator();
        using var button = new DrawingButton();
        using var adorner = new DrawingFocusAdorner { AdornedElement = button, Offset = 2, BorderThickness = 2 };
        scope.Child = button; scene.Children.Add(scope); scope.AdornerLayer.Add(adorner);
        scene.Arrange(new Rect(0, 0, 320, 240)); scope.Arrange(new Rect(0, 0, 200, 60)); scene.OnLoaded();
        scene.HitTest(new Point(5, 5));
        Assert.AreSame(scope, button.VisualParent); Assert.AreEqual(button.LayoutRect.Width, adorner.LayoutRect.Width);
        Assert.AreEqual(button.LayoutRect.Height, adorner.LayoutRect.Height);
        Assert.AreEqual(Size.Zero, adorner.DesiredSize); Assert.IsFalse(adorner.IsHitTestVisible); Assert.IsFalse(adorner.Focusable);
        Assert.AreEqual(-4d, adorner.LocalInkBounds!.Value.X);
        Assert.IsTrue(scope.AdornerLayer.Remove(adorner));
        Assert.IsFalse(adorner.IsDisposed); Assert.IsFalse(button.IsDisposed); Assert.AreSame(scope, button.VisualParent);
    }

    [TestMethod]
    public void FocusScopesRememberDescendantsWithoutTrappingTabNavigation()
    {
        using var scene = new DrawingScene(); scene.Arrange(new Rect(0, 0, 300, 100));
        using var first = new DrawingPanel(); first.Arrange(new Rect(0, 0, 100, 60));
        using var second = new DrawingPanel(); second.Arrange(new Rect(100, 0, 100, 60));
        using var a = new DrawingButton(); a.Arrange(new Rect(0, 0, 50, 40));
        using var b = new DrawingButton(); b.Arrange(new Rect(0, 0, 50, 40));
        scene.Children.Add(first); scene.Children.Add(second);
        first.Children.Add(a); second.Children.Add(b);
        DrawingFocus.SetIsFocusScope(first, true);
        DrawingFocus.SetIsFocusScope(second, true);
        Assert.IsTrue(DrawingFocus.GetIsFocusScope(scene));
        scene.OnGotFocus(EventArgs.Empty);
        Assert.AreSame(a, DrawingFocus.GetFocusedElement(first));
        scene.OnKeyDown(new(Key.Tab));
        Assert.AreSame(b, scene.FocusedElement);
        Assert.AreSame(a, DrawingFocus.GetFocusedElement(first));
        Assert.AreSame(b, DrawingFocus.GetFocusedElement(second));
        Assert.AreSame(b, DrawingFocus.GetFocusedElement(scene));
        Assert.IsTrue(DrawingFocus.RestoreFocus(first));
        Assert.AreSame(a, scene.FocusedElement);
        first.Children.Remove(a);
        Assert.IsNull(DrawingFocus.GetFocusedElement(first));
        Assert.IsFalse(DrawingFocus.RestoreFocus(first));
        DrawingFocus.SetIsFocusScope(first, false);
        Assert.IsFalse(DrawingFocus.GetIsFocusScope(first));
    }

    [TestMethod]
    public void NativeFocusArrivalUpdatesPreselectedAncestors()
    {
        using var scene = new DrawingScene(); scene.Arrange(new Rect(0, 0, 100, 60));
        using var panel = new DrawingPanel(); panel.Arrange(new Rect(0, 0, 100, 60));
        using var button = new DrawingButton(); button.Arrange(new Rect(0, 0, 50, 40));
        scene.Children.Add(panel); panel.Children.Add(button);
        var changes = 0; panel.StyleChanged += (_, _) => changes++;
        button.Focus();
        Assert.IsFalse(DrawingFocus.IsFocusWithin(panel));
        scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(DrawingFocus.IsFocusWithin(panel));
        Assert.IsTrue(changes > 0);
    }
}
