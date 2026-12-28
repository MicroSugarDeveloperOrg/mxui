using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using Row = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Row;
using Mounted = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Mounted;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingDataGridAdvancedContractTests
{
    [TestMethod]
    public void FilteringPreservesSourceOccurrencesAndRejectsFaultyConfiguration()
    {
        var a = new Row { Name = "A", Amount = 1 }; var b = new Row { Name = "B", Amount = 2 };
        var rows = new ObservableCollection<Row> { a, b, a }; using var mounted = new Mounted(rows, 2); var grid = mounted.Grid;
        grid.Select(2); grid.SetFilter(item => ((Row)item!).Amount == 1);
        Assert.AreEqual(2, grid.Rows.Count); Assert.AreEqual(1, grid.SelectedIndex);
        var accepted = grid.Filter; Assert.Throws<InvalidOperationException>(() => grid.SetFilter(_ => throw new InvalidOperationException()));
        Assert.AreSame(accepted, grid.Filter); Assert.AreEqual(2, grid.Rows.Count);
        rows.Insert(0, new Row { Amount = 3 }); Assert.AreEqual(1, grid.SelectedIndex);
        grid.SetFilter(null); Assert.AreEqual(3, grid.SelectedIndex); Assert.AreSame(a, grid.SelectedItem);
    }
    [TestMethod]
    public void GroupCollapseIsViewportBoundedAndFarCellExpandsItsAncestors()
    {
        using var mounted = new Mounted(Enumerable.Range(0, 1000).Select(i => new Row { Name = i % 2 == 0 ? "A" : "B", Amount = i }).ToArray(), 2);
        var grid = mounted.Grid;
        grid.GroupBy(new[] { new DrawingDataGridGroupDescription(grid.Columns[0].Binding!, "Name") });
        Assert.AreEqual(2, grid.Groups.Count); Assert.AreEqual(500, grid.Groups[0].RowCount);
        foreach (var group in grid.Groups) grid.SetGroupExpanded(group, false);
        Assert.AreEqual(0, grid.RealizedRowCount); Assert.AreEqual(72d, grid.RowExtent);
        grid.ScrollIntoView(999, 1); Assert.IsTrue(grid.Groups[1].IsExpanded); Assert.IsNotNull(mounted.Part.FindCell(999, 1));
        Assert.IsTrue(grid.RealizedRowCount < 10);
        var retired = grid.Groups[0]; grid.RefreshItems(); Assert.Throws<ArgumentException>(() => grid.SetGroupExpanded(retired, true));
    }
    [TestMethod]
    public void ExplicitRefreshKeepsSelectedOccurrenceAfterSortKeysChange()
    {
        var a = new Row { Name = "A" }; var b = new Row { Name = "B" }; using var mounted = new Mounted(new[] { a, b, a }, 2);
        var grid = mounted.Grid; grid.SortBy(grid.Columns[0]); grid.Select(1); a.Name = "Z"; grid.RefreshItems();
        Assert.AreEqual(2, grid.SelectedIndex); Assert.AreSame(a, grid.SelectedItem);
    }
    [TestMethod]
    public void EditingTemplateUsesDraftAndCancelableEndingWithoutPrematureModelWrites()
    {
        var row = new Row { Name = "Original" }; using var mounted = new Mounted(new[] { row }, 2); var grid = mounted.Grid;
        DrawingDataGridEditContext? draft = null; DrawingTextBox? editor = null;
        grid.Columns[0].CellEditingTemplate = new DrawingDataTemplate(item => { draft = (DrawingDataGridEditContext)item!; return editor = new DrawingTextBox { Text = draft.Text }; }, typeof(DrawingDataGridEditContext));
        grid.Select(0); Assert.IsTrue(grid.BeginEdit()); draft!.Text = "中文 draft"; Assert.AreEqual("Original", row.Name);
        EventHandler<DrawingDataGridCellEditEventArgs> cancel = (_, args) => args.Cancel = args.IsCommit;
        grid.CellEditEnding += cancel; Assert.IsFalse(grid.CommitEdit()); Assert.IsTrue(grid.IsEditing); Assert.AreEqual("Original", row.Name);
        grid.CellEditEnding -= cancel; Assert.IsTrue(grid.CommitEdit()); Assert.AreEqual("中文 draft", row.Name); Assert.IsTrue(editor!.IsDisposed);
        Assert.IsTrue(grid.BeginEdit()); draft!.Text = "Canceled"; grid.CancelEdit(); Assert.AreEqual("中文 draft", row.Name);
    }
    [TestMethod]
    public void EditCallbacksCannotCreateStaleOrRecursiveEditorsAndThrowingPreparationCleansUp()
    {
        using var mounted = new Mounted(new[] { new Row { Name = "A" }, new Row { Name = "B" } }, 2); var grid = mounted.Grid;
        grid.Select(0);
        EventHandler<DrawingDataGridCellEditEventArgs> moving = (_, _) => { Assert.IsFalse(grid.BeginEdit()); grid.Select(1); };
        grid.BeginningEdit += moving; Assert.IsFalse(grid.BeginEdit()); Assert.IsFalse(grid.IsEditing); grid.BeginningEdit -= moving;
        DrawingElement? retired = null;
        EventHandler<DrawingDataGridCellEditEventArgs> failing = (_, args) => { retired = (DrawingElement)args.Editor!; throw new InvalidOperationException("Preparation failed"); };
        grid.PreparingCellForEdit += failing; Assert.Throws<InvalidOperationException>(() => grid.BeginEdit());
        Assert.IsFalse(grid.IsEditing); Assert.IsTrue(retired!.IsDisposed); grid.PreparingCellForEdit -= failing;
        Assert.IsTrue(grid.BeginEdit()); grid.CancelEdit();
    }
    [TestMethod]
    public void RowTransactionRollsBackCommittedCellsOnSourceSwitchAndDispose()
    {
        var row = new Row { Name = "Before", Amount = 3 }; using var mounted = new Mounted(new[] { row }, 2); var grid = mounted.Grid;
        grid.Select(0); Assert.IsTrue(grid.BeginRowEdit()); Assert.IsTrue(grid.BeginEdit());
        var cell = (IDrawingSemanticTableCellElement)mounted.Part.FindCell(0, 0)!;
        Assert.IsTrue(cell.SetSemanticValue("After")); Assert.AreEqual("After", row.Name);
        grid.ItemsSource = new[] { new Row() }; Assert.AreEqual("Before", row.Name); Assert.IsFalse(grid.IsRowEditing);
        grid.ItemsSource = new[] { row }; grid.Select(0); Assert.IsTrue(grid.BeginRowEdit());
        Assert.IsTrue(((IDrawingSemanticTableCellElement)mounted.Part.FindCell(0, 0)!).SetSemanticValue("Dispose"));
        grid.Dispose(); Assert.AreEqual("Before", row.Name);
    }
    [TestMethod]
    public void QuotedUnicodeClipboardRoundTripsAndInvalidBatchDoesNotWrite()
    {
        var a = new Row { Name = "中\t文\n\"quoted\"", Amount = 12 }; var b = new Row { Name = "Other", Amount = 4 };
        using var mounted = new Mounted(new[] { a, b }, 2); var grid = mounted.Grid;
        grid.SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle;
        grid.SelectCells(0, 0, 0, 1); grid.SelectCells(0, 0, 0, 1); Assert.AreEqual(0, grid.SelectedIndex);
        var text = grid.CopySelectionText(); var parsed = DelimitedText.Parse(text); Assert.AreEqual(a.Name, parsed[0][0]);
        var failed = grid.PasteText("New\tnot-a-number", 1, 0); Assert.IsFalse(failed.Success); Assert.AreEqual(0, failed.AppliedCellCount); Assert.AreEqual("Other", b.Name);
        var result = grid.PasteText(text, 1, 0); Assert.IsTrue(result.Success); Assert.AreEqual(2, result.AppliedCellCount); Assert.AreEqual(a.Name, b.Name); Assert.AreEqual(a.Amount, b.Amount);
        Assert.Throws<FormatException>(() => DelimitedText.Parse("\"unfinished"));
        Assert.Throws<FormatException>(() => DelimitedText.Parse("1\t2", maximumCells: 1));
    }
    [TestMethod]
    public void ExportIsStreamingEscapedAndCancelableWithoutRealizingAllRows()
    {
        using var mounted = new Mounted(new[] { new Row { Name = "A,\"B\"", Amount = 12 }, new Row { Name = "中文", Amount = 4 } }, 2);
        var realized = mounted.Grid.RealizedCellCount;
        using var writer = new StringWriter(CultureInfo.InvariantCulture); mounted.Grid.Export(writer);
        Assert.IsTrue(writer.ToString().Contains("\"A,\"\"B\"\"\"")); Assert.AreEqual(realized, mounted.Grid.RealizedCellCount);
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => mounted.Grid.Export(writer, cancellationToken: cancellation.Token));
    }
    [TestMethod]
    public void CellKeyboardRangeSkipsHiddenColumnsAndSemanticsSelectsCells()
    {
        using var mounted = new Mounted(new[] { new Row(), new Row(), new Row() }, 3); var grid = mounted.Grid;
        grid.Columns[1].IsVisible = false; grid.SelectCells(0, 0, 0, 0);
        grid.OnKeyDown(new(Key.Right, ModifierKeys.Shift)); grid.OnKeyDown(new(Key.Down, ModifierKeys.Shift));
        Assert.AreEqual(new DrawingDataGridCellRange(0, 0, 1, 2), grid.SelectedCellRange!.Value);
        Assert.IsTrue(((IDrawingSemanticTableCellElement)mounted.Part.FindCell(2, 2)!).SelectSemantic(true));
        Assert.AreEqual(new DrawingDataGridCellRange(2, 2, 2, 2), grid.SelectedCellRange!.Value);
        Assert.IsTrue(((IDrawingSemanticTableCellElement)mounted.Part.FindCell(0, 0)!).SelectSemantic(true, true));
        Assert.AreEqual(2, grid.SelectedCellRanges.Count);
        Assert.IsTrue(grid.CellSelection.Contains(0, 0)); Assert.IsTrue(grid.CellSelection.Contains(2, 2));
        Assert.IsFalse(grid.CellSelection.Contains(1, 1), "AddToSelection must not select the gap between disjoint cells.");
    }
    [TestMethod]
    public void SourceAndColumnChangesNotifyRangeRemovalAndResetShiftAnchors()
    {
        using var mounted = new Mounted(new[] { new Row(), new Row(), new Row() }, 3); var grid = mounted.Grid;
        grid.SelectCells(2, 2, 2, 2); var removals = 0;
        grid.SelectedCellsChanged += (_, _) => { if (grid.SelectedCellRange is null) removals++; };
        grid.ItemsSource = new[] { new Row() }; Assert.AreEqual(1, removals);
        grid.OnKeyDown(new(Key.Down, ModifierKeys.Shift)); Assert.AreEqual(0, grid.SelectedCellRange!.Value.FirstRow);
        grid.Columns.RemoveAt(2); Assert.AreEqual(2, removals);
        grid.OnKeyDown(new(Key.Home, ModifierKeys.Shift)); Assert.AreEqual(0, grid.SelectedCellRange!.Value.FirstColumn);
    }
    [TestMethod]
    public void ReorderPreservesCurrentColumnAndSupportsCancellation()
    {
        using var mounted = new Mounted(new[] { new Row() }, 3); var grid = mounted.Grid;
        grid.CurrentColumnIndex = 0; var column = grid.Columns[0]; Assert.IsTrue(grid.ReorderColumn(0, 2));
        Assert.AreSame(column, grid.Columns[2]); Assert.AreEqual(2, grid.CurrentColumnIndex);
        grid.ColumnReordering += (_, args) => args.Cancel = true; Assert.IsFalse(grid.ReorderColumn(2, 0)); Assert.AreSame(column, grid.Columns[2]);
        Assert.AreEqual(0, grid.SortDescriptions.Count);
    }
    [TestMethod]
    public void PerColumnReorderCanBeDisabledAndInvalidHeightSelectorKeepsTheAcceptedLayout()
    {
        using var mounted = new Mounted(new[] { new Row(), new Row() }, 3); var grid = mounted.Grid;
        grid.Columns[0].CanUserReorder = false; Assert.IsFalse(grid.ReorderColumn(0, 2));
        grid.RowHeightSelector = _ => 50; var accepted = grid.RowHeightSelector; var layout = grid.RowLayout;
        Assert.Throws<InvalidOperationException>(() => grid.RowHeightSelector = _ => double.NaN);
        Assert.AreSame(accepted, grid.RowHeightSelector); Assert.AreSame(layout, grid.RowLayout); Assert.AreEqual(100d, grid.RowExtent);
    }
    [TestMethod]
    public void SharedXamlSampleIsLazyAndItsTypedEditorAndDetailsFactoriesAreUsable()
    {
        using var scene = new DrawingScene(null); using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(scene);
        using var page = new MicroSugar.Mxui.RenderSample.RenderSampleDataGrid();
        var model = (MicroSugar.Mxui.RenderSample.RenderSampleDataGridModel)page.DataContext!;
        Assert.AreEqual(0, model.Rows.CreatedRowCount); scene.Children.Add(page);
        page.Measure(1000, 1000); page.Arrange(new Rect(0, 0, 1000, 1000));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var grid = DrawingTemplatedControl.EnumerateGeneratedTree(page).OfType<DrawingDataGrid>().Single();
        grid.Measure(800, 360); grid.Arrange(new Rect(0, 0, 800, 360));
        Assert.IsTrue(model.Rows.CreatedRowCount < 30); grid.Select(0); grid.CurrentColumnIndex = 1;
        DrawingTextBox? editor = null; grid.PreparingCellForEdit += (_, args) => editor = (DrawingTextBox)args.Editor!;
        Assert.IsTrue(grid.BeginEdit()); editor!.Text = "静态 XAML draft";
        Assert.AreEqual("Item 1 中文", ((MicroSugar.Mxui.RenderSample.RenderSampleDataGridRowModel)model.Rows[0]!).Name);
        Assert.IsTrue(grid.CommitEdit()); Assert.AreEqual("静态 XAML draft", ((MicroSugar.Mxui.RenderSample.RenderSampleDataGridRowModel)model.Rows[0]!).Name);
        var details = DrawingTree.CreateDataTemplate(grid.RowDetailsTemplate!, model.Rows[0], grid);
        Assert.IsTrue(DrawingTemplatedControl.EnumerateGeneratedTree(details).OfType<DrawingTextBlock>().Any(text => text.Text?.Contains("静态 XAML draft") == true));
        foreach (var node in DrawingTemplatedControl.EnumerateGeneratedTree(details).Reverse()) if (!node.IsDisposed) node.Dispose();
        scene.Children.Remove(page);
    }
    [TestMethod]
    public void SceneHeaderDragCrossesAnotherHeaderWithoutSortingOrLeavingCapture()
    {
        using var mounted = new Mounted(new[] { new Row() }, 3); var grid = mounted.Grid; var column = grid.Columns[0];
        var header = DrawingTemplatedControl.EnumerateGeneratedTree(mounted.Part).OfType<DrawingDataGridColumnHeader>().First(h => h.SemanticColumnIndex == 0);
        var bounds = DrawingSemanticTree.GetBounds(mounted.Scene, header)!.Value;
        var start = new Point(bounds.X + 20, bounds.Y + 12);
        mounted.Scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = start.X, Y = start.Y, PointerId = 81, Button = MouseButton.Left });
        mounted.Scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = start.X + 330, Y = start.Y, PointerId = 81, Button = MouseButton.Left });
        Assert.IsTrue(header.IsPointerDragging);
        mounted.Scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse) { X = start.X + 330, Y = start.Y, PointerId = 81, Button = MouseButton.Left });
        Assert.AreSame(column, grid.Columns[2]); Assert.AreEqual(0, grid.SortDescriptions.Count); Assert.AreEqual(0, mounted.Scene.CaptureCount); Assert.IsFalse(header.IsPointerDragging);
    }
    [TestMethod]
    public void BulkGroupExpansionBuildsOneHeightIndex()
    {
        using var mounted = new Mounted(Enumerable.Range(0, 1000).Select(i => new Row { Name = (i % 100).ToString() }).ToArray(), 2); var grid = mounted.Grid;
        grid.GroupBy(new[] { new DrawingDataGridGroupDescription(grid.Columns[0].Binding!) });
        var version = grid.RowLayoutVersion; grid.SetGroupsExpanded(grid.Groups, false);
        Assert.AreEqual(version + 1, grid.RowLayoutVersion); Assert.AreEqual(0, grid.RealizedRowCount);
    }
    [TestMethod]
    public void VariableHeightIndexAndLazyDetailsReachBothEndpoints()
    {
        using var mounted = new Mounted(Enumerable.Range(0, 1000).Select(i => new Row { Amount = i }).ToArray(), 2); var grid = mounted.Grid;
        Assert.IsNull(grid.RowLayout); grid.RowHeightSelector = item => ((Row)item!).Amount % 2 == 0 ? 40 : 60;
        Assert.AreEqual(50000d, grid.RowExtent);
        var created = 0; DrawingBorder? details = null;
        grid.RowDetailsTemplate = new DrawingDataTemplate(_ => { created++; return details = new DrawingBorder { Height = 72 }; });
        grid.SetRowDetailsExpanded(999, true); Assert.AreEqual(0, created); Assert.AreEqual(50072d, grid.RowExtent);
        grid.ScrollTo(0, double.MaxValue); Assert.AreEqual(grid.RowExtent - mounted.Part.BodyHeight, mounted.Part.VerticalOffset, .001); Assert.AreEqual(1, created);
        grid.ScrollTo(0, 0); Assert.IsTrue(details!.IsDisposed); Assert.IsTrue(grid.RealizedRowCount < 10);
        grid.SetRowDetailsExpanded(999, false); Assert.AreEqual(50000d, grid.RowExtent);
    }
    [TestMethod]
    public void AdvancedHeightAndGroupingLayoutsSurviveCollectionClearAndReplacement()
    {
        var rows = new ObservableCollection<Row>(Enumerable.Range(0, 100).Select(i => new Row { Name = "G", Amount = i }));
        using var mounted = new Mounted(rows, 2); var grid = mounted.Grid;
        grid.RowHeightSelector = _ => 50; grid.GroupBy(new[] { new DrawingDataGridGroupDescription(grid.Columns[0].Binding!) });
        grid.ScrollTo(0, double.MaxValue); rows.Clear();
        Assert.AreEqual(0, grid.Rows.Count); Assert.AreEqual(0d, grid.RowExtent); Assert.AreEqual(0, grid.RealizedRowCount);
        rows.Add(new Row { Name = "Next" }); Assert.AreEqual(1, grid.Rows.Count); Assert.AreEqual(86d, grid.RowExtent);
        grid.ItemsSource = new[] { new Row { Name = "New" } }; Assert.AreEqual(1, grid.Rows.Count);
    }
    [TestMethod]
    public void AutoHeightOnlyMeasuresRealizedTemplatesAndSettles()
    {
        using var mounted = new Mounted(Enumerable.Range(0, 1000).Select(_ => new Row()).ToArray(), 2); var grid = mounted.Grid;
        var created = 0; grid.Columns[0].CellTemplate = new DrawingDataTemplate(_ => { created++; return new DrawingBorder { Height = 80 }; });
        grid.AutoRowHeight = true;
        for (var i = 0; i < 4; i++) grid.UpdateLayout();
        Assert.IsTrue(grid.RowLayout!.RowCellHeight(0) >= 80, $"First row height={grid.RowLayout.RowCellHeight(0)}; realized={grid.RealizedRowCount}; templates={created}"); Assert.IsTrue(created < 20, $"Templates={created}");
        var version = grid.RowLayoutVersion; grid.UpdateLayout(); Assert.AreEqual(version, grid.RowLayoutVersion);
    }
    [TestMethod]
    public void RawWriterRejectsWrongValueTypesWithoutThrowing()
    {
        var writer = (IDrawingDataGridValueWriter)new DrawingDataGridValueAccessor<Row, int>(row => row.Amount, (row, value) => row.Amount = value, DrawingDataGridValueParsers.Int32);
        Assert.IsFalse(writer.TrySetValue(new Row(), "wrong", out _)); Assert.IsFalse(writer.TrySetValue(new Row(), null, out _));
    }
}
