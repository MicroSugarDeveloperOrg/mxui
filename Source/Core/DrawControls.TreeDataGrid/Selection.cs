using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;

namespace MicroSugar.Mxui.DrawControls;
public class DrawingTreeDataGridSelectionChangedEventArgs : EventArgs
{
    public DrawingTreeDataGridSelectionChangedEventArgs()
    {
    }

    protected DrawingTreeDataGridSelectionChangedEventArgs(IReadOnlyList<DrawingTreeDataGridIndexPath> deselectedIndexes, IReadOnlyList<DrawingTreeDataGridIndexPath> selectedIndexes, IReadOnlyList<object?> deselectedItems, IReadOnlyList<object?> selectedItems, IReadOnlyList<DrawingTreeDataGridCellIndex> deselectedCells, IReadOnlyList<DrawingTreeDataGridCellIndex> selectedCells)
    {
        DeselectedIndexes = deselectedIndexes;
        SelectedIndexes = selectedIndexes;
        DeselectedItems = deselectedItems;
        SelectedItems = selectedItems;
        DeselectedCellIndexes = deselectedCells;
        SelectedCellIndexes = selectedCells;
    }

    public IReadOnlyList<DrawingTreeDataGridIndexPath> DeselectedIndexes { get; } = Array.Empty<DrawingTreeDataGridIndexPath>();
    public IReadOnlyList<DrawingTreeDataGridIndexPath> SelectedIndexes { get; } = Array.Empty<DrawingTreeDataGridIndexPath>();
    public IReadOnlyList<object?> DeselectedItems { get; } = Array.Empty<object?>();
    public IReadOnlyList<object?> SelectedItems { get; } = Array.Empty<object?>();
    public IReadOnlyList<DrawingTreeDataGridCellIndex> DeselectedCellIndexes { get; } = Array.Empty<DrawingTreeDataGridCellIndex>();
    public IReadOnlyList<DrawingTreeDataGridCellIndex> SelectedCellIndexes { get; } = Array.Empty<DrawingTreeDataGridCellIndex>();
}

public sealed class DrawingTreeDataGridSelectionChangedEventArgs<TModel> : DrawingTreeDataGridSelectionChangedEventArgs
{
    public DrawingTreeDataGridSelectionChangedEventArgs(IReadOnlyList<DrawingTreeDataGridIndexPath> deselectedIndexes, IReadOnlyList<DrawingTreeDataGridIndexPath> selectedIndexes, IReadOnlyList<TModel> deselectedItems, IReadOnlyList<TModel> selectedItems, IReadOnlyList<DrawingTreeDataGridCellIndex>? deselectedCells = null, IReadOnlyList<DrawingTreeDataGridCellIndex>? selectedCells = null) : base(deselectedIndexes, selectedIndexes, deselectedItems.Cast<object?>().ToArray(), selectedItems.Cast<object?>().ToArray(), deselectedCells ?? Array.Empty<DrawingTreeDataGridCellIndex>(), selectedCells ?? Array.Empty<DrawingTreeDataGridCellIndex>())
    {
        DeselectedItems = deselectedItems;
        SelectedItems = selectedItems;
    }

    public new IReadOnlyList<TModel> DeselectedItems { get; }
    public new IReadOnlyList<TModel> SelectedItems { get; }
}

public sealed class DrawingTreeDataGridIndexesChangedEventArgs(DrawingTreeDataGridIndexPath parentIndex, int startIndex, int endIndex, int delta) : EventArgs
{
    public DrawingTreeDataGridIndexPath ParentIndex { get; } = parentIndex;
    public int StartIndex { get; } = startIndex;
    public int EndIndex { get; } = endIndex;
    public int Delta { get; } = delta;
}

public sealed class DrawingTreeDataGridItemsResetEventArgs(DrawingTreeDataGridIndexPath parentIndex) : EventArgs
{
    public DrawingTreeDataGridIndexPath ParentIndex { get; } = parentIndex;
}

public abstract partial class DrawingTreeDataGridSelectionModel : INotifyPropertyChanged
{
    internal static bool SameModel<T>(object? value, T expected) => typeof(T).IsValueType || value?.GetType().IsValueType == true ? Equals(value, expected) : ReferenceEquals(value, expected);
    internal static bool TryModelValue<T>(object? value, out T model)
    {
        if (value is T typed)
        {
            model = typed;
            return true;
        }

        if (value is null && default(T)is null)
        {
            model = default!;
            return true;
        }

        model = default!;
        return false;
    }

