using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class ToolBarSplitKeyboardTests
{
    private static void Mount(DrawingScene scene, DrawingElement control)
    { scene.Content = control; scene.OnLoaded(); scene.Arrange(new Rect(0, 0, 1000, 700)); scene.OnGotFocus(EventArgs.Empty); scene.UpdateLayout(); }
    [TestMethod]
    public void ToolbarHonorsReservedKeysModifiersRepeatAndRestoresOverflowFocus()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var bar = new DrawingToolBar { Width = 240, Height = 44 };
        for (var i = 0; i < 6; i++) bar.Items.Add(new DrawingButton { Content = "Command " + i, Width = 90 });
        Mount(scene, bar); bar.Items[0].Focus();
        scene.OnKeyDown(new(Key.F4, ModifierKeys.Alt)); Assert.IsFalse(bar.IsOverflowOpen);
        scene.OnKeyDown(new(Key.F4) { IsTextInputReserved = true }); Assert.IsFalse(bar.IsOverflowOpen);
        scene.OnKeyDown(new(Key.Right) { IsTextInputReserved = true }); Assert.AreSame(bar.Items[0], scene.FocusedElement);
        scene.OnKeyDown(new(Key.F4)); Assert.IsTrue(bar.IsOverflowOpen);
        var repeat = new KeyEventArgs(Key.F4, ModifierKeys.None, true); scene.OnKeyDown(repeat); Assert.IsTrue(bar.IsOverflowOpen);
        scene.OnKeyDown(new(Key.Escape)); Assert.IsFalse(bar.IsOverflowOpen); Assert.IsTrue(DrawingFocus.IsFocusWithin(bar));
    }
    [TestMethod]
    public void KeyboardOpenedOverflowAndChildMenuCloseOneLevelPerEscapePress()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var bar = new DrawingToolBar { Width = 240, Height = 44 };
        using var first = new DrawingButton { Content = "Search", Width = 90 };
        using var menu = new DrawingMenuFlyout();
        using var command = new DrawingMenuItem { Content = "Navigate" };
        menu.Items.Add(command);
        using var group = new DrawingButton { Content = "Navigation", Width = 90, Flyout = menu };
        DrawingToolBar.SetOverflowMode(group, DrawingToolBarOverflowMode.Always);
        bar.Items.Add(first); bar.Items.Add(group);
        Mount(scene, bar); Assert.IsTrue(first.Focus());
        for (var cycle = 0; cycle < 3; cycle++)
        {
            scene.OnKeyDown(new(Key.F4)); scene.OnKeyUp(new(Key.F4)); scene.UpdateLayout();
            Assert.IsTrue(bar.IsOverflowOpen); Assert.AreSame(group, scene.FocusedElement);
            scene.OnKeyDown(new(Key.Down)); scene.OnKeyUp(new(Key.Down)); scene.UpdateLayout();
            Assert.IsTrue(menu.IsOpen); Assert.AreSame(command, scene.FocusedElement);
            scene.OnKeyDown(new(Key.Escape));
            Assert.IsFalse(menu.IsOpen); Assert.IsTrue(bar.IsOverflowOpen); Assert.AreSame(group, scene.FocusedElement);
            scene.OnKeyDown(new(Key.Escape, ModifierKeys.None, true));
            Assert.IsTrue(bar.IsOverflowOpen, "Holding Escape must not dismiss a second layer.");
            scene.OnKeyUp(new(Key.Escape));
            scene.OnKeyDown(new(Key.Escape)); scene.OnKeyUp(new(Key.Escape));
            Assert.IsFalse(bar.IsOverflowOpen); Assert.AreSame(first, scene.FocusedElement);
        }
    }
    [TestMethod]
    public void SplitExpansionKeepsPrimaryCommandSeparateAndReturnsSecondaryFocus()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        var calls = 0; using var item = new DrawingButton { Content = "Item" };
        using var flyout = new DrawingFlyout { Content = item };
        using var split = new DrawingSplitButton { Width = 220, Height = 44, Content = "Primary", Command = new Command(() => calls++), DropDownFlyout = flyout };
        Mount(scene, split); var secondary = split.TemplateNameScope!.Get<DrawingButton>("PART_SecondaryButton"); secondary.Focus();
        scene.OnKeyDown(new(Key.F4) { IsTextInputReserved = true }); Assert.IsFalse(flyout.IsOpen);
        Assert.IsTrue(split.SetSemanticExpanded(true)); Assert.AreEqual(DrawingSemanticExpansionState.Expanded, split.SemanticExpansionState); Assert.AreEqual(0, calls);
        Assert.IsTrue(split.SetSemanticExpanded(false)); Assert.AreSame(secondary, scene.FocusedElement);
        split.IsEnabled = false; Assert.IsFalse(split.SetSemanticExpanded(true)); Assert.AreEqual(0, calls);
    }
    [TestMethod]
    public void SplitNativePartsKeepCommandAndMenuEnablementIndependent()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var menu = new DrawingMenuFlyout();
        using var item = new DrawingMenuItem { Header = "Action" };
        menu.Items.Add(item);
        var calls = 0;
        using var split = new DrawingToggleSplitButton { Width = 220, Height = 44, Content = "Primary",
            Command = new Command(() => calls++, () => false), DropDownFlyout = menu };
        Mount(scene, split);
        var secondary = split.TemplateNameScope!.Get<DrawingButton>("PART_SecondaryButton");
        Assert.IsFalse(split.InvokeSemantic());
        Assert.IsFalse(split.IsChecked);
        Assert.IsTrue(secondary.IsInputEnabled);
        Assert.IsTrue(secondary.Focus());
        Assert.IsTrue(secondary.InvokeSemantic());
        Assert.IsTrue(menu.IsOpen);
        scene.OnKeyDown(new(Key.Escape));
        Assert.IsFalse(menu.IsOpen);
        Assert.AreSame(secondary, scene.FocusedElement);
        split.IsDropDownEnabled = false;
        scene.UpdateLayout();
        Assert.IsFalse(secondary.IsInputEnabled);
        Assert.IsFalse(split.OpenDropDown());
        split.Command = new Command(() => calls++);
        Assert.IsTrue(split.InvokeSemantic());
        Assert.IsTrue(split.IsChecked);
        Assert.AreEqual(1, calls);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void SplitKeyboardAndPopupBudget()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var flyout = new DrawingFlyout { Content = new DrawingButton { Content = "Item" } };
        using var split = new DrawingSplitButton { Width = 220, Height = 44, DropDownFlyout = flyout }; Mount(scene, split); split.Focus();
        var bytes = GC.GetAllocatedBytesForCurrentThread(); var timer = Stopwatch.StartNew();
        for (var i = 0; i < 50; i++) { scene.OnKeyDown(new(Key.F4)); scene.OnKeyDown(new(Key.Escape)); scene.OnKeyUp(new(Key.Escape)); }
        timer.Stop(); bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Console.WriteLine($"SplitButton 50 open/Escape cycles, 1000x700 scene, no drawing: {timer.Elapsed.TotalMilliseconds:F3} ms, {bytes} B");
        Assert.IsLessThan(5000d, timer.Elapsed.TotalMilliseconds); Assert.IsLessThan(100L * 1024 * 1024, bytes);
    }
}
