using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using Row = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Row;
using Mounted = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Mounted;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingDataGridColumnFilterTests
{
    [TestMethod]
    public void MultipleColumnsComposeWithRowFilterSortAndSelectionAndClearIndependently()
    {
        var a = new Row { Name = "Alpha", Amount = 2 }; var b = new Row { Name = "beta", Amount = 5 };
        var rows = new ObservableCollection<Row> { a, b, a, new() { Name = "ALPINE", Amount = 8 } };
        using var mounted = new Mounted(rows, 2); var grid = mounted.Grid; grid.Select(2);
        grid.SetColumnFilter(grid.Columns[0], new(grid.Columns[0], DrawingDataGridFilterOperator.StartsWith, "al"));
        Assert.AreEqual(3, grid.Rows.Count); Assert.AreEqual(1, grid.SelectedIndex);
        grid.SetColumnFilter(grid.Columns[1], new(grid.Columns[1], DrawingDataGridFilterOperator.Between, 1, 4));
        Assert.AreEqual(2, grid.Rows.Count); Assert.AreSame(a, grid.SelectedItem);
        grid.SetFilter(item => ((Row)item!).Amount < 7); grid.SortBy(grid.Columns[1], ListSortDirection.Descending);
        Assert.AreEqual(2, grid.Rows.Count); Assert.AreEqual(2, grid.ColumnFilters.Count);
        grid.SetColumnFilter(grid.Columns[0], null); Assert.AreEqual(1, grid.ColumnFilters.Count); Assert.AreEqual(2, grid.Rows.Count);
        grid.ClearColumnFilters(); Assert.AreEqual(3, grid.Rows.Count); Assert.IsNotNull(grid.Filter);
        grid.SetFilter(null); Assert.AreEqual(4, grid.Rows.Count); Assert.AreSame(a, grid.SelectedItem);
    }
    [TestMethod]
    public void FaultyRulesDoNotPublishOrReplaceAcceptedProjection()
    {
        using var mounted = new Mounted(new[] { new Row { Name = "A", Amount = 1 }, new Row { Name = "B", Amount = 5 } }, 2);
        var grid = mounted.Grid; var rule = new DrawingDataGridColumnFilter(grid.Columns[1], DrawingDataGridFilterOperator.GreaterThan, 2);
        grid.SetColumnFilters(new[] { rule }); var accepted = grid.ColumnFilters;
        Assert.ThrowsExactly<InvalidOperationException>(() => grid.SetColumnFilter(grid.Columns[0], DrawingDataGridColumnFilter.FromPredicate(grid.Columns[0], _ => throw new InvalidOperationException())));
        Assert.AreSame(accepted, grid.ColumnFilters); Assert.AreEqual(1, grid.Rows.Count);
        Assert.ThrowsExactly<ArgumentException>(() => grid.SetColumnFilters(new[] { rule, rule }));
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingDataGridColumnFilter(grid.Columns[1], DrawingDataGridFilterOperator.Between, 5, 1));
        Assert.ThrowsExactly<ArgumentException>(() => grid.SetColumnFilter(new DrawingDataGridTextColumn(), null));
        Assert.AreEqual(1, grid.Rows.Count);
    }
    [TestMethod]
    public void ColumnRemovalOrAccessorReplacementRetiresOnlyAffectedRuleAndObservableChangesReproject()
    {
        var rows = new ObservableCollection<Row> { new() { Name = "A", Amount = 1 }, new() { Name = "B", Amount = 5 } };
        using var mounted = new Mounted(rows, 2); var grid = mounted.Grid;
        var name = grid.Columns[0]; var amount = grid.Columns[1];
        grid.SetColumnFilters(new[] { new DrawingDataGridColumnFilter(name, DrawingDataGridFilterOperator.Contains, "A"), new DrawingDataGridColumnFilter(amount, DrawingDataGridFilterOperator.GreaterThan, 0) });
        rows.Add(new() { Name = "A2", Amount = 2 }); Assert.AreEqual(2, grid.Rows.Count);
        name.Binding = new DrawingDataGridValueAccessor<Row, string>(row => row.Name); Assert.AreEqual(1, grid.ColumnFilters.Count); Assert.AreEqual(3, grid.Rows.Count);
        grid.Columns.Remove(amount); Assert.AreEqual(0, grid.ColumnFilters.Count); Assert.AreEqual(3, grid.Rows.Count);
    }
    [TestMethod]
    public void ReadOnlyAccessorCanParseFilterValuesWithoutAllowingCellWrites()
    {
        var binding = new DrawingDataGridValueAccessor<Row, int>(row => row.Amount, parse: DrawingDataGridValueParsers.Int32);
        Assert.IsFalse(binding.CanWrite); Assert.IsTrue(binding.TryParseFilter("12", CultureInfo.InvariantCulture, out var value, out _)); Assert.AreEqual(12, value);
        Assert.IsFalse(binding.TryWrite(new(), "12", CultureInfo.InvariantCulture, out _));
        var column = new DrawingDataGridTextColumn { Binding = binding };
        Assert.IsTrue(new DrawingDataGridColumnFilter(column, DrawingDataGridFilterOperator.Equal, value).Matches(new Row { Amount = 12 }));
        Assert.IsTrue(new DrawingDataGridColumnFilter(column, DrawingDataGridFilterOperator.IsNull).Matches(null));
    }
    [TestMethod]
    public void ThemeEditorAppliesAndClearsWithoutSortingOrKeepingRetiredTemplateInputs()
    {
        using var mounted = new Mounted(new[] { new Row { Name = "A", Amount = 1 }, new Row { Name = "B", Amount = 5 } }, 2);
        var grid = mounted.Grid;
        var header = DrawingChromeRegressionTests.Descendants(grid).OfType<DrawingDataGridColumnHeader>().First(item => item.Column == grid.Columns[0]);
        Assert.IsFalse(grid.CanUserFilterColumns);
        Assert.IsFalse(header.CanFilter);
        grid.CanUserFilterColumns = true;
        Assert.IsTrue(header.CanFilter);
        var button = header.TemplateNameScope!.Get<DrawingButton>("PART_FilterButton"); button.OnClick();
        var popup = header.LogicalChildren.OfType<DrawingFlyout>().Single(); Assert.IsInstanceOfType<DrawingDataGridColumnFilterEditor>(popup.Content, "The editor is the core control, themed.");
        var children = DrawingChromeRegressionTests.Descendants(popup).ToArray(); var input = children.OfType<DrawingTextBox>().First(); input.Text = "A";
        children.OfType<DrawingButton>().Single(item => Equals(item.Content, DrawingControlText.Get(button, "Grid.Filter.Apply"))).OnClick();
        Assert.AreEqual(1, grid.Rows.Count); Assert.AreEqual(0, grid.SortDescriptions.Count); Assert.IsTrue(popup.IsDisposed); Assert.IsTrue(input.IsDisposed);
        Assert.IsTrue(header.IsFiltered);
        header.OnKeyDown(new(Key.Down, ModifierKeys.Alt));
        Assert.AreEqual(1, header.LogicalChildren.OfType<DrawingFlyout>().Count());
        grid.CanUserFilterColumns = false; Assert.IsFalse(header.CanFilter); Assert.IsFalse(header.LogicalChildren.OfType<DrawingFlyout>().Any());
        grid.ClearColumnFilters(); Assert.AreEqual(2, grid.Rows.Count);
    }
    [TestMethod]
    public void AMinimalCoreOnlyEditorTemplateFiltersWithOptionalParts()
    {
        using var mounted = new Mounted(new[] { new Row { Name = "A", Amount = 1 }, new Row { Name = "B", Amount = 5 } }, 2);
        var grid = mounted.Grid;
        // Core elements only, no title/operation/cancel parts: the editor works with the parts a theme provides.
        var template = new DrawingControlTemplate(_ =>
        {
            var stack = new DrawingStack();
            stack.Children.Add(new DrawingTextBox());
            stack.Children.Add(new DrawingButton { Content = "OK" });
            return stack;
        }, context =>
        {
            var stack = (DrawingStack)context.Root;
            context.RegisterName("PART_Value", stack.Children[0]);
            context.RegisterName("PART_Apply", stack.Children[1]);
        });
        using var editor = new DrawingDataGridColumnFilterEditor { Template = template };
        mounted.Scene.Children.Add(editor); editor.Arrange(new Rect(0, 0, 200, 80));
        editor.Edit(grid, grid.Columns[0], grid.Columns[0].Binding!);
        var completed = 0; editor.Completed += (_, _) => completed++;
        var value = editor.TemplateNameScope!.Get<DrawingTextBox>("PART_Value"); value.Text = "B";
        var apply = editor.TemplateNameScope.Get<DrawingButton>("PART_Apply");
        Assert.AreEqual("OK", apply.Content, "A theme's own button content is kept.");
        apply.OnClick();
        Assert.AreEqual(1, grid.Rows.Count); Assert.AreEqual(1, completed);
        mounted.Scene.Children.Remove(editor);
    }

    [TestMethod]
    public void PointerActivationOfFilterButtonDoesNotActivateHeaderSorting()
    {
        using var mounted = new Mounted(new[] { new Row { Name = "A", Amount = 1 } }, 2);
        mounted.Grid.CanUserFilterColumns = true;
        var header = DrawingChromeRegressionTests.Descendants(mounted.Grid).OfType<DrawingDataGridColumnHeader>().First();
        var button = header.TemplateNameScope!.Get<DrawingButton>("PART_FilterButton");
        var point = new Point(button.LayoutRect.Width / 2, button.LayoutRect.Height / 2);
        for (IDrawingElement? node = button; node is not null; node = node.VisualParent)
            point = new(point.X + node.LayoutRect.X, point.Y + node.LayoutRect.Y);
        mounted.Scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse)
            { X = point.X, Y = point.Y, Button = MouseButton.Left, PointerId = 9 });
        mounted.Scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse)
            { X = point.X, Y = point.Y, Button = MouseButton.Left, PointerId = 9 });
        Assert.AreEqual(1, header.LogicalChildren.OfType<DrawingFlyout>().Count());
        Assert.AreEqual(0, mounted.Grid.SortDescriptions.Count);
        Assert.IsFalse(header.IsPointerDragging);
    }
    [TestCategory("Performance")]
    [TestMethod]
    public void TenThousandRowLocalFilterAndRetainedViewportMeetBudget()
    {
        using var mounted = new Mounted(Enumerable.Range(0, 10000).Select(index => new Row { Name = "Row " + index, Amount = index }).ToArray(), 2);
        var grid = mounted.Grid; var times = new List<double>(); var timer = new Stopwatch();
        for (var iteration = 0; iteration < 10; iteration++)
        {
            timer.Restart(); grid.SetColumnFilter(grid.Columns[1], new(grid.Columns[1], DrawingDataGridFilterOperator.Between, 1000 + iteration, 1999 + iteration)); timer.Stop();
            Assert.AreEqual(1000, grid.Rows.Count); Assert.IsTrue(grid.RealizedRowCount < 30); if(iteration >= 2) times.Add(timer.Elapsed.TotalMilliseconds);
        }
        var median = times.OrderBy(value => value).ElementAt(times.Count / 2); Console.WriteLine($"DataGrid 10000-row filter+viewport median_ms={median:F3}"); Assert.IsTrue(median < 100);
    }
}