    private bool _single = true;
    private bool _changingMode;
    protected DrawingTreeDataGridSelectionModel(DrawingTreeDataGridSource owner)
    {
        Owner = owner ?? throw new ArgumentNullException(nameof(owner));
        var weak = new WeakReference<DrawingTreeDataGridSelectionModel>(this);
        Action<IReadOnlyList<DrawingTreeDataGridIndexPath>, NotifyCollectionChangedEventArgs>? handler = null;
        handler = (parents, args) =>
        {
            if (weak.TryGetTarget(out var target))
                target.SourceStructureChanging(parents, args);
            else
                owner.StructureChanging -= handler;
        };
        owner.StructureChanging += handler;
        Action<Func<DrawingTreeDataGridIndexPath, DrawingTreeDataGridIndexPath?>>? mapped = null;
        mapped = map =>
        {
            if (weak.TryGetTarget(out var target))
                target.RemapPaths(map);
            else
                owner.PathsRemapped -= mapped;
        };
        owner.PathsRemapped += mapped;
    }

    internal DrawingTreeDataGridSource Owner { get; }

    public virtual bool SingleSelect
    {
        get => _single;
        set
        {
            if (_single == value || !CanChange())
                return;
            _changingMode = true;
            try
            {
                _single = value;
                OnSelectionModeChanged();
                RaisePropertyChanged(nameof(SingleSelect));
            }
            finally
            {
                _changingMode = false;
            }
        }
    }

    protected abstract void OnSelectionModeChanged();
    public abstract bool IsCellSelectionModel { get; }
    public IEnumerable Source => Owner.Items;
    public abstract DrawingTreeDataGridIndexPath SelectedRowIndex { get; set; }
    public object? SelectedRowItem => Owner.TryModel(SelectedRowIndex, out var value) ? value : null;
    protected bool HasUntypedSelectionChangedHandlers => SelectionChanged is not null;

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler<DrawingTreeDataGridSelectionChangedEventArgs>? SelectionChanged;
    public event EventHandler<DrawingTreeDataGridIndexesChangedEventArgs>? IndexesChanged;
    public event EventHandler<DrawingTreeDataGridItemsResetEventArgs>? SourceReset;
    internal event CancelEventHandler? Changing;
    protected bool CanChange()
    {
        if (_changingMode)
            return true;
        var args = new CancelEventArgs();
        Changing?.Invoke(this, args);
        return !args.Cancel;
    }

    protected void RaisePropertyChanged(string name) => PropertyChanged?.Invoke(this, new(name));
    protected void RaiseUntypedSelectionChanged(DrawingTreeDataGridSelectionChangedEventArgs args)
    {
        SelectionChanged?.Invoke(this, args);
        InteractionChanged?.Invoke(this, EventArgs.Empty);
    }

    protected void RaiseIndexesChanged(DrawingTreeDataGridIndexesChangedEventArgs args) => IndexesChanged?.Invoke(this, args);
    protected void RaiseSourceReset(DrawingTreeDataGridItemsResetEventArgs args) => SourceReset?.Invoke(this, args);
    protected virtual void SetSource(IEnumerable source)
    {
        if (source is null)
            throw new ArgumentNullException(nameof(source));
        ResetSource();
    }

    internal abstract void ResetSource();
    internal abstract void PruneInvalid();
    internal virtual void ColumnsChanging(NotifyCollectionChangedEventArgs args)
    {
    }

    internal abstract void RemapPaths(Func<DrawingTreeDataGridIndexPath, DrawingTreeDataGridIndexPath?> map);
    protected abstract void RemapSelection(IReadOnlyList<DrawingTreeDataGridIndexPath> parents, NotifyCollectionChangedEventArgs args);
    private void SourceStructureChanging(IReadOnlyList<DrawingTreeDataGridIndexPath> parents, NotifyCollectionChangedEventArgs args) => RemapSelection(parents, args);
    internal abstract bool RowSelected(DrawingTreeDataGridIndexPath path);
    internal abstract bool CellSelected(int column, DrawingTreeDataGridIndexPath path);
    internal abstract void SelectPosition(int column, DrawingTreeDataGridIndexPath path, bool extend, bool toggle);
    public abstract void Clear();
    public abstract void SelectAll();
}

