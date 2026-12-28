using System.Globalization;
using System.IO;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingDataGrid
{
    public static readonly BindableProperty<DrawingDataGrid, DrawingDataGridSelectionUnit> SelectionUnitProperty =
        BindableProperty<DrawingDataGrid, DrawingDataGridSelectionUnit>.Create(nameof(SelectionUnit), DrawingDataGridSelectionUnit.Row,
            validateValue: static (_, value) => value is DrawingDataGridSelectionUnit.Row or DrawingDataGridSelectionUnit.Cell,
            propertyChanged: static (grid, _, _) => { if (grid._settingCellSelection) return; var changed = grid.ResetCellRange(); grid.SynchronizeContainers(); if (changed) grid.NotifyCellRangeChanged(); });
    public DrawingDataGridSelectionUnit SelectionUnit { get => GetValue(SelectionUnitProperty); set => SetValue(SelectionUnitProperty, value); }
    public DrawingDataGridCellRange? SelectedCellRange { get; private set; }
    public event EventHandler? SelectedCellsChanged;
    private int _cellAnchorRow = -1, _cellAnchorColumn = -1;
    private long _dataRevision, _selectionRevision;
    private bool ResetCellRange()
    {
        var changed = SelectedCellRanges.Count > 0; SelectedCellRange = null; _cellSelection = DrawingDataGridCellSelection.Empty;
        _dragBaseSelection = DrawingDataGridCellSelection.Empty;
        _activeBaseSelection = DrawingDataGridCellSelection.Empty;
        PublishCellSelection();
        _cellAnchorRow = _cellAnchorColumn = -1; _cellPointer = null; _selectionRevision++;
        return changed;
    }
    private void NotifyCellRangeChanged()
    { PublishCellSelection(); RaisePropertyChanged(nameof(SelectedCellRange)); RaisePropertyChanged(nameof(SelectedCellRanges)); SelectedCellsChanged?.Invoke(this, EventArgs.Empty); }
    public int MaximumClipboardCells { get; set; } = 100000;
    public void SelectCells(int row, int column, int endRow, int endColumn)
    {
        if (row < 0 || endRow < 0 || row >= Rows.Count || endRow >= Rows.Count || column < 0 || endColumn < 0 || column >= Columns.Count || endColumn >= Columns.Count) throw new ArgumentOutOfRangeException(nameof(row));
        if (IsEditing && !CommitEdit()) return;
        if (GetMerge(row,column) is { } first) { row = first.Row; column = first.Column; }
        if (GetMerge(endRow,endColumn) is { } last) { endRow = last.Row; endColumn = last.Column; }
        var range = ExpandMergedRange(new DrawingDataGridCellRange(row, column, endRow, endColumn));
        _cellAnchorRow = row; _cellAnchorColumn = column;
        _activeBaseSelection = DrawingDataGridCellSelection.Empty;
        CommitCellSelection(new(new[] { range }), range, endRow, endColumn);
    }
    internal bool IsCellSelected(int row, int column) => SelectionUnit == DrawingDataGridSelectionUnit.Cell ? _cellSelection.Contains(row, column) : IsIndexSelected(row);
    private IEnumerable<int> ExportRowIndexes(bool selectedOnly)
    {
        if (!selectedOnly) { for (var row = 0; row < Rows.Count; row++) yield return row; }
        else if (SelectionUnit == DrawingDataGridSelectionUnit.Cell)
        { if (CellSelectionBounds is { } range) for (var row = range.FirstRow; row <= range.LastRow; row++) yield return row; }
        else foreach (var row in SelectedIndexes) yield return row;
    }
    public void Export(TextWriter writer, bool selectedOnly = false, bool includeHeaders = true, char delimiter = ',', bool formatted = true, CancellationToken cancellationToken = default)
        => Export(writer, selectedOnly, includeHeaders, delimiter, formatted, cancellationToken, clipboard: false);
    private void Export(TextWriter writer, bool selectedOnly, bool includeHeaders, char delimiter, bool formatted, CancellationToken cancellationToken, bool clipboard)
    {
        if (writer is null) throw new ArgumentNullException(nameof(writer));
        if (delimiter is '\r' or '\n' or '"') throw new ArgumentOutOfRangeException(nameof(delimiter));
        var revision = _dataRevision;
        var range = selectedOnly && SelectionUnit == DrawingDataGridSelectionUnit.Cell ? CellSelectionBounds : null;
        var columns = Columns.Select((column, index) => (column, index)).Where(pair => pair.column.IsVisible && (range is null || pair.index >= range.Value.FirstColumn && pair.index <= range.Value.LastColumn)).Select(pair => pair.column).ToArray();
        // Clipboard copies let handlers edit each row's cells (standard CopyingRowClipboardContent).
        var copying = clipboard ? CopyingRowClipboardContent : null;
        void WriteRow(object? item, bool header, IEnumerable<string?> values)
        {
            if (copying is null) { writer.WriteLine(string.Join(delimiter.ToString(), values.Select(value => DelimitedText.Escape(value, delimiter)))); return; }
            var args = new DataGridRowClipboardEventArgs(item, header, columns.Zip(values, (column, value) => new DataGridClipboardCellContent(item, column, value)));
            copying(this, args);
            writer.WriteLine(string.Join(delimiter.ToString(), args.ClipboardRowContent.Select(cell => DelimitedText.Escape(cell.Content, delimiter))));
        }
        if (includeHeaders) WriteRow(null, true, columns.Select(column => column.Header));
        foreach (var row in ExportRowIndexes(selectedOnly))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsDisposed || revision != _dataRevision) throw new InvalidOperationException("The export view changed.");
            if (_pagedItems is not null && !_pagedItems.IsLoaded(row)) throw new InvalidOperationException("Remote export requires loaded rows or a provider-side streaming export; placeholders cannot be exported.");
            var item = Rows[row];
            WriteRow(item, false, columns.Select(column => selectedOnly && SelectionUnit == DrawingDataGridSelectionUnit.Cell && !_cellSelection.Contains(row, Columns.IndexOf(column)) || GetMerge(row, Columns.IndexOf(column)) is { } merge && (merge.Row != row || merge.Column != Columns.IndexOf(column)) ? "" : CellExportText(column, item, formatted, clipboard)).ToArray());
        }
    }
    // Clipboard copies prefer the column's ClipboardContentBinding; exports always use the displayed Binding text.
    private static string CellExportText(DrawingDataGridColumn column, object? item, bool formatted, bool clipboard)
    {
        if (clipboard && column.ClipboardContentBinding is { } content) return content.Format(content.Read(item), null, CultureInfo.CurrentCulture);
        return column.Binding?.Format(column.Binding.Read(item), formatted ? column.StringFormat : null, CultureInfo.CurrentCulture) ?? "";
    }
    public string CopySelectionText(bool includeHeaders = false)
    {
        ApplyGridDeclarations();
        if (SelectionUnit == DrawingDataGridSelectionUnit.Cell && SelectedCellRanges.Count == 0) return "";
        long rowCount = SelectionUnit == DrawingDataGridSelectionUnit.Cell && CellSelectionBounds is { } range ? (long)range.LastRow - range.FirstRow + 1 : SelectedIndexes.Count;
        long columnCount = SelectionUnit == DrawingDataGridSelectionUnit.Cell && CellSelectionBounds is { } cells ? (long)cells.LastColumn - cells.FirstColumn + 1 : Columns.Count;
        if (MaximumClipboardCells <= 0 || rowCount * columnCount > MaximumClipboardCells) throw new InvalidOperationException("The clipboard cell limit was exceeded; use streaming Export instead.");
        using var writer = new StringWriter(CultureInfo.CurrentCulture); Export(writer, true, includeHeaders, '\t', true, CancellationToken.None, clipboard: true); return writer.ToString();
    }
    private ITextClipboard? GridClipboard(IDrawingScene? scene) => scene?.TextClipboard ?? (MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication.Clipboard : null);
    public async Task<bool> CopyAsync(bool includeHeaders = false)
    {
        if (IsDisposed || !IsInputEnabled) return false;
        var clipboard = GridClipboard(VisualRoot as IDrawingScene); if (clipboard?.IsTextSupported != true) return false;
        try { return await clipboard.SetTextAsync(CopySelectionText(includeHeaders)).ConfigureAwait(false); } catch { return false; }
    }
    public async Task<bool> PasteAsync()
    {
        var scene = VisualRoot as IDrawingScene; var clipboard = GridClipboard(scene);
        if (IsDisposed || !IsFocused || !IsInputEnabled || IsReadOnly || IsEditing || clipboard?.IsTextSupported != true) return false;
        var revision = _dataRevision; var selection = _selectionRevision; var row = CurrentRowIndex; var column = CurrentColumnIndex;
        try
        {
            var operation = clipboard.GetTextAsync(); var synchronous = operation.IsCompleted; var text = await operation.ConfigureAwait(false);
            if (text is null) return false;
            bool Apply() => !IsDisposed && IsFocused && IsInputEnabled && !IsReadOnly && !IsEditing && revision == _dataRevision && selection == _selectionRevision && row == CurrentRowIndex && column == CurrentColumnIndex && ReferenceEquals(scene, VisualRoot) && ReferenceEquals(clipboard, GridClipboard(scene)) && (SelectedCellRanges.Count > 1 ? PasteSelectionText(text) : PasteText(text, row, column)).Success;
            var dispatcher = scene?.TextClipboardDispatcher ?? (MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication.Dispatcher : null);
            return dispatcher is null ? synchronous && Apply() : await dispatcher.InvokeAsync(Apply).ConfigureAwait(false);
        }
        catch { return false; }
    }
    public DrawingDataGridPasteResult PasteText(string text, int startRow, int startColumn)
    {
        if (IsDisposed || !IsInputEnabled || IsReadOnly || IsEditing || IsRowEditing || startRow < 0 || startColumn < 0 || startRow >= Rows.Count || startColumn >= Columns.Count) return new(0, startRow, startColumn, "The paste target is unavailable.");
        var revision = _dataRevision;
        IReadOnlyList<IReadOnlyList<string>> incoming;
        try { incoming = DelimitedText.Parse(text, '\t', MaximumClipboardCells); } catch (ArgumentException error) { return new(0, startRow, startColumn, error.Message); } catch (FormatException error) { return new(0, startRow, startColumn, error.Message); }
        var columns = Enumerable.Range(startColumn, Columns.Count - startColumn).Where(index => Columns[index].IsVisible).ToArray();
        var plan = new List<(object? Item, IDrawingDataGridValueWriter Writer, object? Value, int Row, int Column)>();
        for (var row = 0; row < incoming.Count; row++)
        {
            if (startRow + row >= Rows.Count || incoming[row].Count > columns.Length) return new(0, startRow + row, startColumn, "The paste exceeds the data view.");
            var item = Rows[startRow + row];
            for (var column = 0; column < incoming[row].Count; column++)
            {
                var index = columns[column]; var declaration = Columns[index];
                if (GetMerge(startRow + row, index) is { } merge)
                {
                    if (merge.Row != startRow + row || merge.Column != index)
                    { if (incoming[row][column].Length == 0) continue; return new(0,startRow + row,index,"Covered merged cells must be empty in pasted text."); }
                    if (merge.LastRow >= startRow + incoming.Count || merge.LastColumn > columns[incoming[row].Count - 1])
                        return new(0,startRow + row,index,"Paste must cover the complete merged cell.");
                }
                if (!IsRowLoaded(startRow + row)) return new(0, startRow + row, index, "The remote row is not loaded.");
                if (declaration.IsReadOnly || declaration.Binding?.CanWrite != true || declaration.Binding is not IDrawingDataGridValueWriter writer) return new(0, startRow + row, index, "The target column is read-only or cannot validate a batch.");
                if (!writer.TryParse(incoming[row][column], CultureInfo.CurrentCulture, out var value, out var error)) return new(0, startRow + row, index, error ?? "Invalid value.");
                plan.Add((item, writer, value, startRow + row, index));
            }
        }
        return ApplyPastePlan(plan, revision);
    }
    /// <summary>Broadcasts one TSV cell to disjoint ranges. Multi-cell matrices need a single rectangular target.</summary>
    public DrawingDataGridPasteResult PasteSelectionText(string text)
    {
        ApplyGridDeclarations();
        if (SelectedCellRanges.Count <= 1) return PasteText(text, SelectedCellRange?.FirstRow ?? CurrentRowIndex, SelectedCellRange?.FirstColumn ?? CurrentColumnIndex);
        if (IsDisposed || !IsInputEnabled || IsReadOnly || IsEditing || IsRowEditing || MaximumClipboardCells <= 0 || _cellSelection.CellCount > MaximumClipboardCells)
            return new(0, -1, -1, "The selected paste target is unavailable or exceeds its budget.");
        IReadOnlyList<IReadOnlyList<string>> incoming;
        try { incoming = DelimitedText.Parse(text, '\t', MaximumClipboardCells); }
        catch (Exception error) when (error is ArgumentException or FormatException) { return new(0, -1, -1, error.Message); }
        if (incoming.Count != 1 || incoming[0].Count != 1) return new(0, -1, -1, "A multi-cell matrix requires a single rectangular target; disjoint ranges accept a scalar only.");
        var revision = _dataRevision;
        var plan = new List<(object? Item, IDrawingDataGridValueWriter Writer, object? Value, int Row, int Column)>();
        foreach (var range in SelectedCellRanges)
            for (var row = range.FirstRow; row <= range.LastRow; row++)
            {
                if (!IsRowLoaded(row)) return new(0, row, range.FirstColumn, "The remote row is not loaded.");
                var item = Rows[row];
                for (var column = range.FirstColumn; column <= range.LastColumn; column++)
                {
                    var declaration = Columns[column]; if (!declaration.IsVisible) continue;
                    if (GetMerge(row, column) is { } merge && (merge.Row != row || merge.Column != column)) continue;
                    if (declaration.IsReadOnly || declaration.Binding?.CanWrite != true || declaration.Binding is not IDrawingDataGridValueWriter writer)
                        return new(0, row, column, "A selected column is read-only.");
                    if (!writer.TryParse(incoming[0][0], CultureInfo.CurrentCulture, out var value, out var error)) return new(0, row, column, error ?? "Invalid value.");
                    plan.Add((item, writer, value, row, column));
                }
            }
        return ApplyPastePlan(plan, revision);
    }
    private DrawingDataGridPasteResult ApplyPastePlan(List<(object? Item, IDrawingDataGridValueWriter Writer, object? Value, int Row, int Column)> plan, long revision)
    {
        using var update = DrawingUpdates.Begin(this);
        var applied = 0;
        try
        {
            foreach (var cell in plan)
            {
                string? error = null;
                if (revision != _dataRevision) return new(applied, cell.Row, cell.Column, "The paste view changed.");
                if (IsDisposed || !cell.Writer.TrySetValue(cell.Item, cell.Value, out error)) return new(applied, cell.Row, cell.Column, IsDisposed ? "The grid was disposed." : error ?? "The model rejected the value.");
                applied++;
            }
            return new(applied);
        }
        finally { if (applied > 0 && !IsDisposed) RefreshCommittedValues(); }
    }
}
