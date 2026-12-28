using System.Collections.ObjectModel;
using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class TabKeyboardFocusTests
{
    private static DrawingTabStripPresenter Mount(DrawingScene scene, DrawingTabControl tabs, params DrawingElement[] others)
    {
        var stack = new DrawingStack(); stack.Children.Add(tabs); foreach (var item in others) stack.Children.Add(item);
        scene.Content = stack; scene.OnLoaded(); scene.Arrange(new Rect(0, 0, 1000, 700)); scene.OnGotFocus(EventArgs.Empty);
        var strip = tabs.TemplateNameScope!.Get<DrawingTabStripPresenter>("PART_TabStrip");
        foreach (var header in strip.Children.OfType<DrawingTabHeader>()) header.ApplyTemplate();
        return strip;
    }

    [TestMethod, DataRow(Dock.Top, false), DataRow(Dock.Bottom, false), DataRow(Dock.Left, false), DataRow(Dock.Right, false),
     DataRow(Dock.Top, true), DataRow(Dock.Bottom, true), DataRow(Dock.Left, true), DataRow(Dock.Right, true)]
    public void HeaderNavigationUsesPlacementAxisRtlAndSkipsDisabled(Dock placement, bool rtl)
    {
        using var scene = new DrawingScene { AnimationsEnabled = false, FlowDirection = rtl ? DrawingFlowDirection.RightToLeft : DrawingFlowDirection.LeftToRight };
        using var styles = AntDesignStyles.Attach(scene);
        using var tabs = new DrawingTabControl { ItemsSource = new[] { "A", "Disabled", "C" }, ItemEnabledSelector = item => !Equals(item, "Disabled"), TabStripPlacement = placement };
        var strip = Mount(scene, tabs); strip.Children[0].Focus();
        var horizontal = placement is Dock.Top or Dock.Bottom;
        scene.OnKeyDown(new(horizontal ? rtl ? Key.Left : Key.Right : Key.Down)); Assert.AreEqual(2, tabs.SelectedIndex);
        Assert.AreSame(strip.Children[2], scene.FocusedElement);
        scene.OnKeyDown(new(horizontal ? Key.Down : Key.Right)); Assert.AreEqual(2, tabs.SelectedIndex);
        scene.OnKeyDown(new(Key.Home)); Assert.AreEqual(0, tabs.SelectedIndex);
        scene.OnKeyDown(new(horizontal ? rtl ? Key.Right : Key.Left : Key.Up)); Assert.AreEqual(2, tabs.SelectedIndex, "Arrow navigation wraps.");
        scene.OnKeyDown(new(Key.Home, ModifierKeys.Ctrl)); Assert.AreEqual(2, tabs.SelectedIndex);
    }

    [TestMethod]
    public void ContentArrowsStayInContentAndShortcutsRespectCompositionAndModifiers()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var body = new DrawingButton(); using var first = new DrawingTabItem { Header = "A", Content = body };
        using var second = new DrawingTabItem { Header = "B", Content = "Second" };
        var source = new ObservableCollection<DrawingTabItem> { first, second };
        using var tabs = new DrawingTabControl { ItemsSource = source, IsTabCloseEnabled = true };
        Mount(scene, tabs); body.Focus(); scene.OnKeyDown(new(Key.Right)); scene.OnKeyDown(new(Key.End)); Assert.AreEqual(0, tabs.SelectedIndex); Assert.AreSame(body, scene.FocusedElement);
        scene.OnKeyDown(new(Key.Tab, ModifierKeys.Ctrl) { IsComposing = true }); Assert.AreEqual(0, tabs.SelectedIndex);
        scene.OnKeyDown(new(Key.W, ModifierKeys.Ctrl | ModifierKeys.Alt)); Assert.AreEqual(2, source.Count);
        scene.OnKeyDown(new(Key.Tab, ModifierKeys.Ctrl)); Assert.AreEqual(1, tabs.SelectedIndex); Assert.IsTrue(DrawingFocus.IsFocusWithin(tabs));
        scene.OnKeyDown(new(Key.Tab, ModifierKeys.Ctrl | ModifierKeys.Shift)); Assert.AreEqual(0, tabs.SelectedIndex);
        body.Focus(); scene.OnKeyDown(new(Key.W, ModifierKeys.Ctrl, true)); Assert.AreEqual(2, source.Count);
        scene.OnKeyDown(new(Key.W, ModifierKeys.Ctrl)); Assert.AreEqual(1, source.Count); Assert.AreSame(second, tabs.SelectedItem); Assert.IsTrue(DrawingFocus.IsFocusWithin(tabs));
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void ClosingSelectedPageChoosesEnabledNeighborAndRemovingFocusedPageKeepsFocusInTabs(bool externalRemoval)
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var content = new DrawingButton(); using var a = new DrawingTabItem { Header = "A", Content = content };
        using var disabled = new DrawingTabItem { Header = "Disabled", IsEnabled = false };
        using var c = new DrawingTabItem { Header = "C", Content = new DrawingButton() };
        using var outside = new DrawingButton(); var source = new ObservableCollection<DrawingTabItem> { a, disabled, c };
        using var tabs = new DrawingTabControl { ItemsSource = source, IsTabCloseEnabled = true };
        var strip = Mount(scene, tabs, outside); content.Focus();
        if (externalRemoval) source.RemoveAt(0); else Assert.IsTrue(tabs.CloseTab(0));
        Assert.AreSame(c, tabs.SelectedItem);
        Assert.IsTrue(DrawingFocus.IsFocusWithin(tabs)); Assert.IsFalse(content.IsDisposed);
        outside.Focus(); Assert.IsTrue(tabs.CloseTab(0)); Assert.AreSame(outside, scene.FocusedElement);
        ((DrawingButton)c.Content!).Focus(); source.Remove(c); Assert.AreEqual(-1, tabs.SelectedIndex); Assert.IsTrue(DrawingFocus.IsFocusWithin(tabs));
    }

    [TestMethod]
    public void HeaderCloseCanBeCancelledAndRetiredHeadersCannotHandleKeys()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var tabs = new DrawingTabControl { ItemsSource = new ObservableCollection<string> { "A", "B" }, IsTabCloseEnabled = true };
        var strip = Mount(scene, tabs); var first = (DrawingTabHeader)strip.Children[0]; first.Focus();
        var cancel = true; var requests = 0; tabs.TabClosing += (_, args) => { requests++; args.Cancel = cancel; };
        scene.OnKeyDown(new(Key.W, ModifierKeys.Ctrl)); Assert.AreEqual(2, tabs.SemanticItemCount); Assert.AreSame(first, scene.FocusedElement);
        Assert.AreEqual(1, requests, "Cancellation must not bubble into a second close request.");
        cancel = false; scene.OnKeyDown(new(Key.W, ModifierKeys.Ctrl)); Assert.IsTrue(first.IsDisposed); Assert.AreSame(strip.Children[0], scene.FocusedElement);
        first.OnKeyDown(new(Key.W, ModifierKeys.Ctrl)); Assert.AreEqual(1, tabs.SemanticItemCount);
    }

    [TestMethod]
    public void TabEntersSelectedHeaderThenPageWithoutVisitingOtherHeadersOrCloseButtons()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var editor = new DrawingTextBox(); using var a = new DrawingTabItem { Header = "A", Content = editor };
        using var b = new DrawingTabItem { Header = "B" }; using var tabs = new DrawingTabControl { ItemsSource = new[] { a, b }, IsTabCloseEnabled = true };
        var strip = Mount(scene, tabs); scene.OnKeyDown(new(Key.Tab)); Assert.AreSame(editor, scene.FocusedElement);
        scene.OnKeyDown(new(Key.Tab, ModifierKeys.Shift)); Assert.AreSame(strip.Children[0], scene.FocusedElement);
        Assert.IsFalse(((IDrawingTabStop)tabs).IsTabStop); Assert.IsFalse(((IDrawingTabStop)strip.Children[1]).IsTabStop);
    }

    [TestMethod]
    public void HiddenTabsAreSkippedAndIndependentTemplateSupportsKeyboardClose()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var a = new DrawingTabItem { Header = "A" }; using var hidden = new DrawingTabItem { Header = "Hidden", IsVisible = false };
        using var c = new DrawingTabItem { Header = "C" };
        using var tabs = new DrawingTabControl { Theme = null, ItemsSource = new ObservableCollection<DrawingTabItem> { a, hidden, c }, IsTabCloseEnabled = true,
            Template = new DrawingControlTemplate(_ => new DrawingTabStripPresenter { Theme = null }, context => context.RegisterName("PART_TabStrip", context.Root)) };
        var strip = Mount(scene, tabs); strip.Children[0].Focus();
        Assert.IsFalse(strip.Children[1].IsVisible); scene.OnKeyDown(new(Key.Right)); Assert.AreEqual(2, tabs.SelectedIndex);
        scene.OnKeyDown(new(Key.W, ModifierKeys.Ctrl)); Assert.AreSame(a, tabs.SelectedItem); Assert.AreSame(strip.Children[0], scene.FocusedElement);
        a.IsVisible = false; Assert.IsTrue(((IDrawingTabStop)tabs).IsTabStop, "Unavailable selected header must leave a host focus fallback.");
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void KeyboardSwitchAndCloseBudget()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var tabs = new DrawingTabControl { ItemsSource = new ObservableCollection<string>(Enumerable.Range(0, 40).Select(i => "Page " + i)), IsTabCloseEnabled = true };
        Mount(scene, tabs); tabs.Focus(); var bytes = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
        for (var i = 0; i < 100; i++) scene.OnKeyDown(new(Key.Tab, ModifierKeys.Ctrl));
        for (var i = 0; i < 10; i++) scene.OnKeyDown(new(Key.W, ModifierKeys.Ctrl));
        watch.Stop(); bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Console.WriteLine($"Tabs 40 pages, 100 Ctrl+Tab + 10 Ctrl+W, 1000x700 arranged scene, no drawing, motion disabled: {watch.Elapsed.TotalMilliseconds:F3} ms, {bytes} B");
        Assert.IsLessThan(5000d, watch.Elapsed.TotalMilliseconds); Assert.IsLessThan(100L * 1024 * 1024, bytes);
    }
}