public interface IDrawingTreeDataGridRowSelection
{
    int Count { get; }

    IReadOnlyList<DrawingTreeDataGridIndexPath> SelectedIndexes { get; }

    IReadOnlyList<object?> SelectedItems { get; }

    DrawingTreeDataGridIndexPath SelectedIndex { get; set; }

    bool IsSelected(DrawingTreeDataGridIndexPath index);
    void Select(DrawingTreeDataGridIndexPath index);
    void Deselect(DrawingTreeDataGridIndexPath index);
}

public interface IDrawingTreeDataGridCellSelection
{
    DrawingTreeDataGridCellIndex SelectedIndex { get; set; }

    IReadOnlyList<DrawingTreeDataGridCellIndex> SelectedIndexes { get; }

    bool IsSelected(DrawingTreeDataGridCellIndex index);
}

public class DrawingTreeDataGridRowSelectionModel<TModel> : DrawingTreeDataGridSelectionModel, IDrawingTreeDataGridRowSelection
{
    private Dictionary<DrawingTreeDataGridIndexPath, TModel> _selected = new();
    private DrawingTreeDataGridIndexPath _primary;
    private int _batch;
    private Dictionary<DrawingTreeDataGridIndexPath, TModel>? _before;
    private bool _publishing;
    private bool _draining;
    private DrawingTreeDataGridIndexPath _publishedPrimary;
    private readonly Queue<Action> _queued = new();
    public DrawingTreeDataGridRowSelectionModel(DrawingTreeDataGridSource<TModel> source) : base(source)
    {
    }

    public int Count => _selected.Count;
    public override bool IsCellSelectionModel => false;

    public DrawingTreeDataGridIndexPath SelectedIndex
    {
        get => _primary;
        set
        {
            if (value.Count == 0)
            {
                Clear();
                return;
            }

            Owner.ObserveProjection();
            if (!Owner.TryModel(value, out var item) || !TryModelValue<TModel>(item, out var model))
                return;
            Apply(next =>
            {
                next.Clear();
                next[value] = model;
                _primary = value;
                AnchorIndex = RangeAnchorIndex = value;
            });
        }
    }

    public TModel? SelectedItem => _selected.TryGetValue(_primary, out var model) ? model : default;
    public IReadOnlyList<DrawingTreeDataGridIndexPath> SelectedIndexes => Array.AsReadOnly(_selected.Keys.OrderBy(path => path).ToArray());
    public IReadOnlyList<TModel> SelectedItems => Array.AsReadOnly(_selected.OrderBy(pair => pair.Key).Select(pair => pair.Value).ToArray());

    IReadOnlyList<object?> IDrawingTreeDataGridRowSelection.SelectedItems => Array.AsReadOnly(SelectedItems.Cast<object?>().ToArray());
    public DrawingTreeDataGridIndexPath AnchorIndex { get; set; }
    public DrawingTreeDataGridIndexPath RangeAnchorIndex { get; set; }
    public override DrawingTreeDataGridIndexPath SelectedRowIndex { get => SelectedIndex; set => SelectedIndex = value; }

    public new event EventHandler<DrawingTreeDataGridSelectionChangedEventArgs<TModel>>? SelectionChanged;
    public bool IsSelected(DrawingTreeDataGridIndexPath index) => _selected.ContainsKey(index);
    public void Select(DrawingTreeDataGridIndexPath index)
    {
        Owner.ObserveProjection();
        if (!Owner.TryModel(index, out var item) || !TryModelValue<TModel>(item, out var model))
            return;
        Apply(next =>
        {
            if (SingleSelect)
                next.Clear();
            next[index] = model;
            _primary = index;
            if (AnchorIndex.Count == 0)
                AnchorIndex = RangeAnchorIndex = index;
        });
    }

