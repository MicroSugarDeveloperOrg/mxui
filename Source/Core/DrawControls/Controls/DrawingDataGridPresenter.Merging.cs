using System.ComponentModel;
namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingDataGridPresenter
{
    private readonly DrawingPanel _mergedFrozen = new(), _mergedScrolling = new();
    private sealed class MergedVisual(DrawingDataGridCell cell) : IDisposable
    {
        internal DrawingDataGridCell Cell = cell;
        internal DrawingDataGridMergeFragment Fragment;
        private object? _observed;
        private IDisposable? _subscription;
        internal void Bind(DrawingDataGrid owner, DrawingDataGridMerge merge, object? item)
        {
            if (!ReferenceEquals(item, _observed))
            {
                _subscription?.Dispose(); _subscription = null; _observed = item;
                if (item is INotifyPropertyChanged observed)
                    _subscription = new DrawingWeakPropertySubscription<DrawingDataGridCell>(observed, Cell, static (target, _, _, _) => target.RefreshValue());
            }
            Cell.Bind(owner, item, merge.Row, merge.Column, owner.Columns[merge.Column]);
        }
        public void Dispose() { try { _subscription?.Dispose(); } finally { Cell.Dispose(); } }
    }
    private readonly Dictionary<(DrawingDataGridMerge Merge, int FirstRow), MergedVisual> _merged = new();
    public bool ContainsPresentedCell(IDrawingDataGridCellPresentation cell) => !cell.IsDisposed &&
        (_merged.Values.Any(visual => ReferenceEquals(visual.Cell, cell)) ||
        ReferenceEquals(FindCell(cell.RowIndex, cell.ColumnIndex), cell));
    private DrawingDataGridCell? FindMergedCell(DrawingDataGridMerge merge, int row) =>
        _merged.Where(pair => ReferenceEquals(pair.Key.Merge, merge))
            .OrderBy(pair => pair.Value.Fragment.FirstRow <= row && pair.Value.Fragment.LastRow >= row ? 0 : 1)
            .ThenBy(pair => pair.Value.Fragment.FirstRow).Select(pair => pair.Value.Cell).FirstOrDefault();
    private readonly Dictionary<(int Level,int Start),DrawingDataGridColumnHeader> _headerGroups = new();
    public IReadOnlyCollection<DrawingDataGridCell> RealizedMergedCells => _merged.Values.Select(value => value.Cell).ToArray();
    private void RefreshMergedSelection(DrawingDataGridCell cell)
    {
        if (_owner is not { } owner) return;
        cell.IsCurrent = owner.CurrentRowIndex == cell.RowIndex && owner.CurrentColumnIndex == cell.ColumnIndex;
        cell.IsCellSelected = owner.SelectionUnit == DrawingDataGridSelectionUnit.Cell && owner.IsCellSelected(cell.RowIndex,cell.ColumnIndex);
    }
    private void RefreshMerges(DrawingDataGrid owner, bool force)
    {
        if (owner.MergedCells.Count == 0 && _merged.Count == 0) return;
        _mergedFrozen.Arrange(new Rect(0,0,FrozenViewportWidth,BodyHeight));
        _mergedScrolling.Arrange(new Rect(FrozenViewportWidth,0,ScrollingViewportWidth,BodyHeight));
        var wanted = new HashSet<(DrawingDataGridMerge Merge, int FirstRow)>();
        foreach (var merge in owner.MergedCells)
        {
            var first = _columns.FirstOrDefault(slot => slot.Index == merge.Column);
            var last = _columns.FirstOrDefault(slot => slot.Index == merge.LastColumn);
            if (first.Width <= 0 || last.Width <= 0) continue;
            var left = first.Position(HorizontalOffset, FrozenExtentWidth);
            var width = last.Left + last.Width - first.Left;
            var paneWidth = first.Frozen ? FrozenViewportWidth : ScrollingViewportWidth;
            if (left >= paneWidth || left + width <= 0) continue;
            var primary = true;
            foreach (var fragment in owner.GetMergeFragments(merge))
            {
                if (fragment.Top >= VerticalOffset + BodyHeight || fragment.Top + fragment.Height <= VerticalOffset) continue;
                var key = (merge, fragment.FirstRow); wanted.Add(key);
                if (!_merged.TryGetValue(key, out var visual))
                {
                    var cell = new DrawingDataGridCell { IsSemanticVisible = primary };
                    visual = new(cell); _merged.Add(key, visual);
                    (first.Frozen ? _mergedFrozen : _mergedScrolling).Children.Add(cell);
                    if (IsDisposed || owner.IsDisposed || cell.IsDisposed || !ReferenceEquals(_owner, owner)) return;
                    cell.RefreshControlTheme(resourceAncestryChanged: true);
                    if (IsDisposed || owner.IsDisposed || cell.IsDisposed || !ReferenceEquals(_owner, owner)) return;
                    visual.Bind(owner, merge, owner.IsRowLoaded(merge.Row) ? owner.Rows[merge.Row] : null);
                }
                else if (force || !owner.IsRowLoaded(merge.Row))
                    visual.Bind(owner, merge, owner.IsRowLoaded(merge.Row) ? owner.Rows[merge.Row] : null);
                if (IsDisposed || owner.IsDisposed || visual.Cell.IsDisposed || !ReferenceEquals(_owner, owner)) return;
                var panel = first.Frozen ? _mergedFrozen : _mergedScrolling;
                if (!ReferenceEquals(visual.Cell.VisualParent, panel))
                {
                    DrawingTree.MoveVisual(visual.Cell, panel.Children, panel.Children.Count);
                    if (IsDisposed || owner.IsDisposed || visual.Cell.IsDisposed || !ReferenceEquals(_owner, owner)) return;
                    visual.Cell.RefreshControlTheme(resourceAncestryChanged: true);
                    if (IsDisposed || owner.IsDisposed || visual.Cell.IsDisposed || !ReferenceEquals(_owner, owner)) return;
                }
                visual.Fragment = fragment;
                visual.Cell.SetLayoutState(first.Frozen, first.Frozen && last.Index == _columns.LastOrDefault(slot => slot.Frozen).Index && last.Frozen, merged: true, owner.GridLinesVisibility != DrawingDataGridGridLinesVisibility.None);
                visual.Cell.IsSemanticVisible = primary; primary = false;
                RefreshMergedSelection(visual.Cell);
                visual.Cell.Arrange(new Rect(left, fragment.Top - VerticalOffset, width, fragment.Height));
            }
        }
        foreach (var key in _merged.Keys.Where(key => !wanted.Contains(key)).ToArray())
        { var visual = _merged[key]; _merged.Remove(key); owner.CancelEditForRecycle(visual.Cell); visual.Dispose(); }
    }
    private void RefreshHeaderGroups(DrawingDataGrid owner)
    {
        var wanted = new HashSet<(int,int)>();
        for (var level = 0; level < owner.HeaderGroupDepth; level++)
        {
            var start = 0;
            while (start < _columns.Count)
            {
                var first = _columns[start]; var path = owner.Columns[first.Index].HeaderGroups;
                if (path.Count <= level) { start++; continue; }
                var end = start + 1;
                while (end < _columns.Count && _columns[end].Frozen == first.Frozen &&
                    owner.Columns[_columns[end].Index].HeaderGroups.Count > level &&
                    path.Take(level + 1).SequenceEqual(owner.Columns[_columns[end].Index].HeaderGroups.Take(level + 1))) end++;
                var last = _columns[end - 1]; var left = first.Position(HorizontalOffset,FrozenExtentWidth); var width = last.Left + last.Width - first.Left;
                if (left < (first.Frozen ? FrozenViewportWidth : ScrollingViewportWidth) && left + width > 0)
                {
                    var key = (level,first.Index); wanted.Add(key);
                    if (!_headerGroups.TryGetValue(key, out var header))
                    {
                        header = new();
                        _headerGroups.Add(key, header);
                    }
                    var parent = first.Frozen ? _frozenHeaders : _scrollingHeaders;
                    if (!ReferenceEquals(header.VisualParent, parent))
                    {
                        if (header.VisualParent is null) parent.Children.Add(header);
                        else DrawingTree.MoveVisual(header, parent.Children, parent.Children.Count);
                        if (IsDisposed || owner.IsDisposed || header.IsDisposed || !ReferenceEquals(_owner, owner)) return;
                        header.RefreshControlTheme(resourceAncestryChanged: true);
                    }
                    if (IsDisposed || owner.IsDisposed || header.IsDisposed || !ReferenceEquals(_owner, owner)) return;
                    header.BindGroup(owner, path[level], first.Index);
                    header.Arrange(new Rect(left, owner.GetColumnHeaderLevelTop(level), width, owner.GetColumnHeaderLevelHeight(level)));
                }
                start = end;
            }
        }
        foreach (var key in _headerGroups.Keys.Where(key => !wanted.Contains(key)).ToArray()) { var header = _headerGroups[key]; _headerGroups.Remove(key); header.Dispose(); }
    }
    private void ClearMergedParts()
    {
        var cleanup = new DrawingNotificationBatch();
        foreach (var visual in _merged.Values) cleanup.Dispose(visual); _merged.Clear();
        foreach (var header in _headerGroups.Values) cleanup.Dispose(header); _headerGroups.Clear(); cleanup.ThrowIfAny();
    }
}
