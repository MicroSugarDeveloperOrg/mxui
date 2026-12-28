using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingScrollFocusRestorationContractTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NativeFocusRestoresTheLeafWithoutRevealingItAgain(bool focusSecond)
    {
        using var scene = new DrawingScene(null);
        using var content = new DrawingStack { Height = 800, MinWidth = 600 };
        using var first = new DrawingButton { Width = 80, Height = 40, HorizontalAlignment = HorizontalAlignment.Left };
        using var second = new DrawingButton { Width = 80, Height = 40, HorizontalAlignment = HorizontalAlignment.Left };
        using var viewer = new DrawingScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = content };
        content.Children.Add(first); content.Children.Add(second); scene.Children.Add(viewer);
        scene.Arrange(new Rect(0, 0, 200, 100)); viewer.Arrange(new Rect(0, 0, 200, 100));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var target = focusSecond ? second : first;
        target.Focus();
        viewer.ScrollTo(120, 300);
        Assert.AreEqual(120d, viewer.HorizontalOffset); Assert.AreEqual(300d, viewer.VerticalOffset);
        var changes = 0; viewer.ScrollChanged += (_, _) => changes++;

        for (var cycle = 0; cycle < 3; cycle++)
        {
            scene.OnLostFocus(EventArgs.Empty);
            Assert.IsNull(scene.FocusedElement);
            Assert.IsFalse(target.IsFocused);
            Assert.IsFalse(DrawingFocus.IsFocusWithin(viewer));
            scene.OnGotFocus(EventArgs.Empty);
            scene.UpdateLayout();
            Assert.AreSame(target, scene.FocusedElement);
            Assert.IsTrue(target.IsFocused);
            Assert.IsTrue(DrawingFocus.IsFocusWithin(viewer));
            Assert.AreEqual(120d, viewer.HorizontalOffset);
            Assert.AreEqual(300d, viewer.VerticalOffset);
            Assert.AreEqual(new Rect(-120, -300, 600, 800), content.LayoutRect);
            Assert.AreEqual(0, changes, "Host focus restoration must not publish a scroll change.");
        }

        // An explicit focus request still reveals an already focused leaf.
        target.Focus();
        Assert.AreEqual(0d, viewer.HorizontalOffset);
        Assert.AreEqual(focusSecond ? 40d : 0d, viewer.VerticalOffset);
        Assert.IsTrue(changes > 0);
    }

    [TestMethod]
    [DataRow("removed")]
    [DataRow("disposed")]
    [DataRow("hidden")]
    [DataRow("disabled")]
    [DataRow("not-focusable")]
    public void InvalidRememberedFocusFallsBackWithoutScrolling(string change)
    {
        using var scene = new DrawingScene(null);
        using var content = new DrawingStack { Height = 800 };
        using var first = new DrawingButton { Height = 40 };
        using var second = new DrawingButton { Height = 40 };
        using var viewer = new DrawingScrollViewer { Content = content };
        content.Children.Add(first); content.Children.Add(second); scene.Children.Add(viewer);
        scene.Arrange(new Rect(0, 0, 200, 100)); viewer.Arrange(new Rect(0, 0, 200, 100));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        second.Focus(); viewer.ScrollTo(300); scene.OnLostFocus(EventArgs.Empty);
        switch (change)
        {
            case "removed": content.Children.Remove(second); break;
            case "disposed": second.Dispose(); break;
            case "hidden": second.IsVisible = false; break;
            case "disabled": second.IsEnabled = false; break;
            case "not-focusable": second.Focusable = false; break;
        }
        scene.UpdateLayout();
        var changes = 0; viewer.ScrollChanged += (_, _) => changes++;
        scene.OnGotFocus(EventArgs.Empty); scene.UpdateLayout();
        Assert.AreSame(first, scene.FocusedElement);
        Assert.IsFalse(second.IsFocused);
        Assert.AreEqual(300d, viewer.VerticalOffset);
        Assert.AreEqual(0, changes);

        // Tab navigation remains a deliberate reveal, rather than silent restoration.
        using var third = new DrawingButton { Height = 40 };
        content.Children.Add(third); scene.UpdateLayout();
        scene.OnKeyDown(new(Key.Tab));
        Assert.AreSame(third, scene.FocusedElement);
        Assert.IsTrue(viewer.VerticalOffset < 300);
    }

    [TestMethod]
    public void ReactivationClickStillHitsTheVisibleButtonWithoutAnIntermediateJump()
    {
        using var scene = new DrawingScene(null);
        using var content = new DrawingStack { Height = 800 };
        using var first = new DrawingButton { Height = 40 };
        using var spacer = new DrawingBorder { Height = 260 };
        using var visible = new DrawingButton { Height = 40 };
        using var viewer = new DrawingScrollViewer { Content = content };
        content.Children.Add(first); content.Children.Add(spacer); content.Children.Add(visible);
        scene.Children.Add(viewer); scene.Arrange(new Rect(0, 0, 200, 100));
        viewer.Arrange(new Rect(0, 0, 200, 100));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); viewer.ScrollTo(300);
        var changes = 0; var clicks = 0;
        viewer.ScrollChanged += (_, _) => changes++;
        visible.Click += (_, _) => clicks++;
        scene.OnLostFocus(EventArgs.Empty); scene.OnGotFocus(EventArgs.Empty);
        scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse)
            { X = 20, Y = 20, PointerId = 1, Button = MouseButton.Left });
        scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse)
            { X = 20, Y = 20, PointerId = 1, Button = MouseButton.Left });
        Assert.AreEqual(1, clicks);
        Assert.AreSame(visible, scene.FocusedElement);
        Assert.AreEqual(300d, viewer.VerticalOffset);
        Assert.AreEqual(0, changes);
    }

    [TestMethod]
    public void ExplicitFocusRequestWhileInactiveStillRevealsThePendingTarget()
    {
        using var scene = new DrawingScene(null);
        using var content = new DrawingStack { Height = 800 };
        using var first = new DrawingButton { Height = 40 };
        using var spacer = new DrawingBorder { Height = 260 };
        using var second = new DrawingButton { Height = 40 };
        using var viewer = new DrawingScrollViewer { Content = content };
        content.Children.Add(first); content.Children.Add(spacer); content.Children.Add(second);
        scene.Children.Add(viewer); scene.Arrange(new Rect(0, 0, 200, 100));
        viewer.Arrange(new Rect(0, 0, 200, 100));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); scene.OnLostFocus(EventArgs.Empty);
        Assert.IsTrue(second.Focus());
        Assert.AreEqual(240d, viewer.VerticalOffset);
        var changes = 0; viewer.ScrollChanged += (_, _) => changes++;
        scene.OnGotFocus(EventArgs.Empty);
        Assert.AreSame(second, scene.FocusedElement);
        Assert.IsTrue(second.IsFocused);
        Assert.AreEqual(240d, viewer.VerticalOffset);
        Assert.AreEqual(0, changes);
    }

    [TestMethod]
    public void NativeFocusDoesNotRevealVirtualizedOverscanRows()
    {
        using var scene = new DrawingScene(null);
        using var items = new DrawingVirtualizingItemsControl
        {
            ItemsSource = Enumerable.Range(0, 1000).ToArray(),
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingButton { Height = 20 })
        };
        using var viewer = new DrawingScrollViewer { Items = items, ItemExtent = 20, Overscan = 1 };
        scene.Children.Add(viewer); scene.Arrange(new Rect(0, 0, 200, 100));
        viewer.Arrange(new Rect(0, 0, 200, 100)); scene.OnLoaded();
        viewer.ScrollTo(1000);
        var changes = 0; viewer.ScrollChanged += (_, _) => changes++;
        scene.OnGotFocus(EventArgs.Empty);
        var original = scene.FocusedElement;
        Assert.IsNotNull(original);
        Assert.AreEqual(1000d, viewer.VerticalOffset);
        Assert.AreEqual(0, changes);
        scene.OnLostFocus(EventArgs.Empty); scene.OnGotFocus(EventArgs.Empty);
        Assert.AreSame(original, scene.FocusedElement);
        Assert.AreEqual(1000d, viewer.VerticalOffset);
        Assert.AreEqual(0, changes);

        // Recycling the old branch must not restore an unmounted/disposed target.
        scene.OnLostFocus(EventArgs.Empty); viewer.ScrollTo(1600);
        changes = 0;
        scene.OnGotFocus(EventArgs.Empty); scene.UpdateLayout();
        Assert.IsNotNull(scene.FocusedElement);
        Assert.IsFalse(scene.FocusedElement.IsDisposed);
        Assert.AreEqual(1600d, viewer.VerticalOffset);
        Assert.AreEqual(0, changes);
    }

    [TestMethod]
    public void NativeFocusRestorationDoesNotMoveEitherNestedViewport()
    {
        using var scene = new DrawingScene(null);
        using var outerContent = new DrawingStack { Height = 800 };
        using var innerContent = new DrawingStack { Height = 600 };
        using var outer = new DrawingScrollViewer { Content = outerContent };
        using var inner = new DrawingScrollViewer { Content = innerContent, Height = 100 };
        using var outerSpacer = new DrawingBorder { Height = 200 };
        using var innerSpacer = new DrawingBorder { Height = 400 };
        using var button = new DrawingButton { Height = 40 };
        innerContent.Children.Add(innerSpacer); innerContent.Children.Add(button);
        outerContent.Children.Add(outerSpacer); outerContent.Children.Add(inner); scene.Children.Add(outer);
        scene.Arrange(new Rect(0, 0, 200, 100)); outer.Arrange(new Rect(0, 0, 200, 100));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        button.Focus();
        inner.ScrollTo(20); outer.ScrollTo(50);
        var changes = 0; inner.ScrollChanged += (_, _) => changes++; outer.ScrollChanged += (_, _) => changes++;
        scene.OnLostFocus(EventArgs.Empty); scene.OnGotFocus(EventArgs.Empty); scene.UpdateLayout();
        Assert.AreSame(button, scene.FocusedElement);
        Assert.AreEqual(20d, inner.VerticalOffset); Assert.AreEqual(50d, outer.VerticalOffset);
        Assert.AreEqual(0, changes);
        button.Focus();
        Assert.AreEqual(340d, inner.VerticalOffset); Assert.AreEqual(200d, outer.VerticalOffset);
    }
}
