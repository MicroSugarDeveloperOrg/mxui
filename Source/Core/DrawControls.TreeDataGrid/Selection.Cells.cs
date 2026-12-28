using System.Collections.Specialized;

namespace MicroSugar.Mxui.DrawControls;
public class DrawingTreeDataGridCellSelectionModel<TModel> : DrawingTreeDataGridSelectionModel, IDrawingTreeDataGridCellSelection
{
    private Dictionary<DrawingTreeDataGridCellIndex, TModel> _selected = new();
    private DrawingTreeDataGridCellIndex _primary = new(-1, default), _anchor = new(-1, default), _published = new(-1, default);
    private Dictionary<DrawingTreeDataGridCellIndex, TModel>? _before;
    private int _batch;
    private bool _publishing;
    private bool _draining;
    private readonly Queue<Action> _queued = new();
    public DrawingTreeDataGridCellSelectionModel(DrawingTreeDataGridSource<TModel> source) : base(source)
    {
    }

    public int Count => _selected.Count;
    public override bool IsCellSelectionModel => true;

    public DrawingTreeDataGridCellIndex SelectedIndex
    {
        get => _primary;
        set
        {
            if (value.RowIndex.Count == 0 || value.ColumnIndex < 0)
            {
                Clear();
                return;
            }

            if (!TryModel(value, out var model))
                return;
            Change(next =>
            {
                next.Clear();
                next.Add(value, model);
                _primary = _anchor = value;
            });
        }
    }

    public IReadOnlyList<DrawingTreeDataGridCellIndex> SelectedIndexes => Array.AsReadOnly(_selected.Keys.OrderBy(cell => cell.RowIndex).ThenBy(cell => cell.ColumnIndex).ToArray());
    public override DrawingTreeDataGridIndexPath SelectedRowIndex { get => _primary.RowIndex; set => SelectedIndex = new(Math.Max(0, _primary.ColumnIndex), value); }

    public new event EventHandler<DrawingTreeDataGridSelectionChangedEventArgs<TModel>>? SelectionChanged;
    private bool TryModel(DrawingTreeDataGridCellIndex cell, out TModel model)
    {
        Owner.ObserveProjection();
        if (cell.ColumnIndex >= 0 && cell.ColumnIndex < Owner.Columns.Count && Owner.TryModel(cell.RowIndex, out var item) && TryModelValue<TModel>(item, out var value))
        {
            model = value;
            return true;
        }

        model = default!;
        return false;
    }

    public bool IsSelected(DrawingTreeDataGridCellIndex index) => _selected.ContainsKey(index);
    public bool IsSelected(int columnIndex, DrawingTreeDataGridIndexPath rowIndex) => IsSelected(new(columnIndex, rowIndex));
    public override void Clear() => Change(next =>
    {
        next.Clear();
        _primary = _anchor = new(-1, default);
    });
    public void SetSelectedRange(DrawingTreeDataGridCellIndex start, int columnCount, int rowCount) => SetRange(start, columnCount, rowCount, start, start);
    private void SetRange(DrawingTreeDataGridCellIndex start, int columnCount, int rowCount, DrawingTreeDataGridCellIndex primary, DrawingTreeDataGridCellIndex anchor)
    {
        if (columnCount < 0 || rowCount < 0)
            throw new ArgumentOutOfRangeException(nameof(columnCount));
        if ((long)columnCount * rowCount > 1_000_000)
            throw new InvalidOperationException("Selection exceeds the cell budget.");
        var first = Owner.ModelIndexToRowIndex(start.RowIndex);
        if (first < 0 || start.ColumnIndex < 0 || start.ColumnIndex > Owner.Columns.Count - columnCount || first > Owner.Rows.Count - rowCount)
            return;
        if (SingleSelect)
        {
            SelectedIndex = start;
            return;
        }

        var desired = new Dictionary<DrawingTreeDataGridCellIndex, TModel>();
        for (var row = first; row < first + rowCount; row++)
            for (var column = start.ColumnIndex; column < start.ColumnIndex + columnCount; column++)
            {
                var cell = new DrawingTreeDataGridCellIndex(column, Owner.RowIndexToModelIndex(row));
                if (TryModel(cell, out var model))
                    desired.Add(cell, model);
            }

        Change(next =>
        {
            next.Clear();
            foreach (var pair in desired)
                next.Add(pair.Key, pair.Value);
            _primary = desired.ContainsKey(primary) ? primary : new(-1, default);
            _anchor = anchor;
        });
    }

    public override void SelectAll()
    {
        if (!SingleSelect && Owner.Rows.Count > 0 && Owner.Columns.Count > 0)
            SetSelectedRange(new(0, Owner.RowIndexToModelIndex(0)), Owner.Columns.Count, Owner.Rows.Count);
    }

