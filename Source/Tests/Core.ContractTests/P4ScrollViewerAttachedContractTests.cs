using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4: attached ScrollViewer settings on a control configure the ScrollViewer in its template.</summary>
[TestClass]
public class P4ScrollViewerAttachedContractTests
{
    [TestMethod]
    public void HorizontalItemsScrollWithoutAnAttachedOptIn()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var list = new DrawingListBox
        {
            ItemsSource = Enumerable.Range(0, 100).ToArray(),
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingBorder { Width = 80, Height = 24 }),
            ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingVirtualizingStackPanel { Orientation = Orientation.Horizontal })
        };
        scene.Content = list;
        scene.OnLoaded();
        scene.Measure(300, 100);
        scene.Arrange(new Rect(0, 0, 300, 100));
        scene.UpdateLayout();
        var viewer = list.TemplateNameScope!.Get<DrawingListBoxPresenter>("PART_ItemsPresenter");
        viewer.ScrollTo(80, 0);
        Assert.AreEqual(80d, viewer.HorizontalOffset);
        DrawingScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        Assert.AreEqual(0d, viewer.HorizontalOffset);
    }

    [TestMethod]
    public void TreeAndSelectUseTheListViewportDefault()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var tree = new DrawingTreeView { ItemsSource = new[] { "one", "two" } };
        using var combo = new DrawingComboBox { ItemsSource = new[] { "one", "two" }, Height = 32 };
        var root = new DrawingStack();
        root.Children.Add(combo);
        root.Children.Add(tree);
        scene.Content = root;
        scene.OnLoaded();
        scene.Measure(400, 400);
        scene.Arrange(new Rect(0, 0, 400, 400));
        scene.UpdateLayout();
        combo.IsDropDownOpen = true;
        scene.UpdateLayout();
        foreach (var owner in new DrawingElement[] { tree, combo.DropDownList })
        {
            var viewer = DrawingTemplatedControl.EnumerateGeneratedTree(owner).OfType<DrawingListBoxPresenter>().First();
            Assert.AreEqual(ScrollBarVisibility.Auto, viewer.HorizontalScrollBarVisibility);
            DrawingScrollViewer.SetHorizontalScrollBarVisibility(owner, ScrollBarVisibility.Hidden);
            Assert.AreEqual(ScrollBarVisibility.Hidden, viewer.HorizontalScrollBarVisibility);
        }
    }

    [TestMethod]
    public void AttachedSettingsCompileOnAnyElement()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingListBox xmlns="urn:mxui:drawing" DrawingScrollViewer.HorizontalScrollBarVisibility="Disabled"
                DrawingScrollViewer.VerticalScrollBarVisibility="Visible" DrawingScrollViewer.AutoHideScrollBars="False" />
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
    }

    [TestMethod]
    public void TemplatedViewerFollowsTheControlsAttachedSettings()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var list = new DrawingListBox { ItemsSource = Enumerable.Range(0, 50).Select(i => "Item " + i).ToArray() };
        scene.Children.Add(list);
        scene.Arrange(new Rect(0, 0, 300, 400)); list.Arrange(new Rect(0, 0, 200, 200)); scene.OnLoaded(); scene.UpdateLayout();
        DrawingScrollViewer Viewer(DrawingElement owner) => DrawingTemplatedControl.EnumerateGeneratedTree(owner).OfType<DrawingScrollViewer>().First();
        var listViewer = Viewer(list); // the ListBox presenter is the template's ScrollViewer
        var defaultHorizontal = listViewer.HorizontalScrollBarVisibility;
        Assert.AreEqual(ScrollBarVisibility.Auto, defaultHorizontal);
        using var standalone = new DrawingScrollViewer();
        Assert.AreEqual(ScrollBarVisibility.Disabled, standalone.HorizontalScrollBarVisibility);

        DrawingScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        DrawingScrollViewer.SetAutoHideScrollBars(list, false);
        Assert.AreEqual(ScrollBarVisibility.Disabled, listViewer.HorizontalScrollBarVisibility);
        Assert.IsFalse(listViewer.AutoHideScrollBars);
        DrawingScrollViewer.SetVerticalScrollBarVisibility(list, ScrollBarVisibility.Hidden);
        Assert.AreEqual(ScrollBarVisibility.Hidden, listViewer.VerticalScrollBarVisibility);

        listViewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Visible;
        Assert.AreEqual(ScrollBarVisibility.Visible, listViewer.HorizontalScrollBarVisibility, "A value set on the viewer itself wins.");
        listViewer.ClearValue(DrawingScrollViewer.HorizontalScrollBarVisibilityProperty);
        Assert.AreEqual(ScrollBarVisibility.Disabled, listViewer.HorizontalScrollBarVisibility, "Clearing the viewer's own value returns to the control's setting.");

        list.ClearValue(DrawingScrollViewer.HorizontalScrollBarVisibilityProperty);
        Assert.AreEqual(defaultHorizontal, listViewer.HorizontalScrollBarVisibility, "Clearing the control's setting restores the theme value.");
    }

    [TestMethod]
    public void SnapChainingInertiaFocusAndDeferredSettingsReachTheTemplatedViewer()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var list = new DrawingListBox { ItemsSource = Enumerable.Range(0, 50).Select(i => "Item " + i).ToArray() };
        scene.Children.Add(list);
        scene.Arrange(new Rect(0, 0, 300, 400)); list.Arrange(new Rect(0, 0, 200, 200)); scene.OnLoaded(); scene.UpdateLayout();
        var viewer = DrawingTemplatedControl.EnumerateGeneratedTree(list).OfType<DrawingScrollViewer>().First();

        DrawingScrollViewer.SetVerticalSnapPointsType(list, SnapPointsType.MandatorySingle);
        DrawingScrollViewer.SetVerticalSnapPointsAlignment(list, SnapPointsAlignment.Center);
        DrawingScrollViewer.SetIsScrollChainingEnabled(list, false);
        DrawingScrollViewer.SetIsInertiaEnabled(list, false);
        DrawingScrollViewer.SetBringIntoViewOnFocusChange(list, false);
        DrawingScrollViewer.SetIsDeferredScrollingEnabled(list, true);
        Assert.AreEqual(SnapPointsType.MandatorySingle, viewer.VerticalSnapPointsType);
        Assert.AreEqual(SnapPointsAlignment.Center, viewer.VerticalSnapPointsAlignment);
        Assert.IsFalse(viewer.IsScrollChainingEnabled);
        Assert.IsFalse(viewer.IsInertiaEnabled);
        Assert.IsFalse(viewer.BringIntoViewOnFocusChange);
        Assert.IsTrue(viewer.IsDeferredScrollingEnabled);

        list.ClearValue(DrawingScrollViewer.IsScrollChainingEnabledProperty);
        Assert.IsTrue(viewer.IsScrollChainingEnabled, "Clearing the control's setting restores the default.");
    }

    [TestMethod]
    public void FocusRevealHonorsBringIntoViewOnFocusChange()
    {
        foreach (var reveal in new[] { true, false })
        {
            using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
            var stack = new DrawingStack();
            var buttons = Enumerable.Range(0, 20).Select(i => new DrawingButton { Content = "Button " + i, Height = 40 }).ToArray();
            foreach (var button in buttons) stack.Children.Add(button);
            using var viewer = new DrawingScrollViewer { Content = stack, BringIntoViewOnFocusChange = reveal };
            scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); scene.Children.Add(viewer);
            scene.Arrange(new Rect(0, 0, 200, 100)); viewer.Arrange(new Rect(0, 0, 200, 100)); viewer.UpdateLayout();
            buttons[^1].Focus(); scene.UpdateLayout();
            if (reveal) Assert.IsTrue(viewer.VerticalOffset > 0, "Focus scrolls the element into view by default.");
            else Assert.AreEqual(0d, viewer.VerticalOffset, "The viewer opted out of focus-driven scrolling.");
        }
    }

    [TestMethod]
    public void NewAttachedSettingsCompile()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingListBox xmlns="urn:mxui:drawing" DrawingScrollViewer.VerticalSnapPointsType="Mandatory"
                DrawingScrollViewer.VerticalSnapPointsAlignment="Far" DrawingScrollViewer.IsScrollChainingEnabled="False"
                DrawingScrollViewer.IsInertiaEnabled="False" DrawingScrollViewer.BringIntoViewOnFocusChange="False"
                DrawingScrollViewer.IsDeferredScrollingEnabled="True" />
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
    }
}
