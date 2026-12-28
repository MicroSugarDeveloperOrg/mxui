using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingGridStarContentContractTests
{
    [TestMethod]
    public void RightAlignedBrowseButtonTakesItsContentWidth()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var grid = new DrawingGrid();
        using var browse = new DrawingButton
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            Content = new Natural(50, 18)
        };
        scene.Children.Add(grid);
        grid.Children.Add(browse);
        grid.Measure(300, 100);
        grid.Arrange(new Rect(0, 0, 300, 100));
        Assert.IsGreaterThanOrEqualTo(50d, browse.LayoutRect.Width);
        Assert.IsLessThan(130d, browse.LayoutRect.Width);
        Assert.AreEqual(300d, browse.LayoutRect.Right);
        Assert.AreEqual(browse.DesiredSize.Width, grid.DesiredSize.Width);
    }

    [TestMethod]
    public void RightAlignedBorderContainingAnItemsControlUsesNestedStarContent()
    {
        using var outer = new DrawingGrid();
        using var border = new DrawingBorder { HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(4) };
        using var inner = new DrawingGrid();
        using var items = new DrawingItemsControl
        {
            ItemsSource = new[] { 24, 58, 45 },
            ItemTemplate = new DrawingDataTemplate(item => new Natural((int)item!, 16))
        };
        inner.Children.Add(items);
        border.Child = inner;
        outer.Children.Add(border);
        outer.Measure(300, 100);
        outer.Arrange(new Rect(0, 0, 300, 100));
        Assert.AreEqual(58d, inner.DesiredSize.Width);
        Assert.AreEqual(new Rect(234, 0, 66, 100), border.LayoutRect);
    }

    [TestMethod]
    public void RightDockedThemedButtonLeavesRoomForLastChild()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var dock = new DrawingDockPanel();
        using var browse = new DrawingButton { Content = new Natural(50, 18) };
        using var remaining = new Natural(40, 20);
        DrawingDockPanel.SetDock(browse, Dock.Right);
        scene.Children.Add(dock);
        dock.Children.Add(browse);
        dock.Children.Add(remaining);
        dock.Measure(300, 100);
        dock.Arrange(new Rect(0, 0, 300, 100));
        Assert.AreEqual(300d, browse.LayoutRect.Right);
        Assert.IsGreaterThan(170d, remaining.LayoutRect.Width);
        Assert.AreEqual(remaining.LayoutRect.Right, browse.LayoutRect.X);
    }

    [TestMethod]
    public void FiniteStarsMeasureContentOnceWithinEachWeightedBudgetAndArrangeByWeight()
    {
        using var grid = new DrawingGrid { ColumnSpacing = 10, RowSpacing = 6 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star(1) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star(2) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star(3) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star(1) });
        var first = new Natural(31, 27);
        var last = new Natural(49, 17);
        DrawingGrid.SetColumn(last, 1);
        DrawingGrid.SetRow(last, 1);
        grid.Children.Add(first);
        grid.Children.Add(last);
        grid.Measure(310, 206);
        Assert.AreEqual(new Size(90, 50), grid.DesiredSize);
        grid.Arrange(new Rect(0, 0, 310, 206));
        Assert.AreEqual(new Rect(0, 0, 100, 150), first.LayoutRect);
        Assert.AreEqual(new Rect(110, 156, 200, 50), last.LayoutRect);
        CollectionAssert.AreEqual(new[] { new Size(100, 150) }, first.Budgets);
        CollectionAssert.AreEqual(new[] { new Size(200, 50) }, last.Budgets);
    }

    [TestMethod]
    public void InfiniteStarAxisUsesAutoSizingWhileOtherAxisStillHasFiniteBudgets()
    {
        using var grid = new DrawingGrid { ColumnSpacing = 10, RowSpacing = 6 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star(1) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star(2) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star(3) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star(1) });
        var a = new Natural(40, 25);
        var b = new Natural(70, 36);
        DrawingGrid.SetColumn(b, 1);
        DrawingGrid.SetRow(b, 1);
        grid.Children.Add(a);
        grid.Children.Add(b);
        grid.Measure(double.PositiveInfinity, 206);
        Assert.AreEqual(new Size(120, 67), grid.DesiredSize);
        Assert.AreEqual(new Size(40, 150), a.Budgets[^1]);
        Assert.AreEqual(new Size(70, 50), b.Budgets[^1]);
        grid.Measure(310, double.PositiveInfinity);
        Assert.AreEqual(new Size(120, 67), grid.DesiredSize);
        Assert.AreEqual(new Size(100, 25), a.Budgets[^1]);
        Assert.AreEqual(new Size(200, 36), b.Budgets[^1]);
    }

    [TestMethod]
    public void OverlappingSpansDoNotDoubleCountAndRespectLimitsSpacingAndRtl()
    {
        using var grid = new DrawingGrid { ColumnSpacing = 6, RowSpacing = 4, FlowDirection = DrawingFlowDirection.RightToLeft };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star(1), MinWidth = 10, MaxWidth = 40 });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star(2), MinWidth = 20, MaxWidth = 100 });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(20) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star(1), MinHeight = 11, MaxHeight = 55 });
        Add(1, 0, 1, 1, 36, 20);
        Add(2, 1, 1, 1, 60, 10);
        Add(2, 0, 2, 2, 117, 60);
        Add(2, 0, 2, 2, 90, 50);
        Add(1, 0, 3, 1, 140, 10);
        grid.Measure(300, 160);
        Assert.AreEqual(new Size(195, 60), grid.DesiredSize);
        grid.Arrange(new Rect(0, 0, 300, 160));
        var horizontal = grid.GetArrangedTracks(Orientation.Horizontal);
        Assert.AreEqual(300d, horizontal[0].Right);
        Assert.AreEqual(6d, horizontal[0].Left - horizontal[1].Right);
        Assert.AreEqual(40d, horizontal[2].Width);
        Assert.AreEqual(100d, horizontal[3].Width);
        Assert.AreEqual(55d, grid.GetArrangedTracks(Orientation.Vertical)[1].Height);

        void Add(int column, int row, int columns, int rows, double width, double height)
        {
            var child = new Natural(width, height);
            DrawingGrid.SetColumn(child, column);
            DrawingGrid.SetRow(child, row);
            DrawingGrid.SetColumnSpan(child, columns);
            DrawingGrid.SetRowSpan(child, rows);
            grid.Children.Add(child);
        }
    }

    [TestMethod]
    public void GroupedStarsShareNaturalSizesOnBothAxesAndShrinkWithTheirLargestMember()
    {
        using var scope = new DrawingStack();
        DrawingGrid.SetIsSharedSizeScope(scope, true);
        var first = Add(90, 30);
        var second = Add(40, 20);
        first.Measure(300, 180);
        second.Measure(300, 180);
        Assert.AreEqual(new Size(90, 30), second.DesiredSize);
        scope.Children.Remove(first);
        first.Dispose();
        second.Measure(300, 180);
        Assert.AreEqual(new Size(40, 20), second.DesiredSize);

        DrawingGrid Add(double width, double height)
        {
            var grid = new DrawingGrid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star(1), SharedSizeGroup = "X" });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star(2), SharedSizeGroup = "Y" });
            grid.Children.Add(new Natural(width, height));
            scope.Children.Add(grid);
            return grid;
        }
    }

    private sealed class Natural(double width, double height) : DrawingElement
    {
        internal List<Size> Budgets { get; } = new();
        protected override Size MeasureOverride(Size constraint)
        {
            Budgets.Add(constraint);
            return new Size(Math.Min(width, constraint.Width), Math.Min(height, constraint.Height));
        }
    }
}