    public void Deselect(DrawingTreeDataGridIndexPath index) => Apply(next =>
    {
        next.Remove(index);
        if (_primary == index)
            _primary = next.Keys.FirstOrDefault();
    });
    public override void Clear() => Apply(next =>
    {
        next.Clear();
        _primary = default;
        AnchorIndex = RangeAnchorIndex = default;
    });
    public override void SelectAll()
    {
        if (SingleSelect)
            return;
        if (Owner.Rows.Count > 1_000_000)
            throw new InvalidOperationException("Selection exceeds the row budget.");
        var desired = new Dictionary<DrawingTreeDataGridIndexPath, TModel>();
        foreach (var row in Owner.Rows)
            if (TryModelValue<TModel>(row.Model, out var model))
                desired[row.ModelIndexPath] = model;
        Apply(next =>
        {
            next.Clear();
            foreach (var pair in desired)
                next.Add(pair.Key, pair.Value);
            _primary = next.Keys.FirstOrDefault();
        });
    }

    public void SelectRange(DrawingTreeDataGridIndexPath start, DrawingTreeDataGridIndexPath end)
    {
        if (SingleSelect)
        {
            SelectedIndex = end;
            return;
        }

        var a = Owner.ModelIndexToRowIndex(start);
        var b = Owner.ModelIndexToRowIndex(end);
        if (a < 0 || b < 0)
            return;
        var desired = new Dictionary<DrawingTreeDataGridIndexPath, TModel>();
        for (var i = Math.Min(a, b); i <= Math.Max(a, b); i++)
        {
            var row = Owner.Rows[i];
            if (TryModelValue<TModel>(row.Model, out var model))
                desired[row.ModelIndexPath] = model;
        }

        Apply(next =>
        {
            next.Clear();
            foreach (var pair in desired)
                next.Add(pair.Key, pair.Value);
            _primary = end;
            RangeAnchorIndex = start;
        });
    }

    public readonly struct BatchUpdateOperation : IDisposable
    {
        private readonly BatchLease _lease;
        public BatchUpdateOperation(DrawingTreeDataGridRowSelectionModel<TModel> owner)
        {
            _lease = new(owner);
            owner.BeginBatchUpdate();
        }

        public void Dispose() => _lease?.Dispose();
    }

    private sealed class BatchLease(DrawingTreeDataGridRowSelectionModel<TModel> owner) : IDisposable
    {
        private DrawingTreeDataGridRowSelectionModel<TModel>? _owner = owner;
        public void Dispose()
        {
            var current = Interlocked.Exchange(ref _owner, null);
            current?.EndBatchUpdate();
        }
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

    private void Apply(Action<Dictionary<DrawingTreeDataGridIndexPath, TModel>> action, bool authorized = true)
    {
        if (_publishing)
        {
            _queued.Enqueue(() => Apply(action, authorized));
            return;
        }

        if (authorized && !CanChange())
            return;
        var before = _batch == 0 ? new Dictionary<DrawingTreeDataGridIndexPath, TModel>(_selected) : null;
        var previous = _primary;
        var proposed = _batch == 0 ? new Dictionary<DrawingTreeDataGridIndexPath, TModel>(_selected) : _selected;
        try
        {
            action(proposed);
        }
        catch
        {
            _primary = previous;
            throw;
        }

        _selected = proposed;
        if (_batch == 0)
            Publish(before!);
    }

