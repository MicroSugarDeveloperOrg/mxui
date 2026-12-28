using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingDataGrid
{
    internal long DataRevision => _dataRevision;
    public override bool IsItemEnabled(int index)
    {
        if (index < 0 || index >= Rows.Count) return false;
        // Realized rows already own the item read for this data revision. Reuse
        // that reference, never the enabled result: mutable policy stays live.
        if (Presenter?.TryGetBoundInputItem(index, out var item) == true)
            return item is not IDrawingElement { IsInputEnabled: false } && ItemEnabledSelector?.Invoke(item) != false;
        return base.IsItemEnabled(index);
    }
    private bool IsActiveCell(IDrawingDataGridCellPresentation cell) => _gridContext is { IsActive: true } context &&
        !cell.IsDisposed && cell.PresentationIdentity is { } identity && context.IsCurrent(identity) &&
        identity.RowIndex == cell.RowIndex && identity.ColumnIndex == cell.ColumnIndex &&
        ReferenceEquals(identity.Item, cell.DataContext) && ReferenceEquals(identity.Column, cell.Column) &&
        ReferenceEquals(cell.SemanticTable, this) && _part is { } part && DrawingInputOwnership.IsWithin(cell, part) &&
        (ReferenceEquals(part.FindPresentedCell(cell.RowIndex, cell.ColumnIndex), cell) ||
            part is IDrawingDataGridFragmentPresenter fragments && fragments.ContainsPresentedCell(cell));
    internal DrawingDataGridCellIdentity? CreatePresentedCellIdentity(int row, int column, object? item) =>
        _gridContext is { IsActive: true } context ? context.GetKnownCellIdentity(row, column, item) : null;

    private sealed class DataGridPresentationContext : IDrawingDataGridMergeLayoutContext, IDisposable
    {
        private DrawingDataGrid? _owner;
        private readonly ColumnView _columns;
        internal DataGridPresentationContext(DrawingDataGrid owner) { _owner = owner; _columns = new(this); }
        public bool IsActive => _owner is { IsDisposed: false };
        public long Revision => IsActive ? _owner!._dataRevision : -1;
        public IDrawingElement Scope => _owner ?? throw new ObjectDisposedException(nameof(DataGridPresentationContext));
        public IDrawingSemanticTableElement? Table => IsActive ? _owner : null;
        public IReadOnlyList<DrawingDataGridMerge> MergedCells => IsActive ? _owner!.MergedCells : Array.Empty<DrawingDataGridMerge>();
        public DrawingDataGridMerge? GetMerge(int row,int column) => IsActive ? _owner!.GetMerge(row,column) : null;
        public IReadOnlyList<DrawingDataGridMergeFragment> GetMergeFragments(DrawingDataGridMerge merge) =>
            IsActive ? _owner!.GetMergeFragments(merge) : Array.Empty<DrawingDataGridMergeFragment>();
        public bool IsRowLoaded(int row) => IsActive && _owner!.IsRowLoaded(row);
        public int HeaderGroupDepth => IsActive ? _owner!.HeaderGroupDepth : 0;
        public double HeaderLevelHeight => IsActive ? _owner!.ActualColumnHeaderHeight : 0;
        public double GetHeaderLevelTop(int level) => IsActive ? _owner!.GetColumnHeaderLevelTop(level) : 0;
        public double GetHeaderLevelHeight(int level) => IsActive ? _owner!.GetColumnHeaderLevelHeight(level) : 0;
        public int RowCount => IsActive ? _owner!.Rows.Count : 0;
        public IReadOnlyList<DrawingDataGridColumn> Columns => _columns;
        public IReadOnlyList<DrawingDataGridGroup> Groups => IsActive ? _owner!.Groups : Array.Empty<DrawingDataGridGroup>();
        public IReadOnlyList<DrawingDataGridSortDescription> SortDescriptions => IsActive ? _owner!.SortDescriptions : Array.Empty<DrawingDataGridSortDescription>();
        public int LayoutVersion => IsActive ? _owner!.RowLayoutVersion : -1;
        public int LayoutEntryCount => IsActive ? _owner!.RowLayout?.Entries.Length ?? RowCount : 0;
        public double RowExtent => IsActive ? _owner!.RowExtent : 0;
        public double RowHeight => IsActive ? _owner!.RowHeight : 36;
        public double HeaderHeight => IsActive ? _owner!.TotalColumnHeaderHeight : 0;
        public int FrozenColumnCount => IsActive ? _owner!.FrozenColumnCount : 0;
        public bool IsReadOnly => !IsActive || _owner!.IsReadOnly;
        public bool AutoRowHeight => IsActive && _owner!.AutoRowHeight;
        public bool CanResizeColumns => IsActive && _owner!.IsInputEnabled && _owner.CanUserResizeColumns;
        public bool CanReorderColumns => IsActive && _owner!.IsInputEnabled && _owner.CanUserReorderColumns;
        public Brush? Foreground => IsActive ? _owner!.Foreground : null;
        public HorizontalAlignment HorizontalContentAlignment => IsActive ? _owner!.HorizontalContentAlignment : HorizontalAlignment.Stretch;
        public VerticalAlignment VerticalContentAlignment => IsActive ? _owner!.VerticalContentAlignment : VerticalAlignment.Stretch;
        public IDrawingDataTemplate? RowDetailsTemplate => IsActive ? _owner!.RowDetailsTemplate : null;
        public object? GetItem(int row)
        { if (row < 0 || row >= RowCount) throw new ArgumentOutOfRangeException(nameof(row)); return _owner!.Rows[row]; }
        private sealed class CellToken(DataGridPresentationContext context)
        { internal readonly DataGridPresentationContext Context = context; internal DrawingDataGridCellIdentity? Descriptor; }
        public DrawingDataGridCellIdentity GetCellIdentity(int row, int column)
        {
            if (!IsActive) throw new ObjectDisposedException(nameof(DataGridPresentationContext));
            if (row < -1 || row >= RowCount || column < 0 || column >= Columns.Count) throw new ArgumentOutOfRangeException(nameof(row));
            if (row >= 0 && _owner!.GetMerge(row,column) is { } merge) { row = merge.Row; column = merge.Column; }
            var revision = Revision; var declared = Columns[column]; var item = row < 0 ? null : GetItem(row);
            if (!IsActive || Revision != revision) throw new InvalidOperationException("Grid changed during row access.");
            return GetKnownCellIdentity(row, column, item);
        }
        internal DrawingDataGridCellIdentity GetKnownCellIdentity(int row, int column, object? item)
        {
            var revision = Revision; var declared = Columns[column];
            var token = new CellToken(this);
            return token.Descriptor = new(token, revision, row, column, item, declared);
        }
        public bool IsCurrent(DrawingDataGridCellIdentity identity) => identity is not null && IsActive && identity.Revision == Revision &&
            identity.Identity is CellToken token && ReferenceEquals(token.Context, this) && ReferenceEquals(token.Descriptor, identity) &&
            identity.RowIndex >= -1 && identity.RowIndex < RowCount && identity.ColumnIndex >= 0 && identity.ColumnIndex < Columns.Count &&
            ReferenceEquals(Columns[identity.ColumnIndex], identity.Column) &&
            IsActive && identity.Revision == Revision;
        private bool CanAct(DrawingDataGridCellIdentity identity) => IsCurrent(identity) && _owner!.IsInputEnabled && _owner.IsVisible;
        public bool IsSelected(int row, int column) => IsActive && row >= 0 && row < RowCount && column >= 0 && column < Columns.Count && _owner!.IsCellSelected(row, column);
        public bool IsCurrentCell(int row, int column) => IsActive && _owner!.CurrentRowIndex == row && _owner.CurrentColumnIndex == column;
        public DrawingDataGridLayoutEntry GetLayoutEntry(int index)
        {
            if (index < 0 || index >= LayoutEntryCount) throw new ArgumentOutOfRangeException(nameof(index));
            if (_owner!.RowLayout is { } layout)
            { var entry = layout.Entries[index]; return new(entry.Row, entry.Group, layout.Top(index), entry.CellHeight, entry.DetailsHeight); }
            return new(index, null, index * RowHeight, RowHeight, 0);
        }
        public DrawingDataGridLayoutEntry GetRowLayout(int row)
        {
            if (row < 0 || row >= RowCount) throw new ArgumentOutOfRangeException(nameof(row));
            var owner = _owner!;
            return new(row, null, owner.RowLayout?.RowTop(row) ?? row * RowHeight,
                owner.RowLayout?.RowCellHeight(row) ?? RowHeight,
                owner.RowDetailsTemplate is not null && owner.IsRowDetailsExpanded(row) ? owner.RowDetailsHeight : 0);
        }
        public int FindLayoutEntry(double offset)
        {
            if (!DrawingRangeBase.Finite(offset) || offset < 0) throw new ArgumentOutOfRangeException(nameof(offset));
            if (!IsActive || LayoutEntryCount == 0) return -1;
            return _owner!.RowLayout?.At(offset) ?? (int)Math.Min(RowCount - 1, Math.Floor(offset / RowHeight));
        }
        public void RequestRange(int start, int count)
        { if (IsActive && start >= 0 && count >= 0 && (long)start + count <= RowCount) _owner!.RequestPageRange(start, count); }
        public void ReportMeasuredHeight(DrawingDataGridCellIdentity identity, double height)
        { if (IsCurrent(identity) && identity.RowIndex >= 0) _owner!.AcceptMeasuredHeight(identity.RowIndex, height); }
        public bool Select(DrawingDataGridCellIdentity identity, bool extend = false, bool toggle = false)
        {
            if (!CanAct(identity) || identity.RowIndex < 0 || !identity.Column.IsVisible) return false;
            var grid = _owner!;
            if (grid.IsEditing && !grid.CommitEdit() || !CanAct(identity)) return false;
            grid.CurrentColumnIndex = identity.ColumnIndex;
            if (grid.SelectionUnit == DrawingDataGridSelectionUnit.Cell)
                grid.SelectCells(extend && grid._cellAnchorRow >= 0 ? grid._cellAnchorRow : identity.RowIndex,
                    extend && grid._cellAnchorColumn >= 0 ? grid._cellAnchorColumn : identity.ColumnIndex, identity.RowIndex, identity.ColumnIndex);
            else grid.Select(identity.RowIndex, extend, toggle);
            grid.Focus(); return IsCurrent(identity);
        }
        public bool SelectSemantic(DrawingDataGridCellIdentity identity, bool selected, bool add = false) =>
            CanAct(identity) && identity.RowIndex >= 0 && _owner!.SelectSemanticCell(identity.RowIndex, identity.ColumnIndex, selected, add);
        public bool SetSemanticValue(DrawingDataGridCellIdentity identity, string value) =>
            CanAct(identity) && identity.RowIndex >= 0 && _owner!._part?.FindPresentedCell(identity.RowIndex, identity.ColumnIndex) is { } cell &&
            _owner.IsActiveCell(cell) && _owner.SetSemanticCellValue(cell, value);
        public bool BeginEdit(DrawingDataGridCellIdentity identity) => Select(identity) && IsCurrent(identity) && _owner!.BeginEdit();
        public bool CommitEdit() => IsActive && _owner!.CommitEdit();
        public void RetireCell(IDrawingDataGridCellPresentation cell)
        { if (IsActive && ReferenceEquals(_owner!._editingCell, cell)) _owner.CancelEditForRecycle(cell); }
        public bool Sort(DrawingDataGridCellIdentity identity, bool append = false)
        {
            if (!CanAct(identity) || !_owner!.CanUserSortColumns || !identity.Column.CanUserSort || identity.Column.SortAccessor is null || _owner._pagedItems is not null) return false;
            if (_owner.CancelSorting(identity.Column)) return false;
            _owner.SortHeader(identity.Column, append); return IsActive;
        }
        public bool ReorderColumn(DrawingDataGridCellIdentity identity, int newIndex) => CanAct(identity) && newIndex >= 0 && newIndex < Columns.Count && _owner!.ReorderColumn(identity.ColumnIndex, newIndex);
        public bool ResizeColumn(DrawingDataGridCellIdentity identity, double width)
        {
            if (!CanAct(identity) || !CanResizeColumns || !identity.Column.CanUserResize || !DrawingRangeBase.Positive(width)) return false;
            identity.Column.Width = new GridLength(Math.Max(identity.Column.MinWidth, Math.Min(identity.Column.MaxWidth, width)));
            return IsActive;
        }
        public bool SetGroupExpanded(DrawingDataGridGroup group, bool expanded)
        { if (!IsActive || !_owner!.IsInputEnabled || !_owner.IsVisible || !_owner._observedGroups.ContainsKey(group)) return false; _owner.SetGroupExpanded(group, expanded); return IsActive; }
        public bool HandleKey(KeyEventArgs key)
        { if (!IsActive || key.Handled || key.IsComposing || !_owner!.IsVisible) return false; _owner.TryInvokeInputBinding(key, true, _owner); return key.Handled; }
        public void PublishScrollMetrics() { if (IsActive) _owner!.SynchronizeBars(); }
        public void OwnGeneratedElement(IDrawingElement element)
        { if (!IsActive) throw new ObjectDisposedException(nameof(DataGridPresentationContext)); _owner!.OwnTemplateElement(element); }
        public void Dispose() => _owner = null;
        private sealed class ColumnView(DataGridPresentationContext context) : IReadOnlyList<DrawingDataGridColumn>
        {
            public int Count => context.IsActive ? context._owner!.Columns.Count : 0;
            public DrawingDataGridColumn this[int index] => index >= 0 && index < Count ? context._owner!.Columns[index] : throw new ArgumentOutOfRangeException(nameof(index));
            public IEnumerator<DrawingDataGridColumn> GetEnumerator() { for (var i = 0; i < Count; i++) yield return this[i]; }
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }
    }
}
