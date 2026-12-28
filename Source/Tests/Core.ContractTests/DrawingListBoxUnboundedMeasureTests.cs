using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DrawingListBoxUnboundedMeasureTests
{
    [TestMethod]
    [DataRow("header", ScrollBarVisibility.Auto)]
    [DataRow("grid", ScrollBarVisibility.Hidden)]
    [DataRow("stack", ScrollBarVisibility.Disabled)]
    public void UnboundedOrdinaryPanelsMeasureTheirActualWidthDependentContent(string container, ScrollBarVisibility scrollBar)
    {
        using var list = NewList(scrollBar);
        list.ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingUniformGrid { Columns = 3 });
        list.ItemTemplate = new DrawingDataTemplate(_ => new ReflowingCell());
        using var scene = Mount(container, list);
        Layout(scene, 320);
        Assert.AreEqual(0, Rows(list).ItemContainers.Count);
        list.ItemsSource = Enumerable.Range(0, 96).ToArray();

        Layout(scene, 320);
        var narrow = Rows(list).DesiredSize.Height;
        Assert.AreEqual(96, Rows(list).ItemContainers.Count);
        Assert.IsGreaterThan(0d, narrow);
        Assert.IsGreaterThanOrEqualTo(narrow, list.LayoutRect.Height);
        Layout(scene, 600);
        var wide = Rows(list).DesiredSize.Height;
        Assert.IsLessThan(narrow, wide);
        Assert.IsGreaterThanOrEqualTo(wide, list.LayoutRect.Height);
        for (var pass = 0; pass < 3; pass++) Layout(scene, 600);
        Assert.AreEqual(wide, Rows(list).DesiredSize.Height);
    }

    [TestMethod]
    [DataRow("header", ScrollBarVisibility.Hidden)]
    [DataRow("grid", ScrollBarVisibility.Disabled)]
    [DataRow("stack", ScrollBarVisibility.Auto)]
    public void UnboundedDefaultStackExpandsUpToCapAndOnlyRealizesItsViewport(string container, ScrollBarVisibility scrollBar)
    {
        using var list = NewList(scrollBar);
        using var scene = Mount(container, list);
        Layout(scene, 460);
        Assert.AreEqual(0d, Rows(list).ViewportHeight);
        Assert.AreEqual(0, Rows(list).ItemContainers.Count);

        list.ItemsSource = Enumerable.Range(0, 62).ToArray();
        Layout(scene, 460);
        Assert.AreEqual(62, Rows(list).ItemContainers.Count);
        Assert.AreEqual(1984d, Rows(list).ViewportHeight);

        list.ItemsSource = Enumerable.Range(0, 200_000).ToArray();
        Layout(scene, 460);
        Assert.AreEqual(2000d, Rows(list).ViewportHeight);
        Assert.IsLessThan(68, Rows(list).ItemContainers.Count);
        Assert.AreEqual(6_400_000d, Rows(list).TotalExtent);
        list.ScrollIntoView(100_000);
        Layout(scene, 460);
        if (scrollBar != ScrollBarVisibility.Disabled)
        {
            Assert.IsLessThanOrEqualTo(100_000, Rows(list).RealizationStart);
            Assert.IsGreaterThan(100_000, Rows(list).RealizationStart + Rows(list).ItemContainers.Count);
        }
        else Assert.AreEqual(0d, Rows(list).VerticalOffset);
        Assert.IsLessThan(68, Rows(list).ItemContainers.Count);

        list.ItemsSource = Array.Empty<int>();
        Layout(scene, 460);
        Layout(scene, 460);
        Assert.AreEqual(0, Rows(list).ItemContainers.Count);
        Assert.AreEqual(0d, Rows(list).ViewportHeight);
    }

    [TestMethod]
    public void UnboundedListUsesNaturalHeightJustBelowAndExactlyAtTheCap()
    {
        using var list = NewList(ScrollBarVisibility.Auto);
        list.ItemExtent = 40;
        using var scene = Mount("stack", list);
        list.ItemsSource = new[] { 1 };
        Layout(scene, 460);
        Assert.AreEqual(40d, Rows(list).ViewportHeight);

        list.ItemsSource = Enumerable.Range(0, 50).ToArray();
        Layout(scene, 460);
        Assert.AreEqual(2000d, Rows(list).TotalExtent);
        Assert.AreEqual(2000d, Rows(list).ViewportHeight);
        Assert.AreEqual(50, Rows(list).ItemContainers.Count);
    }

    private static DrawingListBox NewList(ScrollBarVisibility visibility)
    {
        var list = new DrawingListBox
        {
            ItemExtent = 32,
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingBorder { Height = 26 })
        };
        DrawingScrollViewer.SetVerticalScrollBarVisibility(list, visibility);
        return list;
    }

    private static DrawingScene Mount(string container, DrawingListBox list)
    {
        DrawingElement slot;
        if (container == "header")
            slot = new DrawingHeaderContentControl { Header = new DrawingBorder { Height = 18 }, Content = list };
        else if (container == "grid")
        {
            var grid = new DrawingGrid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.Children.Add(list);
            slot = grid;
        }
        else slot = list;
        var scene = new DrawingScene(null) { Content = new DrawingStack { Children = { slot } } };
        _ = AntDesignStyles.Attach(scene);
        scene.OnLoaded();
        return scene;
    }

    private static void Layout(DrawingScene scene, double width)
    {
        scene.Measure(width, 2300);
        scene.Arrange(new Rect(0, 0, width, 2300));
        scene.UpdateLayout();
    }

    private static DrawingVirtualizingItemsControl Rows(DrawingListBox list) =>
        (DrawingVirtualizingItemsControl)list.TemplateNameScope!.Get<DrawingListBoxPresenter>("PART_ItemsPresenter").Items!;

    private sealed class ReflowingCell : DrawingElement
    {
        protected override Size MeasureOverride(Size constraint) =>
            new(Math.Min(72, constraint.Width), Math.Min(constraint.Width < 130 ? 20 : 9, constraint.Height));
    }
}