    private void Publish(Dictionary<DrawingTreeDataGridIndexPath, TModel> before)
    {
        var removed = before.Where(pair => !_selected.ContainsKey(pair.Key)).ToArray();
        var added = _selected.Where(pair => !before.ContainsKey(pair.Key)).ToArray();
        if (removed.Length == 0 && added.Length == 0 && _publishedPrimary == _primary)
            return;
        _publishedPrimary = _primary;
        var args = new DrawingTreeDataGridSelectionChangedEventArgs<TModel>(Array.AsReadOnly(removed.Select(pair => pair.Key).ToArray()), Array.AsReadOnly(added.Select(pair => pair.Key).ToArray()), Array.AsReadOnly(removed.Select(pair => pair.Value).ToArray()), Array.AsReadOnly(added.Select(pair => pair.Value).ToArray()));
        _publishing = true;
        try
        {
            foreach (var property in new[]
            {
                nameof(Count),
                nameof(SelectedIndex),
                nameof(SelectedItem),
                nameof(SelectedIndexes),
                nameof(SelectedItems),
                nameof(SelectedRowIndex),
                nameof(SelectedRowItem)
            }

            )
                RaisePropertyChanged(property);
            if (removed.Length != 0 || added.Length != 0)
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
        Apply(next =>
        {
            next.Clear();
            _primary = default;
            AnchorIndex = RangeAnchorIndex = default;
        }, false);
        RaiseSourceReset(new(default));
    }

    internal override void PruneInvalid() => Apply(next =>
    {
        foreach (var path in next.Keys.ToArray())
            if (!Owner.TryModel(path, out var model) || !SameModel(model, next[path]))
                next.Remove(path);
        if (!next.ContainsKey(_primary))
            _primary = next.Keys.FirstOrDefault();
    }, false);
    protected override void RemapSelection(IReadOnlyList<DrawingTreeDataGridIndexPath> parents, NotifyCollectionChangedEventArgs args)
    {
        var previous = _selected;
        var mapped = new Dictionary<DrawingTreeDataGridIndexPath, TModel>();
        DrawingTreeDataGridIndexPath? Remap(DrawingTreeDataGridIndexPath path)
        {
            DrawingTreeDataGridIndexPath? result = path;
            foreach (var parent in parents)
                if (result is { } current)
                    result = DrawingTreeDataGridSource.RemapPath(current, parent, args);
            return result;
        }

        foreach (var entry in previous)
            if (Remap(entry.Key)is { } path)
                mapped[path] = entry.Value;
        _primary = Remap(_primary) ?? default;
        AnchorIndex = Remap(AnchorIndex) ?? default;
        RangeAnchorIndex = Remap(RangeAnchorIndex) ?? default;
        _selected = mapped;
        if (!mapped.ContainsKey(_primary))
            _primary = mapped.Keys.FirstOrDefault();
        foreach (var parent in parents)
            RaiseIndexesChanged(new(parent, args.OldStartingIndex, args.NewStartingIndex, (args.NewItems?.Count ?? 0) - (args.OldItems?.Count ?? 0)));
        // A topology notification is published once; preserved occurrences are not reported as new selections.
        var removed = previous.Where(entry => Remap(entry.Key)is null).ToArray();
        if (removed.Length > 0)
        {
            var change = new DrawingTreeDataGridSelectionChangedEventArgs<TModel>(removed.Select(e => e.Key).ToArray(), Array.Empty<DrawingTreeDataGridIndexPath>(), removed.Select(e => e.Value).ToArray(), Array.Empty<TModel>());
            RaiseUntypedSelectionChanged(change);
            SelectionChanged?.Invoke(this, change);
        }

        foreach (var property in new[]
        {
            nameof(Count),
            nameof(SelectedIndex),
            nameof(SelectedIndexes),
            nameof(SelectedItems),
            nameof(SelectedItem)
        }

        )
            RaisePropertyChanged(property);
        if (args.Action == NotifyCollectionChangedAction.Reset)
            foreach (var parent in parents)
                RaiseSourceReset(new(parent));
    }

    internal override void RemapPaths(Func<DrawingTreeDataGridIndexPath, DrawingTreeDataGridIndexPath?> map)
    {
        var next = new Dictionary<DrawingTreeDataGridIndexPath, TModel>();
        foreach (var pair in _selected)
            if (map(pair.Key)is { } path)
                next[path] = pair.Value;
        _selected = next;
        _primary = map(_primary) ?? default;
        AnchorIndex = map(AnchorIndex) ?? default;
        RangeAnchorIndex = map(RangeAnchorIndex) ?? default;
        foreach (var property in new[]
        {
            nameof(Count),
            nameof(SelectedIndex),
            nameof(SelectedItem),
            nameof(SelectedIndexes),
            nameof(SelectedItems),
            nameof(SelectedRowIndex),
            nameof(SelectedRowItem)
        }

        )
            RaisePropertyChanged(property);
        RaiseIndexesChanged(new(default, 0, Math.Max(0, Owner.Rows.Count - 1), 0));
    }

    internal override bool RowSelected(DrawingTreeDataGridIndexPath path) => IsSelected(path);
    internal override bool CellSelected(int column, DrawingTreeDataGridIndexPath path) => IsSelected(path);
    internal override void SelectPosition(int column, DrawingTreeDataGridIndexPath path, bool extend, bool toggle)
    {
        if (extend && RangeAnchorIndex.Count > 0)
            SelectRange(RangeAnchorIndex, path);
        else if (toggle && !SingleSelect)
        {
            if (IsSelected(path))
                Deselect(path);
            else
                Select(path);
        }
        else
            SelectedIndex = path;
    }
}
