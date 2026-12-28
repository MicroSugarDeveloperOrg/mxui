namespace MicroSugar.Mxui.ContractTests;

/// <summary>Auto rows take the height their content needs at the settled column width, as in WPF.</summary>
[TestClass]
public class GridWrappingContentContractTests
{
    /// <summary>300 x 20 of content that wraps into 20-high lines, like a wrapping text block.</summary>
    private sealed class WrappingContent : Button
    {
        /// <summary>The Grid measured this content at a settled column width to find its row height.</summary>
        public bool MeasuredForRowHeight;
        protected override Size GetNaturalSize(Size constraint)
        {
            MeasuredForRowHeight |= !double.IsInfinity(constraint.Width) && double.IsInfinity(constraint.Height);
            return constraint.Width >= 300 ? new Size(300, 20) : new Size(constraint.Width, Math.Ceiling(300 / constraint.Width) * 20);
        }
    }

    private static Grid Create(GridLength row, params GridLength[] columns)
    {
        TestAppContext.EnsureInitialized();
        var grid = new Grid { ColumnSpacing = 0, RowSpacing = 0 };
        foreach (var column in columns) grid.ColumnDefinitions.Add(new ColumnDefinition(column));
        grid.RowDefinitions.Add(new RowDefinition(row));
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        return grid;
    }

    private static void Layout(Grid grid, double width, double height)
    {
        grid.Measure(width, height);
        grid.Arrange(new Rect(0, 0, width, double.IsInfinity(height) ? grid.DesiredSize.Height : height));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AutoRowGrowsForContentWrappedByAStarColumn(bool unboundedStarRow)
    {
        var grid = Create(unboundedStarRow ? GridLength.Star(1) : GridLength.Auto, GridLength.Star(1), GridLength.Star(1));
        var text = new WrappingContent();
        var below = new Button { Height = 10 };
        Grid.SetRow(below, 1);
        grid.Children.Add(text); grid.Children.Add(below);

        Layout(grid, 200, unboundedStarRow ? double.PositiveInfinity : 400);

        Assert.AreEqual(100d, text.LayoutRect.Width, .01);
        Assert.AreEqual(60d, text.LayoutRect.Height, .01);
        Assert.AreEqual(60d, below.LayoutRect.Y, .01, "The next row starts below the wrapped lines.");
        Assert.AreEqual(70d, grid.DesiredSize.Height, .01);
        Assert.IsTrue(text.MeasuredForRowHeight);
    }

    [TestMethod]
    public void AutoColumnKeepsItsNaturalWidthAndFittingContentIsNotMeasuredAgain()
    {
        var grid = Create(GridLength.Auto, GridLength.Auto, GridLength.Star(1));
        var text = new WrappingContent();
        grid.Children.Add(text);

        Layout(grid, 500, 400);

        Assert.AreEqual(300d, text.LayoutRect.Width, .01);
        Assert.AreEqual(20d, text.LayoutRect.Height, .01);
        Assert.IsFalse(text.MeasuredForRowHeight, "Content that fits its column keeps its natural height.");
    }

    [TestMethod]
    public void SpanningContentUsesTheWidthOfAllItsColumns()
    {
        var grid = Create(GridLength.Auto, GridLength.Star(1), GridLength.Star(1));
        var text = new WrappingContent();
        Grid.SetColumnSpan(text, 2);
        grid.Children.Add(text);

        Layout(grid, 200, 400);

        Assert.AreEqual(200d, text.LayoutRect.Width, .01);
        Assert.AreEqual(40d, text.LayoutRect.Height, .01);
    }

    [TestMethod]
    public void CollapsedColumnDoesNotStretchTheRow()
    {
        var grid = Create(GridLength.Auto, GridLength.Pixels(0), GridLength.Star(1));
        grid.Children.Add(new WrappingContent());

        Layout(grid, 200, 400);

        Assert.AreEqual(20d, grid.DesiredSize.Height, .01);
    }
}
