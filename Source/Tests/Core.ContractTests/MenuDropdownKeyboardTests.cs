using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class MenuDropdownKeyboardTests
{
    private static void Mount(DrawingScene scene, params DrawingElement[] items)
    {
        var stack = new DrawingStack { Spacing = 8 }; foreach (var item in items) stack.Children.Add(item);
        scene.Content = stack; scene.Arrange(new Rect(0, 0, 1000, 700)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
    }

    [TestMethod, DataRow(DrawingMenuMode.Horizontal), DataRow(DrawingMenuMode.Vertical), DataRow(DrawingMenuMode.Inline)]
    public void NavigationSkipsDisabledHiddenUnfocusableAndGroupHeaders(DrawingMenuMode mode)
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var menu = new DrawingMenu { Mode = mode };
        var first = new DrawingMenuItem { Header = "First" }; var last = new DrawingMenuItem { Header = "Last" };
        var group = new DrawingMenuItem { Header = "Group", IsGroupHeader = true };
        group.Items.Add(new DrawingMenuItem { Header = "Disabled", IsEnabled = false });
        group.Items.Add(new DrawingMenuItem { Header = "Hidden", IsVisible = false });
        group.Items.Add(new DrawingMenuItem { Header = "No focus", Focusable = false });
        group.Items.Add(last); menu.Items.Add(first); menu.Items.Add(group);
        Mount(scene, menu); first.Focus();
        scene.OnKeyDown(new(mode == DrawingMenuMode.Horizontal ? Key.Right : Key.Down)); Assert.AreSame(last, scene.FocusedElement);
        scene.OnKeyDown(new(Key.Home)); Assert.AreSame(first, scene.FocusedElement);
        scene.OnKeyDown(new(Key.End)); Assert.AreSame(last, scene.FocusedElement);
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void DropdownArrowOpeningSelectsEdgeAndEscapeReturnsToTrigger(bool last)
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var trigger = new DrawingButton { Content = "Dropdown" };
        using var menu = new DrawingMenuFlyout();
        var first = new DrawingMenuItem { Header = "First" }; var final = new DrawingMenuItem { Header = "Last" };
        menu.Items.Add(new DrawingMenuItem { Header = "Disabled", IsEnabled = false }); menu.Items.Add(first);
        menu.Items.Add(new DrawingMenuItem { Header = "No focus", Focusable = false }); menu.Items.Add(final);
        Mount(scene, trigger); using var lease = menu.AttachTrigger(trigger, DrawingDropdownTrigger.Hover); trigger.Focus();
        scene.OnKeyDown(new(last ? Key.Up : Key.Down)); Assert.IsTrue(menu.IsOpen); Assert.AreSame(last ? final : first, scene.FocusedElement);
        scene.OnKeyDown(new(Key.Escape)); Assert.IsFalse(menu.IsOpen); Assert.AreSame(trigger, scene.FocusedElement); scene.OnKeyUp(new(Key.Escape));
        scene.OnKeyDown(new(Key.Down) { IsComposing = true }); Assert.IsFalse(menu.IsOpen);
        scene.OnKeyDown(new(Key.Down, ModifierKeys.Ctrl)); Assert.IsFalse(menu.IsOpen);
        scene.OnKeyDown(new(Key.Down, isRepeat: true)); Assert.IsFalse(menu.IsOpen);
        lease.Dispose(); scene.OnKeyDown(new(Key.Down)); Assert.IsFalse(menu.IsOpen);
    }

    [TestMethod]
    public void ClosingUnfocusedMenuDoesNotStealFocusAndCommandRunsAfterRestore()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var before = new DrawingButton(); using var other = new DrawingButton(); using var menu = new DrawingMenu();
        var top = new DrawingMenuItem { Header = "File" }; var action = new DrawingMenuItem { Header = "Run" }; top.Items.Add(action); menu.Items.Add(top);
        Mount(scene, before, menu, other); before.Focus(); scene.OnKeyDown(new(Key.F10)); scene.OnKeyDown(new(Key.Down));
        other.Focus(); menu.Close(); Assert.AreSame(other, scene.FocusedElement);
        before.Focus(); scene.OnKeyDown(new(Key.F10)); scene.OnKeyDown(new(Key.Down));
        var invoked = false; action.Command = new Command(() => { invoked = true; Assert.AreSame(before, scene.FocusedElement); });
        action.OnClick(); Assert.IsTrue(invoked);
    }

    [TestMethod]
    public void TabLeavesWholeMenuInBothDirectionsEvenFromSubmenu()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var before = new DrawingButton(); using var after = new DrawingButton(); using var menu = new DrawingMenu();
        var top = new DrawingMenuItem { Header = "File" }; top.Items.Add(new DrawingMenuItem { Header = "Run" });
        menu.Items.Add(top); menu.Items.Add(new DrawingMenuItem { Header = "Other" });
        Mount(scene, before, menu, after); before.Focus(); scene.OnKeyDown(new(Key.Tab)); Assert.AreSame(top, scene.FocusedElement);
        scene.OnKeyDown(new(Key.Tab)); Assert.AreSame(after, scene.FocusedElement);
        scene.OnKeyDown(new(Key.Tab, ModifierKeys.Shift)); Assert.IsTrue(DrawingFocus.IsFocusWithin(menu));
        scene.OnKeyDown(new(Key.Tab, ModifierKeys.Shift)); Assert.AreSame(before, scene.FocusedElement);
        scene.OnKeyDown(new(Key.F10)); scene.OnKeyDown(new(Key.Down)); Assert.IsTrue(top.IsSubMenuOpen);
        scene.OnKeyDown(new(Key.Tab)); Assert.IsFalse(top.IsSubMenuOpen); Assert.AreSame(after, scene.FocusedElement);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ForwardedPopupTabUsesTheMenuScopeDespiteRestoredFocusInAnotherMenu(bool reverse)
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var navigation = new DrawingMenu();
        using var menu = new DrawingMenu();
        using var before = new DrawingButton { Content = "Before" };
        using var after = new DrawingButton { Content = "After" };
        var navigationHeader = new DrawingMenuItem { Header = "Navigation" };
        navigation.Items.Add(navigationHeader);
        var header = new DrawingMenuItem { Header = "File" };
        var leaf = new DrawingMenuItem { Header = "Run" };
        header.Items.Add(leaf);
        menu.Items.Add(header);
        Mount(scene, navigation, before, menu, after);
        navigationHeader.Focus();
        Assert.AreSame(navigationHeader, scene.FocusedElement);

        var tab = new KeyEventArgs(Key.Tab, reverse ? ModifierKeys.Shift : ModifierKeys.None);
        scene.ForwardPopupTab(tab, leaf);

        Assert.IsTrue(tab.Handled);
        Assert.AreSame(reverse ? before : after, scene.FocusedElement);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EnterOnFocusedHeaderActivatesTheDeepestOpenPopupItem(bool nested)
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var menu = new DrawingMenu();
        var top = new DrawingMenuItem { Header = "File" };
        var branch = new DrawingMenuItem { Header = "Export" };
        var invoked = 0;
        var item = new DrawingMenuItem { Header = "Run", Command = new Command(() => invoked++) };
        var target = nested ? branch : top;
        target.Items.Add(new DrawingMenuItem { Header = "Disabled", IsEnabled = false });
        target.Items.Add(item);
        if (nested) top.Items.Add(branch);
        menu.Items.Add(top);
        Mount(scene, menu);
        top.Focus();
        scene.OnKeyDown(new(Key.Down));
        if (nested) scene.OnKeyDown(new(Key.Right));
        Assert.IsTrue(target.IsSubMenuOpen);
        Assert.IsTrue(scene.RestoreLogicalFocus(top));

        var enter = new KeyEventArgs(Key.Return);
        scene.OnKeyDown(enter);

        Assert.IsTrue(enter.Handled);
        Assert.AreEqual(1, invoked);
        Assert.IsFalse(top.IsSubMenuOpen);
        Assert.IsFalse(branch.IsSubMenuOpen);
    }

    [TestMethod]
    public void ButtonFlyoutArrowOpensWithoutInvokingPrimaryCommand()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var menu = new DrawingMenuFlyout(); var first = new DrawingMenuItem { Header = "First" }; var last = new DrawingMenuItem { Header = "Last" };
        menu.Items.Add(first); menu.Items.Add(last); var invocations = 0;
        using var button = new DrawingButton { Flyout = menu, Command = new Command(() => invocations++) };
        Mount(scene, button); button.Focus(); scene.OnKeyDown(new(Key.Up)); Assert.AreSame(last, scene.FocusedElement);
        Assert.AreEqual(0, invocations); scene.OnKeyDown(new(Key.Escape)); scene.OnKeyUp(new(Key.Escape)); Assert.AreSame(button, scene.FocusedElement);
    }

    [TestMethod]
    public void MenuTabInsideDrawerLeavesMenuButStaysInsideDrawer()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var anchor = new DrawingButton(); Mount(scene, anchor); anchor.Focus();
        using var menu = new DrawingMenu(); var top = new DrawingMenuItem { Header = "File" }; top.Items.Add(new DrawingMenuItem { Header = "Run" }); menu.Items.Add(top);
        using var after = new DrawingButton(); using var content = new DrawingStack(); content.Children.Add(menu); content.Children.Add(after);
        using var drawer = new DrawingDrawer { Content = content }; Assert.IsTrue(drawer.Show(anchor)); top.Focus(); scene.OnKeyDown(new(Key.Down));
        scene.OnKeyDown(new(Key.Tab)); Assert.AreSame(after, scene.FocusedElement); Assert.IsTrue(drawer.IsOpen);
    }

    [TestMethod]
    public void SplitButtonCompositionAndModifiedFunctionKeyDoNotOpenMenu()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var menu = new DrawingMenuFlyout(); menu.Items.Add(new DrawingMenuItem { Header = "Run" });
        using var button = new DrawingSplitButton { DropDownFlyout = menu }; Mount(scene, button); button.Focus();
        scene.OnKeyDown(new(Key.F4) { IsComposing = true }); Assert.IsFalse(menu.IsOpen);
        scene.OnKeyDown(new(Key.F4, ModifierKeys.Ctrl)); Assert.IsFalse(menu.IsOpen);
        scene.OnKeyDown(new(Key.F4, isRepeat: true)); Assert.IsFalse(menu.IsOpen);
        scene.OnKeyDown(new(Key.F4)); Assert.IsTrue(menu.IsOpen);
        scene.OnKeyDown(new(Key.Escape)); Assert.AreSame(button, scene.FocusedElement);
    }

    [TestMethod]
    public void DropdownKeyboardWorksWithIndependentPresenterTemplate()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var button = new DrawingButton { Theme = null, Width = 160, Height = 32 };
        using var menu = new DrawingMenuFlyout { Theme = null,
            Template = new DrawingControlTemplate(_ => new DrawingMenuPresenter { Theme = null },
                context => context.RegisterName("PART_ItemsPresenter", context.Root)) };
        var first = new DrawingMenuItem { Theme = null, Header = "First", Width = 180, Height = 32 };
        var last = new DrawingMenuItem { Theme = null, Header = "Last", Width = 180, Height = 32 };
        menu.Items.Add(first); menu.Items.Add(last); Mount(scene, button);
        using var lease = menu.AttachTrigger(button); button.Focus();
        scene.OnKeyDown(new(Key.Down)); Assert.AreSame(first, scene.FocusedElement);
        scene.OnKeyDown(new(Key.End)); Assert.AreSame(last, scene.FocusedElement);
        scene.OnKeyDown(new(Key.Escape)); Assert.AreSame(button, scene.FocusedElement);
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void ContextMenuLogicalDirectionsRespectRtlAndCloseOneSubmenu(bool rtl)
    {
        using var scene = new DrawingScene { AnimationsEnabled = false, FlowDirection = rtl ? DrawingFlowDirection.RightToLeft : DrawingFlowDirection.LeftToRight };
        using var styles = AntDesignStyles.Attach(scene); using var anchor = new DrawingButton();
        using var menu = new DrawingMenuFlyout(); var branch = new DrawingMenuItem { Header = "Branch" }; var leaf = new DrawingMenuItem { Header = "Leaf" };
        branch.Items.Add(leaf); menu.Items.Add(branch); Mount(scene, anchor); anchor.Focus(); Assert.IsTrue(menu.ShowAt(anchor));
        scene.OnKeyDown(new(rtl ? Key.Left : Key.Right)); Assert.IsTrue(branch.IsSubMenuOpen); Assert.AreSame(leaf, scene.FocusedElement);
        scene.OnKeyDown(new(rtl ? Key.Right : Key.Left)); Assert.IsFalse(branch.IsSubMenuOpen); Assert.AreSame(branch, scene.FocusedElement); Assert.IsTrue(menu.IsOpen);
    }

    [TestMethod]
    public void DropdownTriggerDoesNotStealArrowKeysFromNestedEditor()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var target = new DrawingStack { Focusable = true }; using var editor = new DrawingTextBox { Text = "Input" };
        target.Children.Add(editor); using var menu = new DrawingMenuFlyout(); menu.Items.Add(new DrawingMenuItem { Header = "Run" });
        Mount(scene, target); using var lease = menu.AttachTrigger(target); editor.Focus(); scene.OnKeyDown(new(Key.Down)); Assert.IsFalse(menu.IsOpen);
    }

    [TestMethod]
    public void ContextDropdownOpensAtThePointerAndReleasesItsTrigger()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var target = new DrawingButton { Content = "Context dropdown", Width = 180 };
        using var menu = new DrawingMenuFlyout();
        menu.Items.Add(new DrawingMenuItem { Header = "Run" });
        Mount(scene, target);
        using var lease = menu.AttachTrigger(target, DrawingDropdownTrigger.ContextMenu);
        var bounds = DrawingVisualGeometry.GetBounds(scene, target)!.Value;
        var point = new Point(bounds.Left + 40, bounds.Top + 10);

        RightPress(scene, point);
        Assert.IsTrue(menu.IsOpen);
        Assert.AreSame(target, menu.PlacementTarget);
        Assert.AreEqual(new Point(40, 10), menu.PlacementAnchor);

        lease.Dispose();
        Assert.IsFalse(menu.IsOpen);
        RightPress(scene, point);
        Assert.IsFalse(menu.IsOpen);
    }

    [TestMethod]
    public void ContextMenuHostReceivesPointerOnItsPassiveContent()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var menu = new DrawingContextMenu();
        menu.Items.Add(new DrawingMenuItem { Header = "Run" });
        using var host = new DrawingBorder
        {
            Width = 240,
            Height = 140,
            ContextMenu = menu,
            Child = new DrawingTextBlock { Text = "Right-click this area", IsHitTestVisible = false }
        };
        Mount(scene, host);
        var bounds = DrawingVisualGeometry.GetBounds(scene, host)!.Value;
        var point = new Point(bounds.Left + 20, bounds.Bottom - 10);

        Assert.AreSame(host, scene.HitTest(point));
        RightPress(scene, point);
        Assert.IsTrue(menu.IsOpen);
        Assert.AreSame(host, menu.PlacementTarget);
    }

    private static void RightPress(DrawingScene scene, Point point) =>
        scene.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse)
        { X = point.X, Y = point.Y, PointerId = 1, Button = MouseButton.Right });

    [TestCategory("Performance")]
    [TestMethod]
    public void MenuKeyboardLifecycleBudget()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var trigger = new DrawingButton(); using var menu = new DrawingMenuFlyout();
        for (var i = 0; i < 40; i++) menu.Items.Add(new DrawingMenuItem { Header = "Action " + i, IsEnabled = i % 5 != 0 });
        Mount(scene, trigger); using var lease = menu.AttachTrigger(trigger); trigger.Focus();
        var bytes = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
        for (var i = 0; i < 20; i++) { scene.OnKeyDown(new(Key.Down)); scene.OnKeyDown(new(Key.End)); scene.OnKeyDown(new(Key.Home)); scene.OnKeyDown(new(Key.Escape)); scene.OnKeyUp(new(Key.Escape)); Assert.AreSame(trigger, scene.FocusedElement); }
        watch.Stop(); bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Console.WriteLine($"Dropdown 40 items, 20 keyboard open/end/home/escape cycles, 1000x700 arranged scene, no drawing, motion disabled: {watch.Elapsed.TotalMilliseconds:F3} ms, {bytes} B");
        Assert.IsLessThan(5000d, watch.Elapsed.TotalMilliseconds); Assert.IsLessThan(100L * 1024 * 1024, bytes);
    }
}
