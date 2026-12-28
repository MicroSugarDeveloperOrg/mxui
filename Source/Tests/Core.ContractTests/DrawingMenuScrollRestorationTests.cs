using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingMenuScrollRestorationTests
{
    [TestMethod]
    [DataRow(true, PointerDeviceType.Touch)]
    [DataRow(true, PointerDeviceType.Mouse)]
    [DataRow(false, PointerDeviceType.Touch)]
    [DataRow(false, PointerDeviceType.Mouse)]
    public void NavigationActivationPreservesManualScroll(bool collapsed, PointerDeviceType device)
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var menu = new DrawingMenu { Mode = DrawingMenuMode.Inline, IsInlineCollapsed = collapsed, IsNavigationEnabled = true };
        using var group = new DrawingMenuItem { IsGroupHeader = true, Header = "Group" };
        var items = Enumerable.Range(0, 30).Select(i => new DrawingMenuItem { Header = $"Page {i}", Key = i, Height = 40 }).ToArray();
        foreach (var item in items) group.Items.Add(item);
        menu.Items.Add(group);
        using var viewer = new DrawingScrollViewer { Content = menu };
        scene.Children.Add(viewer);
        scene.Arrange(new Rect(0, 0, 600, 400)); viewer.Measure(240, 200); viewer.Arrange(new Rect(0, 0, 240, 200));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); items[0].Focus(); viewer.ScrollTo(280);
        var target = items[8]; var point = new Point(target.LayoutRect.Width / 2, target.LayoutRect.Height / 2);
        for (IDrawingElement? node = target; node is not null; node = node.VisualParent)
        {
            point = DrawingPresentation.GetTransform(node).TransformPoint(point);
            point = new Point(point.X + node.LayoutRect.X, point.Y + node.LayoutRect.Y);
        }
        Assert.IsTrue(point.Y >= 0 && point.Y < 200, "The tapped item must be visible in the scrolled viewport.");
        var changes = 0; viewer.ScrollChanged += (_, _) => changes++;
        scene.OnPointerPressed(new(PointerPhase.Pressed, device) { X = point.X, Y = point.Y, PointerId = 1, Button = MouseButton.Left });
        scene.OnPointerReleased(new(PointerPhase.Released, device) { X = point.X, Y = point.Y, PointerId = 1, Button = MouseButton.Left });
        Assert.AreEqual(8, menu.SelectedKey);
        Assert.AreEqual(280d, viewer.VerticalOffset);
        Assert.AreEqual(0, changes, "Closing navigation must not reveal the already focused, offscreen item.");
        // Deliberate keyboard/programmatic focus remains a request to reveal.
        items[0].Focus(); Assert.IsTrue(viewer.VerticalOffset < 280);
        foreach (var item in items) item.Dispose();
    }
    [TestMethod]
    public void ClosingASecondHeadersPopupReturnsToThatHeader()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var menu = new DrawingMenu();
        using var first = new DrawingMenuItem { Header = "First" };
        using var second = new DrawingMenuItem { Header = "Second" };
        using var action = new DrawingMenuItem { Header = "Run" };
        second.Items.Add(action); menu.Items.Add(first); menu.Items.Add(second); scene.Children.Add(menu);
        scene.Arrange(new Rect(0, 0, 1000, 700)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        second.Focus(); second.OpenSubMenu(); Assert.AreSame(action, scene.FocusedElement);
        action.OnClick(new ClickEventArgs(isKeyboardOriginated: true));
        Assert.IsFalse(second.IsSubMenuOpen); Assert.AreSame(second, scene.FocusedElement);
    }

    [TestMethod]
    public void ClosingAnAlreadyFocusedHeaderDoesNotRevealItAgain()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var menu = new DrawingMenu { Mode = DrawingMenuMode.Inline, IsInlineCollapsed = true };
        using var first = new DrawingMenuItem { Header = "First", Height = 40 };
        menu.Items.Add(first);
        for (var i = 0; i < 20; i++) menu.Items.Add(new DrawingMenuItem { Header = $"Item {i}", Height = 40 });
        using var viewer = new DrawingScrollViewer { Content = menu }; scene.Children.Add(viewer);
        scene.Arrange(new Rect(0, 0, 600, 400)); viewer.Measure(240, 200); viewer.Arrange(new Rect(0, 0, 240, 200));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); first.Focus(); viewer.ScrollTo(280);
        menu.Close(); Assert.AreSame(first, scene.FocusedElement); Assert.AreEqual(280d, viewer.VerticalOffset);
        first.Focus(); Assert.IsTrue(viewer.VerticalOffset < 280);
        foreach (var item in menu.Items.ToArray()) item.Dispose();
    }

}
