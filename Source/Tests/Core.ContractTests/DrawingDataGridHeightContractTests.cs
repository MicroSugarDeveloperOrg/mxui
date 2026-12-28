using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingDataGridHeightContractTests
{
    [TestMethod]
    public void ThemedDataGridFillsAStarRow()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        var layout = new DrawingGrid();
        layout.RowDefinitions.Add(new RowDefinition(GridLength.Pixels(100)));
        layout.RowDefinitions.Add(new RowDefinition(GridLength.Star(1)));
        var table = new DrawingDataGrid();
        DrawingGrid.SetRow(table, 1);
        layout.Children.Add(table);

        Layout(scene, layout, 800);

        Console.WriteLine($"Star row: {table.LayoutRect}");
        Assert.AreEqual(100d, table.LayoutRect.Y);
        Assert.AreEqual(700d, table.LayoutRect.Height);
    }

    [TestMethod]
    public void ThemedDataGridKeepsABoundedNaturalHeightInAStack()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        var stack = new DrawingStack();
        var table = new DrawingDataGrid();
        stack.Children.Add(table);

        Layout(scene, stack, 800);

        AssertNaturalHeight(table);
    }

    [TestMethod]
    public void AutoSizedTablesInAScrollViewerStackWithoutOverlap()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        var first = new DrawingDataGrid();
        var second = new DrawingDataGrid();
        var stack = new DrawingStack { Spacing = 8 };
        stack.Children.Add(first);
        stack.Children.Add(second);
        var viewer = new DrawingScrollViewer { Content = stack };

        Layout(scene, viewer, 500);

        AssertNaturalHeight(first);
        AssertNaturalHeight(second);
        Console.WriteLine($"Stack in scroll viewer: {first.LayoutRect}, {second.LayoutRect}, extent={viewer.ExtentHeight}");
        Assert.AreEqual(first.LayoutRect.Bottom + stack.Spacing, second.LayoutRect.Y);
        Assert.IsTrue(viewer.ExtentHeight >= second.LayoutRect.Bottom);
        Assert.IsTrue(viewer.ExtentHeight > viewer.ViewportHeight);
    }

    [TestMethod]
    public void DataGridLocalHeightMinHeightAndMaxHeightStillApply()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        var stack = new DrawingStack();
        var explicitHeight = new DrawingDataGrid { Height = 260 };
        var minimum = new DrawingDataGrid { MinHeight = 380 };
        var maximum = new DrawingDataGrid { MaxHeight = 180 };
        stack.Children.Add(explicitHeight);
        stack.Children.Add(minimum);
        stack.Children.Add(maximum);

        Layout(scene, stack, 900);

        Console.WriteLine($"Explicit/min/max: {explicitHeight.LayoutRect.Height}/{minimum.LayoutRect.Height}/{maximum.LayoutRect.Height}");
        Assert.AreEqual(260d, explicitHeight.LayoutRect.Height);
        Assert.AreEqual(380d, minimum.LayoutRect.Height);
        Assert.AreEqual(180d, maximum.LayoutRect.Height);
    }

    private static void AssertNaturalHeight(DrawingDataGrid table)
    {
        var presenter = table.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter");
        Console.WriteLine($"Natural height: outer={table.LayoutRect.Height}, presenter={presenter.DesiredSize.Height}");
        // The presenter uses 320 DIP with an infinite height constraint. The theme adds
        // two 1-DIP border edges and reserves a 12-DIP row for scroll chrome.
        Assert.AreEqual(320d, presenter.DesiredSize.Height);
        Assert.AreEqual(334d, table.LayoutRect.Height);
    }

    private static void Layout(DrawingScene scene, DrawingElement content, double height)
    {
        scene.Content = content;
        scene.Measure(640, height);
        scene.Arrange(new Rect(0, 0, 640, height));
        scene.UpdateLayout();
    }
}
