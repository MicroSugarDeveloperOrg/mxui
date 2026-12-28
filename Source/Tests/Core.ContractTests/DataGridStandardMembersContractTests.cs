using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Typography;
using Row = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Row;
using Mounted = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Mounted;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DataGridStandardMembersContractTests
{
    [TestMethod]
    public void RowEditEndingCanCancelAndRowEditEndedReportsTheAction()
    {
        var row = new Row { Name = "Before" }; using var mounted = new Mounted(new[] { row }, 2); var grid = mounted.Grid;
        var ended = new List<DataGridEditAction>();
        grid.RowEditEnded += (_, e) => { ended.Add(e.EditAction); Assert.AreSame(row, e.Item); };
        var veto = true;
        grid.RowEditEnding += (_, e) => { if (veto && e.EditAction == DataGridEditAction.Commit) e.Cancel = true; };
        grid.Select(0); Assert.IsTrue(grid.BeginRowEdit());
        Assert.IsFalse(grid.CommitRowEdit(), "A cancelled ending keeps the row in edit.");
        Assert.IsTrue(grid.IsRowEditing); Assert.AreEqual(0, ended.Count);
        veto = false;
        Assert.IsTrue(grid.CommitRowEdit());
        Assert.IsTrue(grid.BeginRowEdit()); Assert.IsTrue(grid.CancelRowEdit());
        CollectionAssert.AreEqual(new[] { DataGridEditAction.Commit, DataGridEditAction.Cancel }, ended);
    }

    [TestMethod]
    public void RowDetailsRaiseVisibilityLoadAndUnloadAndRowsExposeIndexAndDetails()
    {
        var rows = Enumerable.Range(0, 3).Select(i => new Row { Name = "R" + i }).ToArray();
        using var mounted = new Mounted(rows, 2); var grid = mounted.Grid;
        grid.RowDetailsTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock { Text = "details" });
        var visibility = new List<(int Row, bool Visible)>(); var loaded = 0; var unloaded = 0;
        grid.RowDetailsVisibilityChanged += (_, e) => visibility.Add((e.RowIndex, e.IsVisible));
        grid.LoadingRowDetails += (_, e) => { loaded++; Assert.IsNotNull(e.DetailsElement); };
        grid.UnloadingRowDetails += (_, _) => unloaded++;
        grid.SetRowDetailsExpanded(1, true); grid.Arrange(new Rect(0, 0, 420, 260)); grid.UpdateLayout();
        CollectionAssert.AreEqual(new[] { (1, true) }, visibility);
        Assert.AreEqual(1, loaded);
        var container = mounted.Part.RealizedRows.Single(r => r.Index == 1);
        Assert.IsTrue(container.AreDetailsVisible);
        container.AreDetailsVisible = false; grid.Arrange(new Rect(0, 0, 420, 260)); grid.UpdateLayout();
        Assert.AreEqual((1, false), visibility[^1]);
        Assert.AreEqual(1, unloaded, "Collapsing releases the details element.");
    }

    [TestMethod]
    public void ReorderingReportsDisplayIndexChangesAndCellPressesReachTheGrid()
    {
        using var mounted = new Mounted(new[] { new Row { Name = "A" } }, 3); var grid = mounted.Grid;
        var moved = new List<string?>(); grid.ColumnDisplayIndexChanged += (_, e) => moved.Add(e.Column.Header);
        var first = grid.Columns[0];
        Assert.IsTrue(grid.ReorderColumn(0, 2));
        Assert.AreEqual(3, moved.Count, "Every column between the old and new positions changed index.");
        Assert.AreSame(first, grid.Columns[2]);
        DataGridCellPointerPressedEventArgs? pressed = null; grid.CellPointerPressed += (_, e) => pressed = e;
        var cell = (DrawingDataGridCell)mounted.Part.FindCell(0, 0)!;
        DrawingInputRoutedEvents.RaisePointer(cell, DrawingInputRoutedEvents.PointerPressed, new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = 2, Y = 2 });
        Assert.AreSame(cell, pressed?.Cell); Assert.AreEqual(0, pressed!.RowIndex);
    }

    [TestMethod]
    public void TextColumnFontAndForegroundStyleItsCells()
    {
        using var mounted = new Mounted(new[] { new Row { Name = "A" } }, 2); var grid = mounted.Grid;
        var column = (DrawingDataGridTextColumn)grid.Columns[0];
        column.FontSize = 22; column.FontWeight = FontWeight.Bold; column.FontStretch = FontStretch.Condensed; column.Foreground = Media.Brushes.Red;
        grid.Arrange(new Rect(0, 0, 420, 260)); grid.UpdateLayout();
        var cell = (DrawingDataGridCell)mounted.Part.FindCell(0, 0)!;
        Assert.AreEqual(22d, cell.FontSize); Assert.AreEqual(FontWeight.Bold, cell.FontWeight);
        Assert.AreEqual(FontStretch.Condensed, cell.FontStretch); Assert.AreSame(Media.Brushes.Red, cell.Foreground);
        var other = (DrawingDataGridCell)mounted.Part.FindCell(0, 1)!;
        Assert.AreNotEqual(22d, other.FontSize, "Other columns keep the grid font.");
        column.FontSize = null; grid.Arrange(new Rect(0, 0, 420, 260)); grid.UpdateLayout();
        Assert.AreEqual(other.FontSize, ((DrawingDataGridCell)mounted.Part.FindCell(0, 0)!).FontSize, "Clearing the column value restores the inherited font.");
    }

    [TestMethod]
    public void CopyingRowClipboardContentCanRewriteCopiedCells()
    {
        using var mounted = new Mounted(new[] { new Row { Name = "Alpha", Amount = 1 }, new Row { Name = "Beta", Amount = 2 } }, 2); var grid = mounted.Grid;
        grid.Select(0);
        var headerRows = 0;
        grid.CopyingRowClipboardContent += (_, e) =>
        {
            if (e.IsColumnHeadersRow) { headerRows++; return; }
            e.ClipboardRowContent[0] = new DataGridClipboardCellContent(e.Item, e.ClipboardRowContent[0].Column, "X-" + e.ClipboardRowContent[0].Content);
        };
        var text = grid.CopySelectionText(includeHeaders: true);
        Assert.AreEqual(1, headerRows);
        StringAssert.Contains(text, "X-Alpha");
        using var export = new StringWriter(); grid.Export(export);
        Assert.IsFalse(export.ToString().Contains("X-"), "Only clipboard copies raise the event.");
    }

    [TestMethod]
    public void RowGroupHeadersRaiseLoadingAndUnloading()
    {
        var rows = new[] { "A", "A", "B" }.Select(name => new Row { Name = name }).ToArray();
        using var mounted = new Mounted(rows, 2); var grid = mounted.Grid;
        var loaded = new List<DrawingDataGridRowGroupHeader>(); var unloaded = new List<DrawingDataGridRowGroupHeader>();
        grid.LoadingRowGroup += (_, e) => loaded.Add(e.RowGroupHeader);
        grid.UnloadingRowGroup += (_, e) => unloaded.Add(e.RowGroupHeader);
        grid.GroupBy(new[] { new DrawingDataGridGroupDescription(grid.Columns[0].Binding!, "Name") });
        grid.Arrange(new Rect(0, 0, 420, 260)); grid.UpdateLayout();
        Assert.AreEqual(2, loaded.Count, "One header per visible group.");
        grid.GroupBy(Array.Empty<DrawingDataGridGroupDescription>());
        grid.Arrange(new Rect(0, 0, 420, 260)); grid.UpdateLayout();
        CollectionAssert.AreEquivalent(loaded, unloaded, "Removing grouping releases every header.");
    }

    [TestMethod]
    public void RowGroupHeaderOptionsComposeLabelAndIndent()
    {
        var rows = new[] { "A", "A", "B" }.Select(name => new Row { Name = name }).ToArray();
        using var mounted = new Mounted(rows, 2); var grid = mounted.Grid;
        var headers = new List<DrawingDataGridRowGroupHeader>();
        grid.LoadingRowGroup += (_, e) => headers.Add(e.RowGroupHeader);
        grid.GroupBy(new[] { new DrawingDataGridGroupDescription(grid.Columns[0].Binding!, "Name") });
        grid.Arrange(new Rect(0, 0, 420, 260)); grid.UpdateLayout();
        var header = headers[0];
        Assert.AreEqual("▼ Name A (2)", header.Content);
        header.IsPropertyNameVisible = false; header.ItemCountFormat = "[{0} rows]";
        Assert.AreEqual("▼ A [2 rows]", header.Content);
        header.IsItemCountVisible = false; header.IsPropertyNameVisible = true; header.PropertyName = "Who";
        Assert.AreEqual("▼ Who A", header.Content);
        Assert.AreEqual(0d, header.Indent, "Top-level groups are not indented.");
        header.SublevelIndent = 12; Assert.AreEqual(0d, header.Indent);
    }

    [TestMethod]
    public void CustomSortComparerOrdersWholeItems()
    {
        var rows = new[] { "bb", "a", "ccc" }.Select(name => new Row { Name = name }).ToArray();
        using var mounted = new Mounted(rows, 2); var grid = mounted.Grid; var column = grid.Columns[0];
        column.CustomSortComparer = Comparer<object>.Create((left, right) => ((Row)left).Name.Length.CompareTo(((Row)right).Name.Length) * -1);
        grid.SortBy(column);
        CollectionAssert.AreEqual(new[] { "ccc", "bb", "a" }, Enumerable.Range(0, 3).Select(i => ((Row)grid.Rows[i]!).Name).ToArray());
        column.CustomSortComparer = null;
        CollectionAssert.AreEqual(new[] { "a", "bb", "ccc" }, Enumerable.Range(0, 3).Select(i => ((Row)grid.Rows[i]!).Name).ToArray(), "Clearing re-sorts by the Binding.");
    }

    [TestMethod]
    public void ClipboardContentBindingReplacesCopiedTextOnly()
    {
        using var mounted = new Mounted(new[] { new Row { Name = "A", Amount = 7 } }, 2); var grid = mounted.Grid;
        grid.Columns[0].ClipboardContentBinding = new DrawingDataGridValueAccessor<Row, string>(row => "id-" + row.Name);
        grid.Select(0);
        Assert.AreEqual("id-A\t7", grid.CopySelectionText().TrimEnd());
        var export = new StringWriter(); grid.Export(export, false, false, '\t');
        StringAssert.StartsWith(export.ToString(), "A\t7", "Export keeps the displayed values.");
    }

    [TestMethod]
    public void DisplayIndexTracksAndMovesColumns()
    {
        using var mounted = new Mounted(new[] { new Row { Name = "A" } }, 3); var grid = mounted.Grid;
        var first = grid.Columns[0]; var changes = 0;
        first.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(DrawingDataGridColumn.DisplayIndex)) changes++; };
        Assert.AreEqual(0, first.DisplayIndex); Assert.AreEqual(2, grid.Columns[2].DisplayIndex);
        first.DisplayIndex = 2;
        Assert.AreSame(first, grid.Columns[2]); Assert.AreEqual(2, first.DisplayIndex); Assert.IsTrue(changes > 0);
        grid.Columns.Remove(first);
        Assert.AreEqual(-1, first.DisplayIndex);
        Assert.Throws<InvalidOperationException>(() => first.DisplayIndex = 0);
    }

    [TestMethod]
    public void HeaderPointerEventsReachTheColumn()
    {
        using var mounted = new Mounted(new[] { new Row { Name = "A" } }, 2); var grid = mounted.Grid;
        grid.UpdateLayout();
        var header = DrawingTemplatedControl.EnumerateGeneratedTree(mounted.Part).OfType<DrawingDataGridColumnHeader>().First(h => h.SemanticColumnIndex == 0);
        var log = new List<string>();
        grid.Columns[0].HeaderPointerPressed += (sender, _) => log.Add("pressed:" + ReferenceEquals(sender, header));
        grid.Columns[0].HeaderPointerReleased += (_, _) => log.Add("released");
        DrawingInputRoutedEvents.RaisePointer(header, DrawingInputRoutedEvents.PointerPressed, new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = 2, Y = 2 });
        DrawingInputRoutedEvents.RaisePointer(header, DrawingInputRoutedEvents.PointerReleased, new PointerEventArgs(PointerPhase.Released, PointerDeviceType.Mouse) { X = 2, Y = 2 });
        CollectionAssert.AreEqual(new[] { "pressed:True", "released" }, log);
    }

    [TestMethod]
    public void UnfrozenRowDetailsAndGroupHeadersScrollWithTheColumns()
    {
        var rows = Enumerable.Range(0, 3).Select(i => new Row { Name = i < 2 ? "A" : "B" }).ToArray();
        using var mounted = new Mounted(rows); var grid = mounted.Grid;
        IDrawingElement? details = null;
        grid.RowDetailsTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock { Text = "details" });
        grid.LoadingRowDetails += (_, e) => details = e.DetailsElement;
        var headers = new List<DrawingDataGridRowGroupHeader>(); grid.LoadingRowGroup += (_, e) => headers.Add(e.RowGroupHeader);
        grid.GroupBy(new[] { new DrawingDataGridGroupDescription(grid.Columns[0].Binding!, "Name") });
        grid.SetRowDetailsExpanded(0, true);
        void Layout() { grid.Arrange(new Rect(0, 0, 420, 260)); grid.UpdateLayout(); }
        Layout(); grid.ScrollTo(300, 0); Layout();
        var presenter = (DrawingElement)details!.VisualParent!;
        Assert.AreEqual(0d, presenter.LayoutRect.X, "Frozen by default: details stay in the viewport.");
        Assert.AreEqual(0d, headers[0].LayoutRect.X);
        grid.AreRowDetailsFrozen = false; grid.AreRowGroupHeadersFrozen = false; Layout();
        Assert.AreEqual(-300d, presenter.LayoutRect.X, 0.5); Assert.IsTrue(presenter.LayoutRect.Width >= 2400);
        Assert.AreEqual(-300d, headers[0].LayoutRect.X, 0.5);
        grid.ScrollTo(100, 0); Layout();
        Assert.AreEqual(-100d, presenter.LayoutRect.X, 0.5); Assert.AreEqual(-100d, headers[0].LayoutRect.X, 0.5);
    }
}