    public readonly struct BatchUpdateOperation : IDisposable
    {
        private readonly BatchLease _lease;
        public BatchUpdateOperation(DrawingTreeDataGridCellSelectionModel<TModel> owner)
        {
            _lease = new(owner);
            owner.BeginBatchUpdate();
        }

        public void Dispose() => _lease?.Dispose();
    }

    private sealed class BatchLease(DrawingTreeDataGridCellSelectionModel<TModel> owner) : IDisposable
    {
        private DrawingTreeDataGridCellSelectionModel<TModel>? _owner = owner;
        public void Dispose() => Interlocked.Exchange(ref _owner, null)?.EndBatchUpdate();
    }

    public BatchUpdateOperation BatchUpdate() => new(this);
    public void BeginBatchUpdate()
    {
        if (_batch++ == 0)
            _before = new(_selected);
    }

    public void EndBatchUpdate()
    {
        if (_batch == 0)
            throw new InvalidOperationException("There is no selection batch.");
        if (--_batch == 0)
        {
            var before = _before!;
            _before = null;
            Publish(before);
        }
    }

    private void Change(Action<Dictionary<DrawingTreeDataGridCellIndex, TModel>> action, bool authorize = true)
    {
        if (_publishing)
        {
            _queued.Enqueue(() => Change(action, authorize));
            return;
        }

        if (authorize && !CanChange())
            return;
        var old = _selected;
        var primary = _primary;
        var anchor = _anchor;
        var next = _batch == 0 ? new Dictionary<DrawingTreeDataGridCellIndex, TModel>(_selected) : _selected;
        try
        {
            action(next);
        }
        catch
        {
            _primary = primary;
            _anchor = anchor;
            throw;
        }

        _selected = next;
        if (_batch == 0)
            Publish(old);
    }

    private void Publish(Dictionary<DrawingTreeDataGridCellIndex, TModel> before)
    {
        var removed = before.Where(pair => !_selected.ContainsKey(pair.Key)).ToArray();
        var added = _selected.Where(pair => !before.ContainsKey(pair.Key)).ToArray();
        if (removed.Length == 0 && added.Length == 0 && _primary == _published)
            return;
        _published = _primary;
        var removedRows = removed.GroupBy(pair => pair.Key.RowIndex).ToArray();
        var addedRows = added.GroupBy(pair => pair.Key.RowIndex).ToArray();
        var args = new DrawingTreeDataGridSelectionChangedEventArgs<TModel>(Array.AsReadOnly(removedRows.Select(group => group.Key).ToArray()), Array.AsReadOnly(addedRows.Select(group => group.Key).ToArray()), Array.AsReadOnly(removedRows.Select(group => group.First().Value).ToArray()), Array.AsReadOnly(addedRows.Select(group => group.First().Value).ToArray()), Array.AsReadOnly(removed.Select(pair => pair.Key).ToArray()), Array.AsReadOnly(added.Select(pair => pair.Key).ToArray()));
        _publishing = true;
        try
        {
            foreach (var property in new[]
            {
                nameof(Count),
                nameof(SelectedIndex),
                nameof(SelectedIndexes),
                nameof(SelectedRowIndex),
                nameof(SelectedRowItem)
            }

            )
                RaisePropertyChanged(property);
            if (removed.Length > 0 || added.Length > 0)
            {
                RaiseUntypedSelectionChanged(args);
                SelectionChanged?.Invoke(this, args);
            }
        }
        finally
        {
            _publishing = false;
        }

        if (!_draining)
        {
            _draining = true;
            try
            {
                var passes = 0;
                while (_queued.Count > 0)
                {
                    if (++passes > 64)
                    {
                        _queued.Clear();
                        throw new InvalidOperationException("Selection keeps changing during notification.");
                    }

                    _queued.Dequeue()();
                }
            }
            finally
            {
                _draining = false;
            }
        }
    }

    protected override void OnSelectionModeChanged()
    {
        if (SingleSelect && Count > 1)
            SelectedIndex = _primary;
    }

    internal override void ResetSource()
    {
        Change(next =>
        {
            next.Clear();
            _primary = _anchor = new(-1, default);
        }, false);
        RaiseSourceReset(new(default));
    }

    internal override void PruneInvalid() => Change(next =>
    {
        foreach (var cell in next.Keys.ToArray())
            if (!TryModel(cell, out var model) || !SameModel(model, next[cell]))
                next.Remove(cell);
        Normalize(next);
    }, false);
    private void Normalize(Dictionary<DrawingTreeDataGridCellIndex, TModel> next)
    {
        if (!next.ContainsKey(_primary))
            _primary = next.Count > 0 ? next.Keys.First() : new(-1, default);
        if (!next.ContainsKey(_anchor))
            _anchor = _primary;
    }

