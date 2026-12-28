using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingGridResolvedBudgetWorkTests
{
    private sealed class Probe : DrawingElement
    {
        internal readonly List<Size> Budgets = new();
        protected override Size MeasureOverride(Size constraint)
        { Budgets.Add(constraint); return new(Math.Min(16, constraint.Width), Math.Min(24, constraint.Height)); }
    }

    [TestMethod]
    public void NestedFiniteTracksMeasureTheViewportOnceAtItsResolvedBudget()
    {
        var leaf = new Probe(); IDrawingElement child = leaf;
        for (var depth = 0; depth < 6; depth++)
        {
            var grid = new DrawingGrid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star(1) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star(1) });
            DrawingGrid.SetColumn((DrawingElement)child, 1); DrawingGrid.SetRow((DrawingElement)child, 1);
            grid.Children.Add(child); child = grid;
        }
        using var root = (DrawingGrid)child;
        root.Measure(1024, 768); root.Arrange(new(0, 0, 1024, 768));
        Assert.AreEqual(new Size(976, 720), leaf.LayoutRect.Size);
        Assert.AreEqual(1, leaf.Budgets.Count, "Finite tracks need no content probe, even through six nested grids: " + leaf.Budgets.Count);
        Assert.AreEqual(new Size(976, 720), leaf.Budgets[0]);
    }

    [TestMethod]
    public void AutoHeaderIsMeasuredWhileTheStarViewportWaitsForTheFinalRemainingHeight()
    {
        using var grid = new DrawingGrid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star(1) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star(1) });
        var header = new Probe(); var viewport = new Probe();
        DrawingGrid.SetColumnSpan(header, 2); DrawingGrid.SetColumn(viewport, 1); DrawingGrid.SetRow(viewport, 1);
        grid.Children.Add(header); grid.Children.Add(viewport);
        grid.Measure(800, 600); grid.Arrange(new(0, 0, 800, 600));
        Assert.AreEqual(new Rect(80, 24, 720, 576), viewport.LayoutRect);
        Assert.AreEqual(1, viewport.Budgets.Count, "An Auto sibling must not force a speculative full-height viewport layout.");
        Assert.AreEqual(new Size(720, 576), viewport.Budgets[0]);
        Assert.AreEqual(24d, header.DesiredSize.Height);
    }
}
