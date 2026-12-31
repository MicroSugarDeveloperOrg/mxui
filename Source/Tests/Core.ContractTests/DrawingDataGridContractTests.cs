using MicroSugar.Mxui.Media;
using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingDataGridContractTests
{
    [TestMethod]
    public void ResizeStripUsesOnlyRightEdgeAndAcceptsApplicationStyles()
    {
        using var m = new Mounted(new[] { new Row { Name = "A" } }, 2);
        var grid = m.Grid;
        var header = DrawingTemplatedControl.EnumerateGeneratedTree(m.Part).OfType<DrawingDataGridColumnHeader>().First();
        var separator = DrawingTemplatedControl.EnumerateGeneratedTree(header).OfType<DrawingBorder>()
            .Single(b => b.Width == 1 && !b.IsHitTestVisible);
        Assert.IsTrue(header.AreSeparatorsVisible && separator.IsVisible);
        Assert.AreEqual(1d, separator.LayoutRect.Width);
        m.Scene.Styles.Add(new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingDataGridColumnHeader>(),
            [new DrawingStyleSetter(DrawingDataGridColumnHeader.AreSeparatorsVisibleProperty, false)])]));
        grid.UpdateLayout();
        Assert.IsFalse(separator.IsVisible);
        var column = grid.Columns[0];
        var thumb = header.TemplateNameScope!.Get<DrawingThumb>("PART_ResizeThumb");
        Assert.AreEqual(Brushes.Transparent, thumb.Background);
        Assert.AreEqual(header.LayoutRect.Height, thumb.LayoutRect.Height);
        Assert.AreEqual(6d, thumb.LayoutRect.Width);
        var line = thumb.TemplateNameScope!.Get<DrawingBorder>("PART_Line");
        Assert.AreEqual(0d, line.Opacity);
        Assert.AreEqual(2d, line.LayoutRect.Width);
        double x = thumb.LayoutRect.Width / 2, y = thumb.LayoutRect.Height / 2;
        for (IDrawingElement? v = thumb; v != null && v != m.Scene; v = v.VisualParent)
        {
            x += v.LayoutRect.X;
            y += v.LayoutRect.Y;
        }
        PointerEventArgs Pointer(PointerPhase phase, double dx = 0) =>
            new(phase, PointerDeviceType.Mouse) { PointerId = 7, X = x + dx, Y = y, Button = MouseButton.Left };
        m.Scene.OnPointerMoved(Pointer(PointerPhase.Moved));
        Assert.AreEqual(1d, line.Opacity);
        var width = column.Width.Value;
        m.Scene.OnPointerPressed(Pointer(PointerPhase.Pressed));
        m.Scene.OnPointerMoved(Pointer(PointerPhase.Moved, 12));
        Assert.AreEqual(1d, line.Opacity);
        m.Scene.OnPointerReleased(Pointer(PointerPhase.Released, 12));
        Assert.AreEqual(width + 12, column.Width.Value);
        m.Scene.OnPointerMoved(Pointer(PointerPhase.Moved, -30));
        Assert.AreEqual(0d, line.Opacity);
        m.Scene.Styles.Add(new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingThumb>(),
            [new DrawingStyleSetter(DrawingElement.BackgroundProperty, Brushes.Blue),
             new DrawingStyleSetter(DrawingElement.BorderBrushProperty, Brushes.Red)])]));
        grid.UpdateLayout();
        Assert.AreEqual(Brushes.Blue, thumb.Background);
        Assert.AreEqual(Brushes.Red, line.Background);
        grid.CanUserResizeColumns = false;
        grid.UpdateLayout();
        Assert.IsFalse(thumb.IsVisible);
        grid.CanUserResizeColumns = true;
        column.CanUserResize = false;
        grid.UpdateLayout();
        Assert.IsFalse(thumb.IsVisible);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ViewportTemplatesActivateAfterAllRowsArePreparedAndCanDisposeTheGridReentrantly(bool disposeOnBuild)
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        using var grid = new DrawingDataGrid { Width = 420, Height = 260 };
        var builds = 0; var rowsAtFirstBuild = 0;
        grid.Resources[typeof(DrawingDataGridCell)] = new DrawingControlTheme(typeof(DrawingDataGridCell),
            new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.Scope,
                [new DrawingStyleSetter(DrawingContentControl.PaddingProperty, new Thickness(11))])]),
            new DrawingControlTemplate(_ =>
            {
                builds++;
                var part = grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter");
                if (builds == 1)
                {
                    rowsAtFirstBuild = part.RealizedRows.Count;
                    Assert.IsTrue(rowsAtFirstBuild > 1, "The shared viewport must be prepared before the first cell theme activates.");
                    Assert.IsTrue(part.RealizedRows.All(row => row.Item is not null && row.RealizedCells.Count > 0));
                    if (disposeOnBuild) grid.Dispose();
                }
                return new DrawingContentPresenter { Theme = null };
            }, context => context.Bind((DrawingElement)context.Root,
                DrawingContentPresenter.PaddingProperty, DrawingContentControl.PaddingProperty)));
        for (var i = 0; i < 20; i++) grid.Columns.Add(new DrawingDataGridTextColumn
        { Width = GridLength.Pixels(120), Binding = new DrawingDataGridValueAccessor<int, string>(value => value.ToString()) });
        grid.ItemsSource = Enumerable.Range(0, 100000).ToArray(); scene.Children.Add(grid);
        scene.Arrange(new Rect(0, 0, 700, 500)); scene.OnLoaded(); grid.Arrange(new Rect(0, 0, 420, 260));
        Assert.IsTrue(builds > 0);
        if (disposeOnBuild) { Assert.IsTrue(grid.IsDisposed); Assert.AreEqual(0, scene.Children.Count); }
        else
        {
            var part = grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter");
            foreach (var cell in part.RealizedRows.SelectMany(row => row.RealizedCells))
            {
                Assert.AreEqual(new Thickness(11), cell.Padding);
                Assert.AreEqual(new Thickness(11), ((DrawingContentPresenter)cell.TemplateRoot!).Padding);
                Assert.IsTrue(cell.TemplateRoot.LayoutRect.Width > 0, "Styled templates must be laid out before Arrange returns.");
            }
            Assert.AreEqual(part.RealizedCellCount, builds);
        }
        Assert.IsFalse(DrawingStyleUpdateBatch.IsActive);
    }

    [TestMethod]
    public void OwnedCellsRetireWithoutDetachingAndRebindingTheirLiveTemplatesFirst()
    {
        var model = new Row { Name = "owned", Amount = 5 };
        using var mounted = new Mounted(new[] { model }, 2);
        var cells = mounted.Part.RealizedRows.SelectMany(row => row.RealizedCells).ToArray();
        Assert.IsTrue(cells.Length > 0);
        var retired = 0;
        foreach (var cell in cells)
        {
            Assert.IsNotNull(cell.TemplateRoot);
            cell.TemplateRoot.Disposed += (_, _) =>
            {
                retired++;
                Assert.IsTrue(cell.IsDisposed, "Retiring owned cells must not rebind/withdraw a live template merely to destroy it next.");
            };
        }
        mounted.Grid.Dispose();
        Assert.AreEqual(cells.Length, retired);
        Assert.IsTrue(cells.All(cell => cell.IsDisposed && cell.VisualParent is null));
        Assert.AreEqual(0, model.Subscribers);
    }

    [TestMethod]
    public void RealizedRowInputUsesBoundDataWhileEnabledPolicyAndRefreshStayLive()
    {
        var source = new IndexedRows(1000); using var mounted = new Mounted(source, 5);
        var grid = mounted.Grid; var row = mounted.Part.RealizedRows.First();
        grid.ItemEnabledSelector = item => ((Row)item!).Amount != 42;
        source.Reads = 0;
        for (var i = 0; i < 200; i++) Assert.IsTrue(row.IsInputEnabled);
        Assert.AreEqual(0, source.Reads, "Retained input-state checks must not reread an indexed source.");
        source.Values[row.ItemIndex].Amount = 42;
        Assert.IsFalse(row.IsInputEnabled, "The policy result itself must never be cached.");
        source.Values[row.ItemIndex].Amount = 4; Assert.IsTrue(row.IsInputEnabled);
        var replacement = new Row { Name = "replacement", Amount = 42 };
        source.Values[row.ItemIndex] = replacement;
        grid.RefreshItems();
        Assert.IsFalse(row.IsInputEnabled); Assert.AreSame(replacement, row.Item);
        source.Reads = 0;
        for (var i = 0; i < 200; i++) Assert.IsFalse(row.IsInputEnabled);
        Assert.AreEqual(0, source.Reads);
    }

    [TestMethod]
    public void TableSemanticsAreViewportBoundedIndexedAndRejectRecycledNodeActions()
    {
        var source = new IndexedRows(100000); using var mounted = new Mounted(source, 1000); var grid = mounted.Grid;
        grid.AutomationName = "Inventory";
        using var bridge = new DrawingSemanticBridge(() => { }, deferUpdates: true); bridge.SetRoot(mounted.Scene);
        var snapshot = bridge.Snapshot(); var table = snapshot.Single(node => node.Role == DrawingSemanticRole.DataGrid);
        Assert.AreEqual("Inventory", table.Name); Assert.AreEqual(100000, table.RowCount); Assert.AreEqual(1000, table.ColumnCount);
        Assert.IsFalse(table.CanSelectMultiple);
        grid.SelectionMode = SelectionMode.Multiple;
        Assert.IsTrue(bridge.Snapshot().Single(node => node.Id == table.Id).CanSelectMultiple);
        Assert.IsTrue(snapshot.Count < 100); Assert.IsTrue(snapshot.Where(node => node.Role == DrawingSemanticRole.ColumnHeader).All(node => node.ParentId != table.Id));
        var oldCell = snapshot.Single(node => node.Role == DrawingSemanticRole.Cell && node.RowIndex == 0 && node.ColumnIndex == 0);
        source.Reads = 0; var id = bridge.GetTableCell(table.Id, 99999, 999);
        Console.WriteLine($"Far semantic cell: source reads={source.Reads}, realized rows={grid.RealizedRowCount}, cells={grid.RealizedCellCount}.");
        Assert.IsTrue(id > 0); Assert.IsTrue(source.Reads < 100); Assert.IsTrue(bridge.Snapshot().Count < 100);
        Assert.IsFalse(bridge.Invoke(oldCell.Id), "A retired cell ID must not activate the recycled visual's new item.");
        Assert.IsTrue(bridge.TryGetNode(id, out var cell)); Assert.AreEqual(99999, cell.RowIndex); Assert.AreEqual(999, cell.ColumnIndex);
        Assert.IsTrue(bridge.Select(id)); Assert.AreEqual(99999, grid.CurrentRowIndex); Assert.AreEqual(999, grid.CurrentColumnIndex);
        Assert.IsTrue(bridge.TryGetTableCellValue(id, out var value, out var readOnly)); Assert.AreEqual("99999", value); Assert.IsFalse(readOnly);
        Assert.IsFalse(bridge.SetTableCellValue(id, "-1")); Assert.IsTrue(grid.IsEditing); Assert.IsNotNull(grid.EditError);
        grid.IsEnabled = false; Assert.IsFalse(bridge.SetTableCellValue(id, "13")); grid.IsEnabled = true;
        Assert.IsTrue(bridge.SetTableCellValue(id, "12")); Assert.AreEqual(12, source.Values[99999].Amount);
        Assert.IsTrue(bridge.TryGetTableCellValue(id, out value, out readOnly));
        Assert.AreEqual("12", value); Assert.IsFalse(readOnly);
        Assert.AreEqual(id, bridge.GetTableCell(table.Id, 99999, 999));
        grid.IsReadOnly = true; Assert.IsFalse(bridge.SetTableCellValue(id, "13"));
        grid.IsEnabled = false; Assert.IsFalse(bridge.Select(id)); grid.IsEnabled = true;
        Assert.AreEqual(0, bridge.GetTableCell(table.Id, -1, 0));
        grid.Columns[999].IsVisible = false; Assert.AreEqual(0, bridge.GetTableCell(table.Id, 99999, 999));
        mounted.Scene.Children.Remove(grid); Assert.IsFalse(bridge.Select(id)); Assert.AreEqual(0, bridge.Snapshot().Count);
    }
    [TestMethod]
    public void TableSemanticSelectionSupportsAddRemoveAndToggleModesWithoutTogglingSelect()
    {
        using var mounted = new Mounted(new[] { new Row(), new Row(), new Row() }, 2); var grid = mounted.Grid;
        grid.SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle;
        var first = (IDrawingSemanticTableCellElement)mounted.Part.FindCell(0, 0)!;
        var second = (IDrawingSemanticTableCellElement)mounted.Part.FindCell(1, 1)!;
        Assert.IsTrue(first.SelectSemantic(true)); Assert.IsTrue(first.SelectSemantic(true)); Assert.IsTrue(first.SemanticIsSelected);
        Assert.IsTrue(second.SelectSemantic(true, true)); CollectionAssert.AreEqual(new[] { 0, 1 }, grid.SelectedIndexes.ToArray());
        Assert.IsTrue(first.SelectSemantic(false)); CollectionAssert.AreEqual(new[] { 1 }, grid.SelectedIndexes.ToArray());
    }
    [TestMethod]
    public void FrozenColumnsRemainStationaryAndBothBandsStayViewportBounded()
    {
        var source = new IndexedRows(100000); using var mounted = new Mounted(source, 1000); var grid = mounted.Grid; var part = mounted.Part;
        grid.FrozenColumnCount = 2; grid.Arrange(new Rect(0, 0, 420, 260));
        var frozen = part.FindCell(0, 0)!; var root = frozen.TemplateRoot; source.Reads = 0;
        grid.ScrollTo(double.MaxValue, 0);
        Console.WriteLine($"Frozen horizontal scroll: source reads={source.Reads}, realized rows={grid.RealizedRowCount}, cells={grid.RealizedCellCount}.");
        Assert.AreSame(frozen, part.FindCell(0, 0)); Assert.AreSame(root, frozen.TemplateRoot); Assert.AreEqual(0d, frozen.LayoutRect.X);
        Assert.IsNotNull(part.FindCell(0, 999)); Assert.IsTrue(part.RealizedCellCount <= part.RealizedRows.Count * 6); Assert.AreEqual(0, source.Reads);
        Assert.AreEqual(part.ScrollingExtentWidth - part.ScrollingViewportWidth, part.HorizontalOffset, .001);
        var table = (IDrawingSemanticTableElement)grid; Assert.AreSame(frozen, table.GetSemanticCell(0, 0));
        Assert.IsTrue(part.HorizontalOffset > 100000, "Locating a frozen cell must not reset horizontal scroll.");
        grid.Columns[0].IsVisible = false; grid.ScrollTo(1000, 0);
        Assert.IsNull(part.FindCell(0, 0)); Assert.AreEqual(0d, part.FindCell(0, 1)!.LayoutRect.X);
        grid.FrozenColumnCount = 1000; grid.ScrollTo(double.MaxValue, 0);
        Assert.AreEqual(0d, part.HorizontalOffset); Assert.IsTrue(part.RealizedCellCount <= part.RealizedRows.Count * 4, "Huge frozen declarations cannot materialize all columns.");
        grid.FrozenColumnCount = 0; grid.ScrollTo(double.MaxValue, 0); Assert.IsNotNull(part.FindCell(0, 999));
        grid.FrozenColumnCount = -1; Assert.AreEqual(0, grid.FrozenColumnCount, "Invalid bindable values leave the accepted value unchanged.");
    }
    [TestMethod]
    public void NarrowViewportMovesFrozenPrefixTogetherAndKeepsTheLiveEditor()
    {
        var source = new ObservableCollection<Row> { new() { Name = "Original", Amount = 10 }, new() { Name = "Merge" } };
        using var mounted = new Mounted(source, 8);
        var grid = mounted.Grid;
        var part = mounted.Part;
        grid.FrozenColumnCount = 2;
        grid.SetMergedCells([new DrawingDataGridMerge(1, 0, 1, 2)]);
        grid.UpdateLayout();
        var merged = part.RealizedMergedCells.Single();
        var frozenParent = merged.VisualParent;
        grid.SelectedIndex = 0;
        Assert.IsTrue(grid.BeginEdit());
        var cell = part.FindCell(0, 0)!;
        var editor = (DrawingTextBox)cell.Content!;
        editor.Text = "Retained draft";

        grid.Width = 215;
        grid.Arrange(new Rect(0, 0, 215, 260));
        Assert.AreEqual(2, grid.FrozenColumnCount);
        Assert.AreEqual(0d, part.FrozenExtentWidth);
        Assert.AreSame(cell, part.FindCell(0, 0));
        Assert.AreSame(editor, mounted.Scene.FocusedElement);
        Assert.AreSame(merged, part.RealizedMergedCells.Single());
        Assert.AreNotSame(frozenParent, merged.VisualParent);

        grid.Width = 420;
        grid.Arrange(new Rect(0, 0, 420, 260));
        Assert.AreEqual(240d, part.FrozenExtentWidth);
        Assert.AreSame(frozenParent, merged.VisualParent);
        Assert.AreSame(editor, mounted.Scene.FocusedElement);
        Assert.AreEqual("Retained draft", editor.Text);
        Assert.IsTrue(grid.CommitEdit());
        Assert.AreEqual("Retained draft", source[0].Name);

        grid.Width = 215;
        grid.Arrange(new Rect(0, 0, 215, 260));
        grid.CurrentColumnIndex = 2;
        Assert.IsTrue(grid.BeginEdit());
        Assert.IsTrue(part.HorizontalOffset > 0);
        grid.CancelEdit();
        Assert.AreEqual(10, source[0].Amount);
    }

    [TestMethod]
    public void MultiColumnSortIsStablePreservesOccurrencesAndUpdatesOnlyNewKeys()
    {
        var a = new Row { Name = "A", Amount = 1 }; var b = new Row { Name = "A", Amount = 3 }; var c = new Row { Name = "B", Amount = 0 };
        var source = new ObservableCollection<Row> { a, b, a, c }; using var mounted = new Mounted(source, 2); var grid = mounted.Grid;
        grid.SelectionMode = SelectionMode.Multiple; grid.Select(2); grid.Select(3, toggle: true);
        var reads = 0; grid.Columns[0].Binding = new DrawingDataGridValueAccessor<Row, string>(row => { reads++; return row.Name; });
        grid.Columns[1].Binding = new DrawingDataGridValueAccessor<Row, int>(row => { reads++; return row.Amount; });
        grid.SortByColumns(new[] { new DrawingDataGridSortDescription(grid.Columns[0]), new DrawingDataGridSortDescription(grid.Columns[1], ListSortDirection.Descending) });
        CollectionAssert.AreEqual(new[] { b, a, a, c }, grid.Rows.Cast<Row>().ToArray());
        CollectionAssert.AreEqual(new[] { 2, 3 }, grid.SelectedIndexes.ToArray()); Assert.AreEqual(2, grid.SortDescriptions.Count);
        reads = 0; var next = new Row { Name = "A", Amount = 4 }; source.Insert(1, next);
        Assert.AreSame(next, grid.Rows[0]); Assert.IsTrue(reads <= 12, "Incremental insertion projects the new keys plus bounded visible cells, not all sort keys.");
        source.Move(0, 3); Assert.AreSame(next, grid.Rows[0]); Assert.IsTrue(grid.SelectedItems.Contains(a)); Assert.IsTrue(grid.SelectedItems.Contains(c));
        grid.Columns.RemoveAt(1); Assert.AreEqual(1, grid.SortDescriptions.Count);
        grid.SortBy(null); Assert.AreEqual(0, grid.SortDescriptions.Count); CollectionAssert.AreEqual(source.ToArray(), grid.Rows.Cast<Row>().ToArray());
        Assert.Throws<ArgumentException>(() => grid.SortByColumns(new[] { new DrawingDataGridSortDescription(grid.Columns[0]), new DrawingDataGridSortDescription(grid.Columns[0]) }));
        Assert.AreEqual(0, grid.SortDescriptions.Count, "An invalid sort request must not replace the accepted description.");
    }
    [TestMethod]
    public void FailingCustomComparerDoesNotPublishPartialSortOrBreakLaterSourceUpdates()
    {
        var a = new Row { Name = "B", Amount = 1 }; var b = new Row { Name = "A", Amount = 2 };
        var source = new ObservableCollection<Row> { a, b }; using var mounted = new Mounted(source, 2); var grid = mounted.Grid;
        grid.Columns[1].Binding = new DrawingDataGridValueAccessor<Row, int>(row => row.Amount,
            comparer: Comparer<int>.Create((_, _) => throw new InvalidOperationException("Invalid custom comparison.")));
        grid.SortBy(grid.Columns[0]); grid.Select(0);
        Assert.Throws<InvalidOperationException>(() => grid.SortByColumns(new[] { new DrawingDataGridSortDescription(grid.Columns[1]) }));
        Assert.AreSame(grid.Columns[0], grid.SortColumn); Assert.AreEqual(1, grid.SortDescriptions.Count);
        CollectionAssert.AreEqual(new[] { b, a }, grid.Rows.Cast<Row>().ToArray()); Assert.AreSame(b, grid.SelectedItem);
        var next = new Row { Name = "C", Amount = 3 }; source.Add(next);
        CollectionAssert.AreEqual(new[] { b, a, next }, grid.Rows.Cast<Row>().ToArray());
    }
    [TestMethod]
    public void ShiftHeaderActivationAddsAndTogglesOneSortKeyWithoutReplacingOthers()
    {
        using var mounted = new Mounted(new[] { new Row { Name = "A", Amount = 1 }, new Row { Name = "B", Amount = 2 } }, 2);
        var grid = mounted.Grid;
        var headers = DrawingTemplatedControl.EnumerateGeneratedTree(mounted.Part).OfType<DrawingDataGridColumnHeader>().OrderBy(header => header.SemanticColumnIndex).ToArray();
        headers[0].OnClick();
        headers[1].OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse) { PointerId = 119, X = 20, Y = 10, Button = MouseButton.Left, Modifiers = ModifierKeys.Shift });
        headers[1].OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse) { PointerId = 119, X = 20, Y = 10, Button = MouseButton.Left, Modifiers = ModifierKeys.Shift });
        Assert.AreEqual(2, grid.SortDescriptions.Count); Assert.AreSame(grid.Columns[0], grid.SortDescriptions[0].Column);
        headers[1].OnKeyDown(new(Key.Space, ModifierKeys.Shift)); headers[1].OnKeyUp(new(Key.Space, ModifierKeys.Shift));
        Assert.AreEqual(2, grid.SortDescriptions.Count); Assert.AreEqual(ListSortDirection.Descending, grid.SortDescriptions[1].Direction);
        headers[1].OnClick(); Assert.AreEqual(1, grid.SortDescriptions.Count); Assert.AreSame(grid.Columns[1], grid.SortColumn);
        headers[0].OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse) { PointerId = 120, X = 20, Y = 10, Button = MouseButton.Left, Modifiers = ModifierKeys.Shift });
        headers[0].OnPointerCancelled(); headers[0].InvokeSemantic();
        Assert.AreEqual(1, grid.SortDescriptions.Count); Assert.AreSame(grid.Columns[0], grid.SortColumn);
    }
    public sealed class Row : INotifyPropertyChanged
    {
        private string _name = ""; private int _amount;
        private Row? _child;
        public Row? Child { get => _child; set { _child = value; Publish(nameof(Child)); } }
        public string Name { get => _name; set { _name = value; Publish(nameof(Name)); } }
        public int Amount { get => _amount; set { if (value < 0) throw new ArgumentException("Amount must be nonnegative."); _amount = value; Publish(nameof(Amount)); } }
        public int Subscribers { get; private set; }
        private PropertyChangedEventHandler? _handlers;
        public event PropertyChangedEventHandler? PropertyChanged { add { Subscribers++; _handlers += value; } remove { Subscribers--; _handlers -= value; } }
        private void Publish(string name) => _handlers?.Invoke(this, new(name));
        public void Update(string value) { _name = value; Publish(nameof(Name)); }
    }
    // No enumeration is permitted: obtaining a far viewport must be O(viewport), not O(total rows).
    internal sealed class IndexedRows(int count) : IList
    {
        public readonly Dictionary<int, Row> Values = new(); public int Reads;
        public int Count => count;
        public object? this[int index] { get { Reads++; if (!Values.TryGetValue(index, out var row)) Values.Add(index, row = new Row { Name = "Row " + index, Amount = index }); return row; } set => throw new NotSupportedException(); }
        public bool IsReadOnly => true; public bool IsFixedSize => true; public bool IsSynchronized => false; public object SyncRoot => this;
        public IEnumerator GetEnumerator() => throw new AssertFailedException("An indexed DataGrid source must not be enumerated.");
        public int Add(object? value) => throw new NotSupportedException(); public void Clear() => throw new NotSupportedException();
        public bool Contains(object? value) => throw new NotSupportedException(); public int IndexOf(object? value) => throw new NotSupportedException();
        public void Insert(int index, object? value) => throw new NotSupportedException(); public void Remove(object? value) => throw new NotSupportedException();
        public void RemoveAt(int index) => throw new NotSupportedException(); public void CopyTo(Array array, int index) => throw new NotSupportedException();
    }
    internal sealed class Mounted : IDisposable
    {
        public DrawingScene Scene { get; } = new(); public DrawingDataGrid Grid { get; } = new() { Height = 260, Width = 420 };
        private readonly IDisposable _styles;
        public Mounted(IEnumerable source, int columns = 20)
        {
            _styles = AntDesignStyles.Attach(Scene);
            for (var i = 0; i < columns; i++) Grid.Columns.Add(i == 0 ? new DrawingDataGridTextColumn { Header = "Name", Width = GridLength.Pixels(120), Binding = new DrawingDataGridValueAccessor<Row, string>(r => r.Name, (r, value) => r.Name = value, DrawingDataGridValueParsers.String, nameof(Row.Name)) }
                : new DrawingDataGridTextColumn { Header = "Amount " + i, Width = GridLength.Pixels(120), Binding = new DrawingDataGridValueAccessor<Row, int>(r => r.Amount, (r, value) => r.Amount = value, DrawingDataGridValueParsers.Int32, nameof(Row.Amount)) });
            Grid.ItemsSource = source; Scene.Children.Add(Grid); Scene.Arrange(new Rect(0, 0, 700, 500)); Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty); Grid.Arrange(new Rect(0, 0, 420, 260));
        }
        public DrawingDataGridPresenter Part => Grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter");
        public void Dispose() { Scene.Children.Remove(Grid); Grid.Dispose(); _styles.Dispose(); Scene.Dispose(); }
    }
    [TestMethod]
    public void GridAndCellsAreLooklessAndColumnsAreNonvisualDeclarations()
    {
        using var grid = new DrawingDataGrid(); using var cell = new DrawingDataGridCell(); using var row = new DrawingDataGridRow();
        Assert.IsNull(grid.Template); Assert.IsNull(cell.Template); Assert.IsNull(row.Template); Assert.IsFalse(grid is IVirtualView);
        Assert.IsFalse(typeof(IDrawingElement).IsAssignableFrom(typeof(DrawingDataGridColumn)));
        Assert.Throws<InvalidOperationException>(() => { var column = new DrawingDataGridTextColumn(); grid.Columns.Add(column); grid.Columns.Add(column); });
    }
    [TestMethod]
    public void HundredThousandRowsAndThousandsOfColumnsStayViewportBoundedAndRecycle()
    {
        var source = new IndexedRows(100000); using var mounted = new Mounted(source, 1000); var grid = mounted.Grid; var part = mounted.Part;
        Assert.IsTrue(part.RealizedRows.Count <= 9); Assert.IsTrue(part.RealizedCellCount <= 9 * 6); Assert.IsTrue(source.Reads < 100);
        var cells = part.RealizedRows.SelectMany(row => row.RealizedCells).ToArray(); var roots = cells.Select(cell => cell.TemplateRoot).ToArray();
        source.Reads = 0; grid.SelectedIndex = 99999; grid.CurrentColumnIndex = 999; grid.ScrollIntoView(99999, 999);
        Assert.IsTrue(source.Reads < 100, "Selection and far scrolling must not read every row.");
        Assert.IsTrue(part.RealizedRows.All(row => row.ItemIndex > 99985)); Assert.IsTrue(part.RealizedCellCount <= 9 * 6);
        Assert.IsTrue(part.RealizedRows.SelectMany(row => row.RealizedCells).Any(cell => cells.Contains(cell)), "Do not allocate an entirely new viewport on scroll.");
        Assert.IsTrue(part.RealizedRows.SelectMany(row => row.RealizedCells).Where(cell => cells.Contains(cell)).All(cell => roots.Contains(cell.TemplateRoot)));
        foreach (var value in source.Values.Where(pair => pair.Key < 100)) Assert.AreEqual(0, value.Value.Subscribers);
    }
    [TestMethod]
    public void VisibleModelChangesUpdateOneCellAndOldModelsAreUnsubscribedOnRecycleAndDispose()
    {
        var source = new IndexedRows(10000); var mounted = new Mounted(source); var part = mounted.Part;
        var row = part.RealizedRows.Single(r => r.ItemIndex == 0); var cell = row.RealizedCells.Single(c => c.ColumnIndex == 0); var root = cell.TemplateRoot;
        source.Values[0].Update("Updated 中文"); Assert.AreEqual("Updated 中文", cell.DisplayText); Assert.AreSame(root, cell.TemplateRoot);
        mounted.Grid.ScrollTo(0, 1000); Assert.AreEqual(0, source.Values[0].Subscribers);
        mounted.Dispose(); Assert.IsTrue(source.Values.Values.All(value => value.Subscribers == 0));
    }
    [TestMethod]
    public void DataGridPseudoClassesFollowSortEditAndValidation()
    {
        var source = new ObservableCollection<Row> { new() { Name = "A", Amount = 10 } };
        using var mounted = new Mounted(source); var grid = mounted.Grid;
        static List<string> States(DrawingControl control) => control.StyleStates.ToList();
        CollectionAssert.DoesNotContain(States(grid), "empty-rows");
        CollectionAssert.DoesNotContain(States(grid), "empty-columns");
        var gridNotified = 0; grid.StyleChanged += (_, _) => gridNotified++;

        var headers = DrawingTemplatedControl.EnumerateGeneratedTree(mounted.Part).OfType<DrawingDataGridColumnHeader>().OrderBy(header => header.SemanticColumnIndex).ToArray();
        var headerPublished = new List<IReadOnlyCollection<string>>(); headers[0].StyleChanged += (_, _) => headerPublished.Add(headers[0].StyleStates);
        headers[0].OnClick();
        CollectionAssert.Contains(States(headers[0]), "sortascending");
        Assert.IsTrue(headerPublished.Any(states => states.Contains("sortascending")), "Sorting re-publishes header states.");
        CollectionAssert.DoesNotContain(States(headers[1]), "sortascending");
        headers[0].OnClick();
        CollectionAssert.Contains(States(headers[0]), "sortdescending");

        grid.SelectedIndex = 0; grid.CurrentColumnIndex = 1;
        var cell = mounted.Part.FindCell(0, 1)!;
        IDrawingElement? node = cell; while (node is not null and not DrawingDataGridRow) node = node.VisualParent;
        var row = (DrawingDataGridRow)node!;
        var rowNotified = 0; row.StyleChanged += (_, _) => rowNotified++;
        Assert.IsTrue(grid.BeginEdit());
        CollectionAssert.Contains(States(row), "editing");
        Assert.IsTrue(rowNotified > 0, "Starting an edit re-publishes the row states.");
        ((DrawingTextBox)cell.Content!).Text = "-1"; Assert.IsFalse(grid.CommitEdit());
        CollectionAssert.Contains(States(row), "invalid");
        CollectionAssert.Contains(States(grid), "invalid");
        grid.CancelEdit();
        CollectionAssert.DoesNotContain(States(row), "editing");
        CollectionAssert.DoesNotContain(States(row), "invalid");
        CollectionAssert.DoesNotContain(States(grid), "invalid");

        gridNotified = 0;
        source.Clear();
        CollectionAssert.Contains(States(grid), "empty-rows");
        Assert.IsTrue(gridNotified > 0, "Becoming empty re-matches grid styles.");
    }

    [TestMethod]
    public void EditingCommitsOrKeepsInvalidEditorAndCancelsWithoutTouchingModel()
    {
        var source = new ObservableCollection<Row> { new() { Name = "A", Amount = 10 }, new() { Name = "B", Amount = 20 } };
        using var mounted = new Mounted(source); var grid = mounted.Grid; grid.SelectedIndex = 0; grid.CurrentColumnIndex = 1;
        Assert.IsTrue(grid.BeginEdit()); var cell = mounted.Part.FindCell(0, 1)!; var editor = (DrawingTextBox)cell.Content!;
        editor.Text = "wrong"; Assert.IsFalse(grid.CommitEdit()); Assert.IsTrue(grid.IsEditing); Assert.IsNotNull(grid.EditError); Assert.AreEqual(10, source[0].Amount);
        var offset = mounted.Part.VerticalOffset; grid.ScrollTo(0, 10000); Assert.AreEqual(offset, mounted.Part.VerticalOffset); Assert.AreSame(editor, cell.Content);
        editor.Text = "-1"; Assert.IsFalse(grid.CommitEdit()); Assert.IsTrue(cell.HasError);
        editor.Text = "42"; Assert.IsTrue(grid.CommitEdit()); Assert.IsFalse(grid.IsEditing); Assert.AreEqual(42, source[0].Amount); Assert.IsTrue(editor.IsDisposed); Assert.AreEqual("42", cell.DisplayText);
        Assert.IsTrue(grid.BeginEdit()); ((DrawingTextBox)cell.Content!).Text = "99"; grid.CancelEdit(); Assert.AreEqual(42, source[0].Amount);
        grid.IsReadOnly = true; Assert.IsFalse(grid.BeginEdit()); grid.IsReadOnly = false; grid.Columns[1].IsReadOnly = true; Assert.IsFalse(grid.BeginEdit());
    }
    [TestMethod]
    public void SortIsStableCachesKeysAndPreservesSelectedOccurrencesWithoutMutatingSource()
    {
        var a = new Row { Name = "same", Amount = 2 }; var b = new Row { Name = "same", Amount = 1 }; var c = new Row { Name = "C", Amount = 3 };
        var source = new ObservableCollection<Row> { a, b, a, c }; using var mounted = new Mounted(source); var grid = mounted.Grid;
        grid.SelectionMode = SelectionMode.Multiple; grid.Select(2); grid.Select(3, toggle: true);
        var reads = 0; grid.Columns[1].Binding = new DrawingDataGridValueAccessor<Row, int>(r => { reads++; return r.Amount; });
        var before = reads; grid.SortBy(grid.Columns[1]);
        Assert.IsTrue(reads - before < 100, "Sort keys are projected once, not repeatedly through comparer reads.");
        Assert.AreSame(b, grid.Rows[0]); Assert.AreSame(a, grid.Rows[1]); Assert.AreSame(a, grid.Rows[2]); Assert.AreSame(c, grid.Rows[3]);
        CollectionAssert.AreEqual(new[] { 2, 3 }, grid.SelectedIndexes.ToArray()); CollectionAssert.AreEqual(new[] { a, b, a, c }, source.ToArray());
        grid.SortBy(grid.Columns[1], ListSortDirection.Descending); Assert.AreSame(c, grid.Rows[0]); CollectionAssert.AreEqual(new[] { 0, 2 }, grid.SelectedIndexes.ToArray());
        grid.SortBy(null); CollectionAssert.AreEqual(new[] { 2, 3 }, grid.SelectedIndexes.ToArray());
    }
    [TestMethod]
    public void CollectionInsertRemoveReplaceAndColumnMutationsDoNotReplaceGridTemplate()
    {
        var source = new ObservableCollection<Row> { new() { Name = "A" }, new() { Name = "B" } }; using var mounted = new Mounted(source);
        var grid = mounted.Grid; var root = grid.TemplateRoot; grid.SelectedIndex = 1; var selected = grid.SelectedItem;
        source.Insert(0, new Row { Name = "New" }); Assert.AreEqual(2, grid.SelectedIndex); Assert.AreSame(selected, grid.SelectedItem);
        source.RemoveAt(0); Assert.AreEqual(1, grid.SelectedIndex); source[1] = new Row { Name = "Replacement" }; Assert.AreEqual(-1, grid.SelectedIndex);
        grid.Columns[0].Width = GridLength.Star(1); grid.Columns[1].IsVisible = false; grid.Columns.Move(2, 0); grid.Columns.RemoveAt(3);
        Assert.AreSame(root, grid.TemplateRoot); Assert.IsTrue(mounted.Part.RealizedCellCount < 70);
        source.Clear(); Assert.AreEqual(0, mounted.Part.RealizedRows.Count);
    }
    [TestMethod]
    public void TypedTemplateVisualsAreRetargetedInsteadOfRecreatedOnScroll()
    {
        var source = new IndexedRows(10000); using var mounted = new Mounted(source, 1); var created = 0;
        mounted.Grid.Columns[0].CellTemplate = new DrawingDataTemplate(_ => { created++; return new DrawingTextBlock { Text = "Template" }; });
        var roots = mounted.Part.RealizedRows.SelectMany(row => row.RealizedCells).Select(cell => cell.Content).ToArray(); var before = created;
        mounted.Grid.ScrollTo(0, 1000); Assert.IsTrue(created <= before + 2, $"Overscan can grow by two rows, not recreate the viewport: before={before}, after={created}."); Assert.IsTrue(mounted.Part.RealizedRows.SelectMany(row => row.RealizedCells).Any(cell => roots.Contains(cell.Content)));
    }
    [TestMethod]
    public void NestedAccessorRewiresAndRecyclingUnsubscribesAllOldPathSources()
    {
        var a = new Row { Name = "A" }; var b = new Row { Name = "B" }; var parent = new Row { Child = a };
        using var mounted = new Mounted(new[] { parent }, 1);
        mounted.Grid.Columns[0].Binding = new DrawingDataGridValueAccessor<Row, string?>(r => r.Child?.Name, propertyName: nameof(Row.Child),
            path: new DrawingDataGridBindingPathSegment[] { new(nameof(Row.Child), o => ((Row)o).Child), new(nameof(Row.Name), o => ((Row)o).Name) });
        var cell = mounted.Part.FindCell(0, 0)!; Assert.AreEqual("A", cell.DisplayText); Assert.AreEqual(1, a.Subscribers);
        a.Name = "Changed"; Assert.AreEqual("Changed", cell.DisplayText);
        parent.Child = b; Assert.AreEqual(0, a.Subscribers); Assert.AreEqual(1, b.Subscribers); Assert.AreEqual("B", cell.DisplayText);
        parent.Child = null; Assert.AreEqual(0, b.Subscribers); Assert.AreEqual("", cell.DisplayText);
        parent.Child = b; mounted.Grid.ItemsSource = new[] { new Row() }; Assert.AreEqual(0, b.Subscribers); Assert.AreEqual(0, parent.Subscribers);
    }
    [TestMethod]
    public void SortedCollectionUpdatesOnlyReadChangedSortKeysAndPreserveOccurrences()
    {
        var selected = new Row { Amount = 20 }; var source = new ObservableCollection<Row> { new() { Amount = 30 }, selected, new() { Amount = 10 } };
        using var mounted = new Mounted(source, 1); var grid = mounted.Grid; var reads = 0;
        grid.Columns[0].Binding = new DrawingDataGridValueAccessor<Row, int>(r => { reads++; return r.Amount; }); grid.SelectedIndex = 1; grid.SortBy(grid.Columns[0]);
        var before = reads; var fresh = new Row { Amount = 15 }; source.Insert(0, fresh);
        Assert.AreSame(selected, grid.SelectedItem); Assert.AreEqual(2, grid.SelectedIndex); Assert.IsTrue(reads - before < 10);
        source.Move(3, 0); Assert.AreSame(selected, grid.SelectedItem); Assert.AreEqual(2, grid.SelectedIndex);
        source.Remove(fresh); Assert.AreSame(selected, grid.SelectedItem); Assert.AreEqual(1, grid.SelectedIndex);
        source[source.IndexOf(selected)] = new Row { Amount = 5 }; Assert.AreEqual(-1, grid.SelectedIndex);
        CollectionAssert.AreEqual(new[] { 5, 10, 30 }, grid.Rows.Cast<Row>().Select(r => r.Amount).ToArray());
    }
    [TestMethod]
    public void KeyboardEditingResizingAndEmptyColumnsKeepFocusAndDisposeEditors()
    {
        using var mounted = new Mounted(new[] { new Row { Name = "A" }, new Row { Name = "B" } }, 4); var grid = mounted.Grid;
        grid.Focus(); mounted.Scene.OnKeyDown(new(Key.Down)); Assert.AreEqual(0, grid.SelectedIndex);
        mounted.Scene.OnKeyDown(new(Key.F2)); Assert.IsTrue(grid.IsEditing); var editor = (DrawingTextBox)mounted.Part.FindCell(0, 0)!.Content!;
        editor.Text = "中文"; mounted.Scene.OnKeyDown(new(Key.Enter)); Assert.AreEqual("中文", ((Row)grid.Rows[0]!).Name); Assert.IsTrue(editor.IsDisposed); Assert.IsTrue(grid.IsFocused);
        grid.BeginEdit(); editor = (DrawingTextBox)mounted.Part.FindCell(0, 0)!.Content!; editor.Text = "Cancel"; mounted.Scene.OnKeyDown(new(Key.Escape)); Assert.AreEqual("中文", ((Row)grid.Rows[0]!).Name);
        grid.BeginEdit(); editor = (DrawingTextBox)mounted.Part.FindCell(0, 0)!.Content!; grid.Columns[0].IsVisible = false; Assert.IsFalse(grid.IsEditing); Assert.IsTrue(editor.IsDisposed);
        grid.Columns.Clear(); mounted.Scene.OnKeyDown(new(Key.Down)); Assert.AreEqual(1, grid.SelectedIndex); Assert.AreEqual(0, grid.RealizedCellCount);
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.ScrollTo(double.NaN, 0));
    }
    [TestMethod]
    public void HeaderSortAndResizeHonorGridAndColumnFlags()
    {
        using var mounted = new Mounted(new[] { new Row { Amount = 2 }, new Row { Amount = 1 } }); var grid = mounted.Grid;
        var header = DrawingTemplatedControl.EnumerateGeneratedTree(mounted.Part).OfType<DrawingDataGridColumnHeader>().Skip(1).First();
        header.OnClick(); Assert.AreSame(grid.Columns[1], grid.SortColumn); Assert.AreEqual(1, ((Row)grid.Rows[0]!).Amount);
        header.OnClick(); Assert.AreEqual(ListSortDirection.Descending, grid.SortDirection);
        grid.CanUserSortColumns = false; header.OnClick(); Assert.AreEqual(ListSortDirection.Descending, grid.SortDirection); Assert.AreEqual(CursorShape.Arrow, header.Cursor);
        var thumb = header.TemplateNameScope!.Get<DrawingThumb>("PART_ResizeThumb"); grid.CanUserResizeColumns = false; Assert.IsFalse(thumb.IsVisible);
        grid.CanUserResizeColumns = true; Assert.IsTrue(thumb.IsVisible);
    }
    [TestMethod]
    public void CompositeAndScalarFormatsAndNullableParsersRespectCulture()
    {
        var accessor = new DrawingDataGridValueAccessor<Row, int>(r => r.Amount);
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        Assert.AreEqual("12.00", accessor.Format(12, "F2", culture));
        Assert.AreEqual("12.00", accessor.Format(12, "{}{0:F2}", culture));
        Assert.AreEqual("Amount: 12.00", accessor.Format(12, "Amount: {0:F2}", culture));
        Assert.IsTrue(DrawingDataGridValueParsers.NullableDecimal("", culture, out var empty)); Assert.IsNull(empty);
        Assert.IsFalse(DrawingDataGridValueParsers.Double("NaN", culture, out _));
        Assert.IsTrue(DrawingDataGridValueParsers.Decimal("12,50", System.Globalization.CultureInfo.GetCultureInfo("de-DE"), out var parsed)); Assert.AreEqual(12.50m, parsed);
    }
    [TestMethod]
    public void MultipleSelectionEditsTheCurrentOccurrenceNotTheLowestSelectedIndex()
    {
        using var mounted = new Mounted(new[] { new Row { Name = "A" }, new Row { Name = "B" } }, 1); var grid = mounted.Grid;
        grid.SelectionMode = SelectionMode.Multiple; grid.Select(0); grid.Select(1, toggle: true);
        Assert.AreEqual(0, grid.SelectedIndex); Assert.AreEqual(1, grid.CurrentRowIndex); Assert.IsTrue(grid.BeginEdit());
        ((DrawingTextBox)mounted.Part.FindCell(1, 0)!.Content!).Text = "Edited"; Assert.IsTrue(grid.CommitEdit());
        Assert.AreEqual("A", ((Row)grid.Rows[0]!).Name); Assert.AreEqual("Edited", ((Row)grid.Rows[1]!).Name);
    }
    [TestMethod]
    public void LocalThemeAndForegroundChangesRetainTemplatesAndUpdateVisibleCells()
    {
        using var mounted = new Mounted(new[] { new Row { Name = "Theme" } }, 1); var grid = mounted.Grid; var cell = mounted.Part.FindCell(0, 0)!;
        var root = cell.TemplateRoot; var light = cell.Foreground; grid.RequestedThemeVariant = MicroSugar.Mxui.ThemeVariant.Dark;
        Assert.AreNotEqual(light, cell.Foreground); Assert.AreSame(root, cell.TemplateRoot);
        grid.Foreground = MicroSugar.Mxui.Media.Brushes.Red; Assert.AreEqual(MicroSugar.Mxui.Media.Brushes.Red, cell.Foreground); Assert.AreSame(root, cell.TemplateRoot);
        grid.Foreground = null; Assert.IsNotNull(cell.Foreground);
    }
    [TestMethod]
    public void DisposalFromModelCallbacksDuringCommitOrRecycleDoesNotUseDeadContainers()
    {
        var source = new IndexedRows(1000); using var mounted = new Mounted(source, 1); var grid = mounted.Grid;
        grid.SelectedIndex = 0; Assert.IsTrue(grid.BeginEdit()); var editor = (DrawingTextBox)mounted.Part.FindCell(0, 0)!.Content!;
        source.Values[0].PropertyChanged += (_, _) => grid.Dispose(); editor.Text = "Dispose"; Assert.IsTrue(grid.CommitEdit()); Assert.IsTrue(editor.IsDisposed);
        var secondSource = new IndexedRows(1000); using var second = new Mounted(secondSource, 1); var part = second.Part;
        var row = part.RealizedRows.First(); row.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(DrawingElement.DataContext)) second.Grid.Dispose(); };
        second.Grid.ScrollTo(0, 1000); Assert.IsTrue(second.Grid.IsDisposed); Assert.IsTrue(part.IsDisposed);
        Assert.IsTrue(secondSource.Values.Values.All(r => r.Subscribers == 0), "A callback must not re-subscribe a row after disposal.");
    }
    [TestMethod]
    public void SortingLargeSelectionsPublishesOnceInsteadOfReadingQuadraticRowSnapshots()
    {
        var source = new IndexedRows(10000); using var mounted = new Mounted(source, 1); var grid = mounted.Grid;
        grid.SelectionMode = SelectionMode.Multiple; grid.SelectAll(); Assert.AreEqual(10000, grid.SelectedItems.Count);
        source.Reads = 0; var events = 0; grid.SelectionChanged += (_, _) => events++;
        grid.SortBy(grid.Columns[0], ListSortDirection.Descending);
        Assert.AreEqual(10000, grid.SelectedItems.Count); Assert.IsTrue(source.Reads < 60000, "Selected occurrences must restore in one bulk publication, not 10000 growing snapshots.");
        Assert.IsTrue(events <= 2); var reads = source.Reads; grid.SelectAll(); Assert.AreEqual(reads, source.Reads, "Repeated SelectAll is already satisfied.");
    }
    [TestMethod]
    public void ScenePointerSelectionWheelAndHeaderThumbResizeUseTheSharedInputPath()
    {
        using var mounted = new Mounted(new IndexedRows(1000), 8); var grid = mounted.Grid; var scene = mounted.Scene;
        Point Center(IDrawingElement element)
        {
            double x = element.LayoutRect.Width / 2, y = element.LayoutRect.Height / 2;
            for (var node = element; node is not null && !ReferenceEquals(node, scene); node = node.VisualParent) { x += node.LayoutRect.X; y += node.LayoutRect.Y; }
            return new(x, y);
        }
        var cell = mounted.Part.FindCell(2, 1)!; var point = Center(cell);
        scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse) { PointerId = 7, X = point.X, Y = point.Y, Button = MouseButton.Left });
        scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse) { PointerId = 7, X = point.X, Y = point.Y, Button = MouseButton.Left });
        Assert.AreEqual(2, grid.CurrentRowIndex); Assert.AreEqual(1, grid.CurrentColumnIndex);
        scene.OnPointerWheelChanged(new(PointerPhase.WheelChanged, PointerDeviceType.Mouse) { X = point.X, Y = point.Y, DeltaY = -72 });
        Assert.AreEqual(72d, mounted.Part.VerticalOffset);
        var header = DrawingTemplatedControl.EnumerateGeneratedTree(mounted.Part).OfType<DrawingDataGridColumnHeader>().First();
        var thumb = header.TemplateNameScope!.Get<DrawingThumb>("PART_ResizeThumb"); point = Center(thumb); var width = grid.Columns[0].Width.Value;
        scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse) { PointerId = 8, X = point.X, Y = point.Y, Button = MouseButton.Left });
        scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { PointerId = 8, X = point.X + 12, Y = point.Y, Button = MouseButton.Left });
        scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse) { PointerId = 8, X = point.X + 12, Y = point.Y, Button = MouseButton.Left });
        Assert.AreEqual(width + 12, grid.Columns[0].Width.Value); Assert.IsNull(grid.SortColumn, "Resizing does not invoke header sort.");
    }
    [TestMethod]
    public void GridAndColumnContentAlignmentUpdatesRetainedCellsAndStretchesOnlyEditors()
    {
        using var mounted = new Mounted(new[] { new Row { Name = "A" } }, 1); var grid = mounted.Grid; var cell = mounted.Part.FindCell(0, 0)!;
        grid.HorizontalContentAlignment = HorizontalAlignment.Right; grid.VerticalContentAlignment = VerticalAlignment.Bottom;
        Assert.AreEqual(HorizontalAlignment.Right, cell.HorizontalContentAlignment); Assert.AreEqual(VerticalAlignment.Bottom, cell.VerticalContentAlignment);
        grid.Columns[0].HorizontalContentAlignment = HorizontalAlignment.Center; Assert.AreEqual(HorizontalAlignment.Center, cell.HorizontalContentAlignment);
        grid.SelectedIndex = 0; Assert.IsTrue(grid.BeginEdit()); Assert.AreEqual(HorizontalAlignment.Stretch, cell.HorizontalContentAlignment); Assert.AreEqual(VerticalAlignment.Stretch, cell.VerticalContentAlignment);
        grid.CancelEdit(); Assert.AreEqual(HorizontalAlignment.Center, cell.HorizontalContentAlignment); Assert.AreEqual(VerticalAlignment.Bottom, cell.VerticalContentAlignment);
    }
    [TestMethod]
    public void ScrollbarsMatchTheWholeViewportAndBothContentEndpointsAfterResize()
    {
        using var mounted = new Mounted(new IndexedRows(1000), 32); var grid = mounted.Grid; var part = mounted.Part;
        var horizontal = grid.TemplateNameScope!.Get<DrawingScrollBar>("PART_HorizontalScrollBar");
        var vertical = grid.TemplateNameScope.Get<DrawingScrollBar>("PART_VerticalScrollBar");
        foreach (var size in new[] { new Size(420, 260), new Size(960, 600), new Size(280, 180) })
        {
            grid.Width = size.Width; grid.Height = size.Height; grid.Measure(size.Width, size.Height); grid.Arrange(new Rect(0, 0, size.Width, size.Height));
            grid.ScrollTo(double.MaxValue, double.MaxValue);
            Assert.AreEqual(part.ExtentWidth - part.LayoutRect.Width, horizontal.Maximum, .001);
            Assert.AreEqual(1000 * grid.RowHeight - part.BodyHeight, vertical.Maximum, .001);
            Assert.AreEqual(horizontal.Maximum, horizontal.Value, .001); Assert.AreEqual(vertical.Maximum, vertical.Value, .001);
            Assert.AreEqual(1d, horizontal.RangeFraction, .001); Assert.AreEqual(1d, vertical.RangeFraction, .001);
            Assert.AreEqual(part.LayoutRect.Width, horizontal.LayoutRect.Width, .001, "Horizontal track spans the column viewport.");
            Assert.AreEqual(part.LayoutRect.Height, vertical.LayoutRect.Height, .001, "Vertical track must not retain the standalone 160-height theme.");
            horizontal.Value = 0; vertical.Value = 0;
            Assert.AreEqual(0d, part.HorizontalOffset); Assert.AreEqual(0d, part.VerticalOffset);
            horizontal.Value = horizontal.Maximum; vertical.Value = vertical.Maximum;
            Assert.AreEqual(horizontal.Maximum, part.HorizontalOffset, .001); Assert.AreEqual(vertical.Maximum, part.VerticalOffset, .001);
        }
    }
    [TestMethod]
    public void RejectedScrollbarScrollRestoresAcceptedOffsetAndColumnGrowthUsesNewExtent()
    {
        using var mounted = new Mounted(new IndexedRows(1000), 8); var grid = mounted.Grid; var part = mounted.Part;
        var horizontal = grid.TemplateNameScope!.Get<DrawingScrollBar>("PART_HorizontalScrollBar");
        var vertical = grid.TemplateNameScope.Get<DrawingScrollBar>("PART_VerticalScrollBar");
        grid.SelectedIndex = 0; grid.CurrentColumnIndex = 1; Assert.IsTrue(grid.BeginEdit());
        ((DrawingTextBox)part.FindCell(0, 1)!.Content!).Text = "invalid";
        vertical.Value = vertical.Maximum; horizontal.Value = horizontal.Maximum;
        Assert.IsTrue(grid.IsEditing); Assert.AreEqual(part.VerticalOffset, vertical.Value); Assert.AreEqual(part.HorizontalOffset, horizontal.Value);
        grid.CancelEdit(); grid.Columns[7].Width = GridLength.Pixels(300);
        grid.ScrollTo(double.MaxValue, double.MaxValue);
        Assert.AreEqual(part.ExtentWidth - part.LayoutRect.Width, part.HorizontalOffset, .001);
        Assert.AreEqual(horizontal.Maximum, horizontal.Value, .001); Assert.AreEqual(vertical.Maximum, vertical.Value, .001);
    }
    [TestMethod]
    public void FineVerticalScrollKeepsRetainedRowsAndOnlyReadsEnteringRows()
    {
        var source = new IndexedRows(1000); using var mounted = new Mounted(source, 20); var grid = mounted.Grid; var part = mounted.Part;
        grid.ScrollTo(0, 180.4); var retained = part.RealizedRows.ToArray();
        var roots = retained.SelectMany(row => row.RealizedCells).Select(cell => cell.TemplateRoot).ToArray();
        var rowSlots = retained.Select(row => row.LayoutRect).ToArray();
        var rowInvalidations = 0;
        foreach (var retainedRow in retained) retainedRow.Invalidated += (_, _) => rowInvalidations++;
        source.Reads = 0;
        for (var i = 0; i < 30; i++) grid.ScrollTo(0, i % 2 == 0 ? 181.4 : 180.4);
        Assert.AreEqual(0, source.Reads, "Pixel movement within a row window must not query its source again.");
        CollectionAssert.AreEquivalent(retained, part.RealizedRows.ToArray());
        Assert.AreEqual(0, rowInvalidations, "A retained pixel scroll translates one shared layer, not every row.");
        CollectionAssert.AreEqual(rowSlots, retained.Select(row => row.LayoutRect).ToArray());
        grid.ScrollTo(0, 216.4); Console.WriteLine($"One-row scroll after 30 retained pixel scrolls: source reads={source.Reads}.");
        Assert.AreEqual(1, source.Reads, "Only one entering row is fetched after a one-row move.");
        Assert.IsTrue(part.RealizedRows.SelectMany(row => row.RealizedCells).All(cell => roots.Contains(cell.TemplateRoot)));
        var row = part.RealizedRows.First(); var cell = row.RealizedCells.First();
        Assert.AreEqual(row.ItemIndex * grid.RowHeight - part.VerticalOffset, row.LayoutRect.Y + row.VisualParent!.LayoutRect.Y, .001);
        source.Values[row.ItemIndex].Update("Model changed"); Assert.AreEqual("Model changed", part.FindCell(row.ItemIndex, 0)!.DisplayText);
        source.Values[row.ItemIndex].Name = "Refresh"; grid.RefreshItems(); Assert.AreEqual("Refresh", part.FindCell(row.ItemIndex, 0)!.DisplayText);
        grid.Columns[0].HorizontalContentAlignment = HorizontalAlignment.Right;
        Assert.AreEqual(HorizontalAlignment.Right, part.FindCell(row.ItemIndex, 0)!.HorizontalContentAlignment);
        grid.ColumnHeaderHeight = grid.ActualColumnHeaderHeight + 8; grid.Arrange(new Rect(0, 0, 420, 260));
        var header = DrawingTemplatedControl.EnumerateGeneratedTree(part).OfType<DrawingDataGridColumnHeader>().First();
        Assert.AreEqual(grid.ColumnHeaderHeight, header.LayoutRect.Height, .001);
    }
}