    protected override void RemapSelection(IReadOnlyList<DrawingTreeDataGridIndexPath> parents, NotifyCollectionChangedEventArgs args)
    {
        DrawingTreeDataGridCellIndex? Map(DrawingTreeDataGridCellIndex cell)
        {
            DrawingTreeDataGridIndexPath? path = cell.RowIndex;
            foreach (var parent in parents)
                if (path is { } current)
                    path = DrawingTreeDataGridSource.RemapPath(current, parent, args);
            return path is { } mapped ? new(cell.ColumnIndex, mapped) : null;
        }

        MapSelection(Map);
        foreach (var parent in parents)
            RaiseIndexesChanged(new(parent, args.OldStartingIndex, args.NewStartingIndex, (args.NewItems?.Count ?? 0) - (args.OldItems?.Count ?? 0)));
        if (args.Action == NotifyCollectionChangedAction.Reset)
            foreach (var parent in parents)
                RaiseSourceReset(new(parent));
    }

    internal override void ColumnsChanging(NotifyCollectionChangedEventArgs args)
    {
        DrawingTreeDataGridCellIndex? Map(DrawingTreeDataGridCellIndex cell)
        {
            if (cell.ColumnIndex < 0)
                return null;
            var path = DrawingTreeDataGridSource.RemapPath(new(cell.ColumnIndex), default, args);
            return path is { Count: 1 } mapped ? new(mapped[0], cell.RowIndex) : null;
        }

        MapSelection(Map);
    }

    private void MapSelection(Func<DrawingTreeDataGridCellIndex, DrawingTreeDataGridCellIndex?> map)
    {
        var old = _selected;
        var retained = new Dictionary<DrawingTreeDataGridCellIndex, TModel>();
        var removed = new Dictionary<DrawingTreeDataGridCellIndex, TModel>();
        foreach (var pair in old)
        {
            if (map(pair.Key)is { } cell)
                retained[cell] = pair.Value;
            else
                removed.Add(pair.Key, pair.Value);
        }

        _primary = map(_primary) ?? new(-1, default);
        _anchor = map(_anchor) ?? new(-1, default);
        _selected = retained;
        Normalize(retained);
        var baseline = new Dictionary<DrawingTreeDataGridCellIndex, TModel>(retained);
        foreach (var pair in removed)
            baseline[pair.Key] = pair.Value;
        if (_batch == 0)
            Publish(baseline);
        else if (_before is not null)
        {
            var mapped = new Dictionary<DrawingTreeDataGridCellIndex, TModel>();
            foreach (var pair in _before)
                if (map(pair.Key)is { } cell)
                    mapped[cell] = pair.Value;
            _before = mapped;
        }

        foreach (var property in new[]
        {
            nameof(SelectedIndex),
            nameof(SelectedIndexes),
            nameof(SelectedRowIndex),
            nameof(SelectedRowItem)
        }

        )
            RaisePropertyChanged(property);
    }

    internal override void RemapPaths(Func<DrawingTreeDataGridIndexPath, DrawingTreeDataGridIndexPath?> map) => MapSelection(cell => map(cell.RowIndex)is { } path ? new DrawingTreeDataGridCellIndex(cell.ColumnIndex, path) : null);
    internal override bool RowSelected(DrawingTreeDataGridIndexPath path) => _selected.Keys.Any(cell => cell.RowIndex == path);
    internal override bool CellSelected(int column, DrawingTreeDataGridIndexPath path) => IsSelected(column, path);
    internal override void SelectPosition(int column, DrawingTreeDataGridIndexPath path, bool extend, bool toggle)
    {
        var target = new DrawingTreeDataGridCellIndex(column, path);
        if (extend && !SingleSelect && _anchor.RowIndex.Count > 0)
        {
            var first = Owner.ModelIndexToRowIndex(_anchor.RowIndex);
            var last = Owner.ModelIndexToRowIndex(path);
            if (first < 0 || last < 0)
                return;
            SetRange(new(Math.Min(column, _anchor.ColumnIndex), Owner.RowIndexToModelIndex(Math.Min(first, last))), Math.Abs(column - _anchor.ColumnIndex) + 1, Math.Abs(first - last) + 1, target, _anchor);
        }
        else if (toggle && !SingleSelect && TryModel(target, out var model))
            Change(next =>
            {
                if (!next.Remove(target))
                    next.Add(target, model);
                _primary = next.ContainsKey(target) ? target : next.Keys.FirstOrDefault();
                _anchor = target;
            });
        else
            SelectedIndex = target;
    }
}
