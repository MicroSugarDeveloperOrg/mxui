using System.Collections.ObjectModel;
using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using Mounted = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Mounted;
using Row = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Row;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>DataGrid theming: grid/column themes for generated parts, column style classes, presenter-drawn grid lines and
/// row background, and pseudo-classes for Mxui grid features (frozen, merged, filtered, striping, groups).</summary>
[TestClass]
public class DrawingDataGridThemingContractTests
{
    [TestMethod]
    public void GalleryStripingAndFrozenBrushesResolveInBothThemesAfterRowReuse()
    {
        using var scene = new DrawingScene();
        using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(scene);
        using var page = new MicroSugar.Mxui.RenderSample.RenderSampleDataGrid();
        scene.Content = page;
        scene.Measure(1280, 720); scene.Arrange(new Rect(0, 0, 1280, 720)); scene.OnLoaded();
        var grid = page.Table;
        var part = grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter");
        Color? previous = null;
        foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            page.RequestedThemeVariant = variant; grid.UpdateLayout();
            foreach (var offset in new[] { 0d, 1800d })
            {
                part.ScrollTo(0, offset); grid.UpdateLayout();
                var even = part.RealizedRows.First(row => (row.ItemIndex & 1) != 0);
                Assert.IsInstanceOfType<SolidColorBrush>(even.Background, "The Gallery stripe resource must resolve.");
                var stripe = ((SolidColorBrush)even.Background!).Color;
                Assert.IsTrue(stripe.A > 0);
                var frozen = even.RealizedCells.First(cell => cell.ColumnIndex == 0);
                Assert.IsInstanceOfType<SolidColorBrush>(frozen.Background, "The Gallery frozen-pane resource must resolve.");
                Assert.AreEqual(stripe, ((SolidColorBrush)frozen.Background!).Color);
                if (offset == 0)
                {
                    if (previous is { } light) Assert.AreNotEqual(light, stripe, "Local Dark must refresh the resource.");
                    previous = stripe;
                }
            }
        }
    }

    [TestMethod]
    public void ColumnForegroundStyleOverridesGridDefaultAndSurvivesRecyclingAndResourceChange()
    {
        using var mounted = new Mounted(Rows(200), columns: 20);
        var grid = mounted.Grid;
        grid.Foreground = Brushes.Red;
        grid.Columns[1].CellStyleClasses.Add("numeric");
        mounted.Scene.Resources["column-ink"] = Brushes.Blue;
        var selector = DrawingStyleSelector.ForType<DrawingDataGridCell>().And(DrawingStyleSelector.ForClass("numeric"));
        mounted.Scene.Styles.Add(new DrawingStyleSheet([new DrawingStyleRule(selector,
            [new DrawingStyleSetter(DrawingTemplatedControl.ForegroundProperty, new DrawingStyleResourceReference("column-ink"))])]));
        grid.UpdateLayout();
        Assert.IsTrue(Cells(mounted).Where(cell => cell.ColumnIndex == 1).All(cell => cell.Foreground == Brushes.Blue));
        Assert.IsTrue(Cells(mounted).Where(cell => cell.ColumnIndex != 1).All(cell => cell.Foreground == Brushes.Red));
        mounted.Part.ScrollTo(1200, 500); grid.UpdateLayout();
        Assert.IsTrue(Cells(mounted).All(cell => cell.Foreground == Brushes.Red), "Recycled cells shed the previous column's style.");
        mounted.Scene.Resources["column-ink"] = Brushes.Green;
        mounted.Part.ScrollTo(0, 0); grid.UpdateLayout();
        Assert.IsTrue(Cells(mounted).Where(cell => cell.ColumnIndex == 1).All(cell => cell.Foreground == Brushes.Green));
        var numeric = Cells(mounted).First(cell => cell.ColumnIndex == 1);
        numeric.Foreground = Brushes.Yellow;
        grid.Foreground = Brushes.Black; grid.UpdateLayout();
        Assert.AreEqual(Brushes.Yellow, numeric.Foreground, "Refreshing the grid default must preserve an application local cell value.");
        grid.Foreground = null; grid.UpdateLayout();
        Assert.AreEqual(Brushes.Yellow, numeric.Foreground);
        numeric.ClearValue(DrawingTemplatedControl.ForegroundProperty);
        Assert.AreEqual(Brushes.Green, numeric.Foreground);
    }

    public TestContext TestContext { get; set; } = null!;

    private static ObservableCollection<Row> Rows(int count) => new(Enumerable.Range(0, count).Select(i => new Row { Name = "R" + i, Amount = i }));
    private static IEnumerable<DrawingDataGridColumnHeader> Headers(Mounted mounted) =>
        DrawingTemplatedControl.EnumerateGeneratedTree(mounted.Part).OfType<DrawingDataGridColumnHeader>().Where(header => header.Column is not null);
    private static IEnumerable<DrawingDataGridCell> Cells(Mounted mounted) => mounted.Part.RealizedRows.SelectMany(row => row.RealizedCells);

    [TestMethod]
    public void ColumnThemeOverridesGridThemeWhichOverridesTheImplicitTheme()
    {
        using var mounted = new Mounted(Rows(20), columns: 3); var grid = mounted.Grid;
        var implicitCell = Cells(mounted).First().Theme;
        var cellTheme = new DrawingControlTheme(typeof(DrawingDataGridCell), basedOn: implicitCell);
        var columnTheme = new DrawingControlTheme(typeof(DrawingDataGridCell), basedOn: implicitCell);
        var rowTheme = new DrawingControlTheme(typeof(DrawingDataGridRow));
        var headerTheme = new DrawingControlTheme(typeof(DrawingDataGridColumnHeader));
        grid.CellTheme = cellTheme; grid.RowTheme = rowTheme; grid.ColumnHeaderTheme = headerTheme;
        grid.Columns[1].CellTheme = columnTheme; grid.UpdateLayout();

        Assert.IsTrue(Cells(mounted).Where(cell => cell.ColumnIndex == 1).All(cell => ReferenceEquals(cell.Theme, columnTheme)));
        Assert.IsTrue(Cells(mounted).Where(cell => cell.ColumnIndex != 1).All(cell => ReferenceEquals(cell.Theme, cellTheme)));
        Assert.IsTrue(mounted.Part.RealizedRows.All(row => ReferenceEquals(row.Theme, rowTheme)));
        Assert.IsTrue(Headers(mounted).All(header => ReferenceEquals(header.Theme, headerTheme)));

        grid.CellTheme = null; grid.Columns[1].CellTheme = null; grid.RowTheme = null; grid.ColumnHeaderTheme = null; grid.UpdateLayout();
        Assert.IsTrue(Cells(mounted).All(cell => ReferenceEquals(cell.Theme, implicitCell)), "Clearing restores the implicit theme.");
        Assert.IsTrue(mounted.Part.RealizedRows.All(row => row.Theme is null && row.TemplateRoot is not null), "Clearing removes the local row theme; the implicit theme applies again.");
    }

    [TestMethod]
    public void ColumnStyleClassesFollowRecycledCellsAcrossColumns()
    {
        using var mounted = new Mounted(Rows(20), columns: 20); var grid = mounted.Grid;
        grid.Columns[1].CellStyleClasses.Add("numeric"); grid.UpdateLayout();
        bool Numeric(DrawingDataGridCell cell) => cell.StyleClasses.Contains("numeric");
        Assert.IsTrue(Cells(mounted).Where(cell => cell.ColumnIndex == 1).All(Numeric));
        Assert.IsFalse(Cells(mounted).Where(cell => cell.ColumnIndex != 1).Any(Numeric));
        mounted.Part.ScrollTo(1200, 0); grid.UpdateLayout(); // recycles cells into other columns
        Assert.IsFalse(Cells(mounted).Where(cell => cell.ColumnIndex != 1).Any(Numeric), "A recycled cell drops the previous column's classes.");
        mounted.Part.ScrollTo(0, 0); grid.UpdateLayout();
        Assert.IsTrue(Cells(mounted).Where(cell => cell.ColumnIndex == 1).All(Numeric));
        grid.Columns[1].CellStyleClasses.Clear(); grid.UpdateLayout();
        Assert.IsFalse(Cells(mounted).Any(Numeric));
    }

    [TestMethod]
    public void RowsPublishOneBasedOddAndEven()
    {
        using var mounted = new Mounted(Rows(200), columns: 2);
        foreach (var row in mounted.Part.RealizedRows)
            CollectionAssert.Contains(row.StyleStates.ToList(), row.ItemIndex % 2 == 0 ? "odd" : "even", "Row " + row.ItemIndex);
        mounted.Part.ScrollTo(0, 36 * 51); mounted.Grid.UpdateLayout(); // recycled rows change parity
        foreach (var row in mounted.Part.RealizedRows)
        {
            var states = row.StyleStates.ToList();
            CollectionAssert.Contains(states, row.ItemIndex % 2 == 0 ? "odd" : "even", "Row " + row.ItemIndex);
            CollectionAssert.DoesNotContain(states, row.ItemIndex % 2 == 0 ? "even" : "odd");
        }
    }

    [TestMethod]
    public void FrozenPaneAndMergedCellsPublishLayoutStates()
    {
        using var mounted = new Mounted(Rows(20), columns: 6); var grid = mounted.Grid;
        grid.FrozenColumnCount = 2; grid.UpdateLayout();
        foreach (var cell in Cells(mounted))
        {
            var states = cell.StyleStates.ToList();
            Assert.AreEqual(cell.ColumnIndex < 2, states.Contains("frozen"), "Column " + cell.ColumnIndex);
            Assert.AreEqual(cell.ColumnIndex == 1, states.Contains("frozen-edge"), "Column " + cell.ColumnIndex);
            CollectionAssert.DoesNotContain(states, "merged");
        }
        foreach (var header in Headers(mounted))
        {
            Assert.AreEqual(header.SemanticColumnIndex < 2, header.StyleStates.Contains("frozen"));
            Assert.AreEqual(header.SemanticColumnIndex == 1, header.StyleStates.Contains("frozen-edge"));
        }
        grid.SetMergedCells([new DrawingDataGridMerge(1, 3, 2, 2)]); grid.UpdateLayout();
        var merged = mounted.Part.RealizedMergedCells.Single();
        CollectionAssert.Contains(merged.StyleStates.ToList(), "merged");
        CollectionAssert.DoesNotContain(merged.StyleStates.ToList(), "frozen");
        grid.FrozenColumnCount = 0; grid.UpdateLayout();
        Assert.IsFalse(Cells(mounted).Any(cell => cell.StyleStates.Contains("frozen")), "Unfreezing clears the state on retained cells.");
    }

    [TestMethod]
    public void HeadersPublishFilteredAndUseTheColumnHeaderTemplate()
    {
        using var mounted = new Mounted(Rows(20), columns: 3); var grid = mounted.Grid;
        grid.SetColumnFilter(grid.Columns[1], new DrawingDataGridColumnFilter(grid.Columns[1], DrawingDataGridFilterOperator.GreaterThan, 3)); grid.UpdateLayout();
        Assert.IsTrue(Headers(mounted).Single(header => header.SemanticColumnIndex == 1).StyleStates.Contains("filtered"));
        Assert.IsFalse(Headers(mounted).Single(header => header.SemanticColumnIndex == 0).StyleStates.Contains("filtered"));

        var template = new DrawingDataTemplate(item => new DrawingTextBlock { Text = "[" + item + "]" });
        grid.Columns[0].HeaderTemplate = template; grid.SortBy(grid.Columns[0]); grid.UpdateLayout();
        var header = Headers(mounted).Single(header => header.SemanticColumnIndex == 0);
        Assert.AreSame(template, header.ContentTemplate);
        Assert.AreEqual("Name", header.Content, "A templated header receives the header data, without sort arrows.");
        CollectionAssert.Contains(header.StyleStates.ToList(), "sortascending");
        grid.Columns[0].HeaderTemplate = null; grid.UpdateLayout();
        header = Headers(mounted).Single(header => header.SemanticColumnIndex == 0);
        Assert.IsNull(header.ContentTemplate);
        StringAssert.StartsWith((string)header.Content!, "Name ↑");
    }

    [TestMethod]
    public void GroupHeadersAreThemableAndPublishExpanded()
    {
        using var mounted = new Mounted(Rows(20), columns: 2); var grid = mounted.Grid;
        var groupTheme = new DrawingControlTheme(typeof(DrawingDataGridRowGroupHeader));
        grid.GroupBy([new DrawingDataGridGroupDescription(grid.Columns[1].Binding!, "Amount")]); grid.UpdateLayout();
        var header = DrawingTemplatedControl.EnumerateGeneratedTree(mounted.Part).OfType<DrawingDataGridRowGroupHeader>().First();
        Assert.IsNull(header.Theme); Assert.IsNotNull(header.TemplateRoot, "The implicit group header theme (based on the button theme) applies.");
        CollectionAssert.Contains(header.StyleStates.ToList(), "expanded");
        grid.RowGroupTheme = groupTheme; grid.UpdateLayout();
        header = DrawingTemplatedControl.EnumerateGeneratedTree(mounted.Part).OfType<DrawingDataGridRowGroupHeader>().First();
        Assert.AreSame(groupTheme, header.Theme);
        header.OnClick(); grid.UpdateLayout();
        header = DrawingTemplatedControl.EnumerateGeneratedTree(mounted.Part).OfType<DrawingDataGridRowGroupHeader>().First(item => ReferenceEquals(item.Group, header.Group));
        CollectionAssert.DoesNotContain(header.StyleStates.ToList(), "expanded");
    }

    [TestMethod]
    public void HiddenColumnHeadersGiveTheBodyTheWholeHeight()
    {
        using var mounted = new Mounted(Rows(20), columns: 2); var grid = mounted.Grid;
        var body = mounted.Part.BodyHeight;
        grid.HeadersVisibility = DrawingDataGridHeadersVisibility.None; grid.UpdateLayout();
        Assert.AreEqual(0d, grid.TotalColumnHeaderHeight);
        Assert.AreEqual(body + grid.ActualColumnHeaderHeight, mounted.Part.BodyHeight);
        Assert.AreEqual(0, mounted.Part.HitCell(new Point(10, 5))?.RowIndex, "The first row starts at the top.");
        grid.HeadersVisibility = DrawingDataGridHeadersVisibility.All; grid.UpdateLayout();
        Assert.AreEqual(body, mounted.Part.BodyHeight);
    }

    [TestMethod]
    public void GridLineModesLeaveBordersOnlyForCurrentAndInvalidCells()
    {
        using var mounted = new Mounted(Rows(20), columns: 3);
        var cell = Cells(mounted).First();
        foreach (var mode in new[] { DrawingDataGridGridLinesVisibility.None, DrawingDataGridGridLinesVisibility.All,
            DrawingDataGridGridLinesVisibility.Horizontal, DrawingDataGridGridLinesVisibility.None })
        {
            mounted.Grid.GridLinesVisibility = mode; mounted.Grid.UpdateLayout();
            Assert.IsTrue(Cells(mounted).All(item => item.BorderThickness == Thickness.Zero), "Ordinary cells cannot add template grid lines.");
            cell.IsCurrent = true;
            Assert.AreEqual(new Thickness(1d), cell.BorderThickness, "Current-cell focus remains visible in every grid-line mode.");
            cell.HasError = true; cell.IsCurrent = false;
            Assert.AreEqual(new Thickness(1d), cell.BorderThickness, "Validation keeps its own border.");
            cell.HasError = false;
            Assert.AreEqual(Thickness.Zero, cell.BorderThickness);
        }
    }

    [TestMethod]
    public void GridLinesAreDrawnPerRowAndInterruptedInsideMergedCells()
    {
        using var mounted = new Mounted(Rows(20), columns: 3); var grid = mounted.Grid;
        var recorder = new Recorder();
        mounted.Part.DrawGridLines(recorder);
        Assert.AreEqual(0, recorder.Rects.Count, "Grid lines are off by default.");
        var horizontal = new SolidColorBrush(Colors.Red); var vertical = new SolidColorBrush(Colors.Blue);
        grid.GridLinesVisibility = DrawingDataGridGridLinesVisibility.All;
        grid.HorizontalGridLinesBrush = horizontal; grid.VerticalGridLinesBrush = vertical; grid.UpdateLayout();
        mounted.Part.DrawGridLines(recorder);
        Assert.IsTrue(Cells(mounted).All(cell => cell.StyleStates.Contains("grid-lines")), "Cells publish :grid-lines so themes drop their own borders.");
        Assert.AreEqual(Thickness.Zero, Cells(mounted).First(cell => !cell.IsCurrent).BorderThickness, "The built-in cell theme removes the cell border under grid lines.");
        var rows = mounted.Part.RealizedRows.Count(row => row.LayoutRect.Y < mounted.Part.BodyHeight);
        // The realized window overscans one row past the body; lines outside the body are not drawn.
        Assert.AreEqual(mounted.Part.RealizedRows.Count(row => row.LayoutRect.Bottom - 1 < mounted.Part.BodyHeight), recorder.Rects.Count(rect => rect.Color == Colors.Red), "One horizontal line per visible row.");
        Assert.AreEqual(rows * 3, recorder.Rects.Count(rect => rect.Color == Colors.Blue), "One vertical line per row and column.");
        Assert.IsTrue(recorder.Rects.All(rect => rect.Bounds.Width == 1 || rect.Bounds.Height == 1));

        // Rows 1-2 x columns 0-1 merged: the horizontal line under row 1 and the vertical line after column 0 are split.
        grid.SetMergedCells([new DrawingDataGridMerge(1, 0, 2, 2)]); grid.UpdateLayout();
        recorder.Rects.Clear(); mounted.Part.DrawGridLines(recorder);
        var mergedCell = mounted.Part.RealizedMergedCells.Single();
        var area = new Rect(mergedCell.LayoutRect.X, mergedCell.LayoutRect.Y, mergedCell.LayoutRect.Width, mergedCell.LayoutRect.Height);
        foreach (var line in recorder.Rects)
        {
            var center = new Point(line.Bounds.X + line.Bounds.Width / 2, line.Bounds.Y + line.Bounds.Height / 2);
            var inside = center.X > area.Left + 1 && center.X < area.Right - 1 && center.Y > area.Top + 1 && center.Y < area.Bottom - 1;
            Assert.IsFalse(inside, $"Line {line.Bounds} crosses the merged region {area}.");
        }
        Assert.IsTrue(recorder.Rects.Any(rect => rect.Color == Colors.Red && Math.Abs(rect.Bounds.Bottom - area.Bottom) < 0.01), "The merged region keeps its outer lines.");

        grid.GridLinesVisibility = DrawingDataGridGridLinesVisibility.Horizontal; recorder.Rects.Clear(); mounted.Part.DrawGridLines(recorder);
        Assert.IsTrue(recorder.Rects.All(rect => rect.Color == Colors.Red));
    }

    [TestMethod]
    public void RowBackgroundIsPaintedBeneathEachRealizedRow()
    {
        using var mounted = new Mounted(Rows(20), columns: 2); var grid = mounted.Grid;
        var recorder = new Recorder();
        mounted.Part.DrawRowBackgrounds(recorder); Assert.AreEqual(0, recorder.Rects.Count);
        grid.RowBackground = new SolidColorBrush(Colors.Green); grid.UpdateLayout();
        mounted.Part.DrawRowBackgrounds(recorder);
        Assert.AreEqual(mounted.Part.RealizedRows.Count, recorder.Rects.Count);
        Assert.IsTrue(recorder.Rects.All(rect => rect.Color == Colors.Green && rect.Bounds.Width == mounted.Part.LayoutRect.Width));
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void ThemedScrollingStaysWithinThePlainScrollingBudget()
    {
        // Performance budget: 10,000 rows x 20 columns, 300 vertical and 40 horizontal steps. Themes, column classes,
        // striping and grid lines cost per realized part, not per data row: at most 1.5x the plain grid + 30 ms.
        double Run(bool themed)
        {
            using var mounted = new Mounted(Rows(10_000), columns: 20); var grid = mounted.Grid;
            if (themed)
            {
                var implicitCell = Cells(mounted).First().Theme;
                grid.CellTheme = new DrawingControlTheme(typeof(DrawingDataGridCell), basedOn: implicitCell);
                for (var i = 0; i < grid.Columns.Count; i += 2) grid.Columns[i].CellStyleClasses.Add("numeric");
                grid.FrozenColumnCount = 1; grid.GridLinesVisibility = DrawingDataGridGridLinesVisibility.All;
                grid.HorizontalGridLinesBrush = grid.VerticalGridLinesBrush = new SolidColorBrush(Colors.Gray);
                grid.RowBackground = new SolidColorBrush(Colors.White);
                grid.UpdateLayout();
            }
            var recorder = new Recorder(); var clock = Stopwatch.StartNew();
            for (var i = 1; i <= 300; i++)
            {
                mounted.Part.ScrollTo(i % 40 * 60, i * 97); grid.UpdateLayout();
                mounted.Part.DrawRowBackgrounds(recorder); mounted.Part.DrawGridLines(recorder); recorder.Rects.Clear();
            }
            clock.Stop();
            Assert.IsTrue(mounted.Part.RealizedRowCount <= 12, "Realization stays bounded.");
            return clock.Elapsed.TotalMilliseconds;
        }
        Run(false); Run(true); // warm-up
        var plain = Run(false); var themed = Run(true);
        TestContext.WriteLine($"plain {plain:F1} ms, themed {themed:F1} ms (300 scroll steps, CPU contract work)");
        Assert.IsTrue(themed <= plain * 1.5 + 30, $"Themed {themed:F1} ms vs plain {plain:F1} ms.");
    }

    private sealed class Recorder : IDrawingContext
    {
        public readonly List<(Rect Bounds, Color Color)> Rects = new();
        public IDrawingState Save() => new State();
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void FillRectangle(Rect bounds, Color color) => Rects.Add((bounds, color));
        public void FillEllipse(Rect bounds, Color color) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
        private sealed class State : IDrawingState { public void Dispose() { } }
    }
}
