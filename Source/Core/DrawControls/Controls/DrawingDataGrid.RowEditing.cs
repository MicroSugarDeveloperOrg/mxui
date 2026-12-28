namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingDataGrid
{
    private object? _rowEditItem;
    private int _rowEditIndex = -1;
    private readonly List<(IDrawingDataGridValueWriter Writer, object? Value)> _rowOriginals = new();
    public bool IsRowEditing => _rowEditIndex >= 0;
    public bool BeginRowEdit()
    {
        if (IsDisposed || !IsInputEnabled || IsReadOnly || CurrentRowIndex < 0 || _pagedItems is not null && !_pagedItems.IsLoaded(CurrentRowIndex)) return false;
        if (IsRowEditing) return _rowEditIndex == CurrentRowIndex;
        var item = Rows[CurrentRowIndex]; var originals = new List<(IDrawingDataGridValueWriter, object?)>();
        foreach (var column in Columns)
            if (!column.IsReadOnly && column.Binding?.CanWrite == true)
            {
                if (column.Binding is not IDrawingDataGridValueWriter writer) return false;
                originals.Add((writer, column.Binding.Read(item)));
            }
        _rowEditIndex = CurrentRowIndex; _rowEditItem = item; _rowOriginals.AddRange(originals); RaisePropertyChanged(nameof(IsRowEditing)); return true;
    }
    public bool CommitRowEdit()
    {
        if (!RaiseRowEditEnding(DataGridEditAction.Commit)) return false;
        var item = _rowEditItem; var index = _rowEditIndex;
        if (!CommitEdit()) return false;
        ClearRowEdit(); RefreshItems();
        if (index >= 0) RaiseRowEditEnded(item, index, DataGridEditAction.Commit);
        return true;
    }
    public bool CancelRowEdit()
    {
        if (!RaiseRowEditEnding(DataGridEditAction.Cancel)) return false;
        var item = _rowEditItem; var index = _rowEditIndex;
        if (!RestoreRowEdit(refresh: true)) return false;
        if (index >= 0) RaiseRowEditEnded(item, index, DataGridEditAction.Cancel);
        return true;
    }
    private bool RestoreRowEdit(bool refresh)
    {
        CancelEdit(); if (!IsRowEditing) return true;
        var item = _rowEditItem; var originals = _rowOriginals.ToArray(); var index = _rowEditIndex; var revision = _dataRevision;
        // Retire before model callbacks: setters can change the source or dispose the grid.
        ClearRowEdit();
        // Restoration is typed/raw rather than formatting a value and parsing it again.
        using var update = DrawingUpdates.Begin(this);
        foreach (var original in originals)
            if (!original.Writer.TrySetValue(item, original.Value, out var error))
            {
                if (!IsDisposed)
                {
                    if (revision == _dataRevision && index < Rows.Count && ReferenceEquals(Rows[index], item))
                    { _rowEditIndex = index; _rowEditItem = item; _rowOriginals.AddRange(originals); RaisePropertyChanged(nameof(IsRowEditing)); }
                    SetEditError(error ?? "Row restoration was rejected by the model.");
                }
                return false;
            }
        if (refresh && !IsDisposed) RefreshItems(); return true;
    }
    private void ClearRowEdit() { _rowEditIndex = -1; _rowEditItem = null; _rowOriginals.Clear(); RaisePropertyChanged(nameof(IsRowEditing)); }
}
