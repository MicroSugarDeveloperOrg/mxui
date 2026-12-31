using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard XAML GridSplitter: moves size between adjacent grid tracks, keeping their total and limits.</summary>
[TestClass]
public class DrawingGridSplitterContractTests
{
    private static (DrawingGrid Grid, DrawingGridSplitter Splitter) Columns(GridLength left, GridLength right, double leftMin = 0, double rightMax = 0)
    {
        var grid = new DrawingGrid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = left, MinWidth = leftMin });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Pixels(6) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = right, MaxWidth = rightMax });
        var splitter = new DrawingGridSplitter { Width = 6 };
        DrawingGrid.SetColumn(splitter, 1);
        grid.Children.Add(new DrawingBorder()); grid.Children.Add(splitter);
        grid.Arrange(new Rect(0, 0, 306, 100)); grid.UpdateLayout();
        return (grid, splitter);
    }

    private static double Width(DrawingGrid grid, int column) => grid.GetArrangedTracks(Orientation.Horizontal)[column].Width;

    [TestMethod]
    public void DraggingMovesSizeBetweenTheNeighborsAndKeepsTheirTotal()
    {
        var (grid, splitter) = Columns(GridLength.Star(1), GridLength.Star(1));
        using (grid)
        {
            Assert.IsTrue(splitter.ResizesColumns, "A tall splitter in a column resizes columns.");
            Assert.AreEqual(CursorShape.SizeLeftRight, splitter.Cursor);
            Assert.AreEqual(150d, Width(grid, 0), 0.5);
            splitter.OnKeyDown(new KeyEventArgs(Key.Right, ModifierKeys.None)); grid.UpdateLayout();
            Assert.AreEqual(160d, Width(grid, 0), 0.5, "Arrow keys move by KeyboardIncrement.");
            Assert.AreEqual(140d, Width(grid, 2), 0.5);
            Assert.IsTrue(grid.ColumnDefinitions[0].Width.IsStar, "Star tracks stay star.");
            Assert.AreEqual(300d, Width(grid, 0) + Width(grid, 2), 0.5, "The two tracks keep their total.");
        }
    }

    [TestMethod]
    public void LimitsClampTheMoveAndPixelTracksStayPixel()
    {
        var (grid, splitter) = Columns(GridLength.Pixels(150), GridLength.Pixels(150), leftMin: 120, rightMax: 170);
        using (grid)
        {
            for (var i = 0; i < 10; i++) splitter.OnKeyDown(new KeyEventArgs(Key.Left, ModifierKeys.None));
            grid.UpdateLayout();
            Assert.AreEqual(130d, Width(grid, 0), 0.5, "The right track's MaxWidth (170) stops the move.");
            Assert.IsTrue(grid.ColumnDefinitions[0].Width.IsAbsolute);
            for (var i = 0; i < 10; i++) splitter.OnKeyDown(new KeyEventArgs(Key.Right, ModifierKeys.None));
            grid.UpdateLayout();
            Assert.AreEqual(300d, Width(grid, 0) + Width(grid, 2), 0.5);
        }
    }

    [TestMethod]
    public void AWideSplitterInARowResizesRows()
    {
        using var grid = new DrawingGrid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star(1) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Pixels(6) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star(1) });
        var splitter = new DrawingGridSplitter { Height = 6 };
        DrawingGrid.SetRow(splitter, 1); grid.Children.Add(splitter);
        grid.Arrange(new Rect(0, 0, 200, 206)); grid.UpdateLayout();
        Assert.IsFalse(splitter.ResizesColumns);
        Assert.AreEqual(CursorShape.SizeUpDown, splitter.Cursor);
        splitter.OnKeyDown(new KeyEventArgs(Key.Down, ModifierKeys.None)); grid.UpdateLayout();
        Assert.AreEqual(110d, grid.GetArrangedTracks(Orientation.Vertical)[0].Height, 0.5);
    }

    [TestMethod]
    public void ZeroStarCanExpandAndCollapse()
    {
        var (grid, splitter) = Columns(GridLength.Star(0), GridLength.Star(1));
        using (grid)
        {
            Assert.AreEqual(0d, Width(grid, 0));
            splitter.OnKeyDown(new KeyEventArgs(Key.Right, ModifierKeys.None));
            grid.UpdateLayout();
            Assert.AreEqual(10d, Width(grid, 0), 0.01);
            splitter.OnKeyDown(new KeyEventArgs(Key.Left, ModifierKeys.None));
            grid.UpdateLayout();
            Assert.AreEqual(GridLength.Star(0), grid.ColumnDefinitions[0].Width);
            Assert.AreEqual(0d, Width(grid, 0));
        }
    }
}
