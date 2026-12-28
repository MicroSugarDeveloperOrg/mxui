using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;
/// <summary>Independent data and occurrence owner. Sources are borrowed by controls and never own application models.</summary>
public abstract partial class DrawingTreeDataGridSource : BindableObject, IDisposable
{
    public static readonly BindableProperty<DrawingTreeDataGridSource, bool> AutoDragDropRowsProperty = BindableProperty<DrawingTreeDataGridSource, bool>.Create(nameof(AutoDragDropRows), false);
    public static readonly BindableProperty<DrawingTreeDataGridSource, bool> CanUserReorderColumnsProperty = BindableProperty<DrawingTreeDataGridSource, bool>.Create(nameof(CanUserReorderColumns), false);
    public static readonly BindableProperty<DrawingTreeDataGridSource, bool> CanUserResizeColumnsProperty = BindableProperty<DrawingTreeDataGridSource, bool>.Create(nameof(CanUserResizeColumns), false);
    public static readonly BindableProperty<DrawingTreeDataGridSource, bool> CanUserSortColumnsProperty = BindableProperty<DrawingTreeDataGridSource, bool>.Create(nameof(CanUserSortColumns), true);
    public static readonly BindableProperty<DrawingTreeDataGridSource, bool> AllowTriStateSortingProperty = BindableProperty<DrawingTreeDataGridSource, bool>.Create(nameof(AllowTriStateSorting), false);
    public static readonly BindableProperty<DrawingTreeDataGridSource, int> FrozenColumnCountProperty = BindableProperty<DrawingTreeDataGridSource, int>.Create(nameof(FrozenColumnCount), 0, validateValue: static (_, value) => value >= 0);
    public static readonly BindableProperty<DrawingTreeDataGridSource, bool> ShowColumnHeadersProperty = BindableProperty<DrawingTreeDataGridSource, bool>.Create(nameof(ShowColumnHeaders), true);
    public bool AutoDragDropRows { get => GetValue(AutoDragDropRowsProperty); set => SetValue(AutoDragDropRowsProperty, value); }
    public bool CanUserReorderColumns { get => GetValue(CanUserReorderColumnsProperty); set => SetValue(CanUserReorderColumnsProperty, value); }
    public bool CanUserResizeColumns { get => GetValue(CanUserResizeColumnsProperty); set => SetValue(CanUserResizeColumnsProperty, value); }
    public bool CanUserSortColumns { get => GetValue(CanUserSortColumnsProperty); set => SetValue(CanUserSortColumnsProperty, value); }
    public bool AllowTriStateSorting { get => GetValue(AllowTriStateSortingProperty); set => SetValue(AllowTriStateSortingProperty, value); }
    public int FrozenColumnCount { get => GetValue(FrozenColumnCountProperty); set => SetValue(FrozenColumnCountProperty, value); }
    public bool ShowColumnHeaders { get => GetValue(ShowColumnHeadersProperty); set => SetValue(ShowColumnHeadersProperty, value); }

    internal abstract DrawingTreeDataGridSelectionModel CreateSelection(bool cell);
    public DrawingTreeDataGridColumns Columns { get; } = new();

    private bool _observed, _projectionDirty;
    internal void ObserveProjection()
    {
        if (_disposed)
            return;
        _observed = true;
        if (_projectionDirty && !_refreshing)
            Refresh();
    }

    public DrawingTreeDataGridRows Rows
    {
        get
        {
            ObserveProjection();
            return _rows;
        }
    }

    public bool IsHierarchical { get; private set; }
    public bool IsFiltered => _filter is not null;
    public bool IsSorted => _comparison is not null;
    public IEnumerable<object?> Items => Enumerate(_roots);

    public DrawingTreeDataGridSelectionModel? Selection
    {
        get
        {
            ObserveProjection();
            return _selection;
        }

        set
        {
            ThrowIfDisposed();
            if (ReferenceEquals(_selection, value))
                return;
            if (value is not null && !ReferenceEquals(value.Owner, this))
                throw new ArgumentException("The selection model belongs to another source.", nameof(value));
            _selection = value;
            RaisePropertyChanged();
        }
    }

    private DrawingTreeDataGridSelectionModel? _selection;
    private readonly SourceRows _rows;
    private protected IList _roots = Array.Empty<object>();
    private IEnumerable? _original;
    private int[]? _flatOrder;
    private int[]? _flatReverse;
    private List<TreeGridRowModel> _tree = new();
    private Dictionary<DrawingTreeDataGridIndexPath, int> _rowIndexes = new();
    private protected Func<object?, bool>? _filter;
    private protected Comparison<object?>? _comparison;
    private DrawingTreeDataGridColumn? _sortColumn;
    private DrawingTreeDataGridColumn? _valueSortColumn;
    private ListSortDirection _valueSortDirection;
    private readonly Dictionary<DrawingTreeDataGridIndexPath, bool> _expansion = new();
    private DrawingTreeDataGridHierarchicalExpanderColumn? _lockedExpander;
    private List<IDisposable> _observations = new();
    private readonly WeakReference<DrawingTreeDataGridSource> _weakSelf;
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, ChildSnapshot> _childSnapshots = new();
    private sealed class ChildSnapshot(IList items)
    {
        internal IList Items { get; } = items;
    }

    private readonly Dictionary<DrawingTreeDataGridColumn, PropertyChangedEventHandler> _columnObservers = new();
    private bool _disposed, _refreshing, _pending, _writingExpansion;
    private long _revision;
    public long Version => _revision;
    public bool IsDisposed => _disposed;

    private event EventHandler? _viewChanged;
    public event EventHandler? ViewChanged
    {
        add
        {
            ObserveProjection();
            _viewChanged += value;
        }

        remove
        {
            _viewChanged -= value;
        }
    }

    public event EventHandler<DrawingTreeDataGridRowModelEventArgs>? RowExpanding;
    public event EventHandler<DrawingTreeDataGridRowModelEventArgs>? RowExpanded;
    public event EventHandler<DrawingTreeDataGridRowModelEventArgs>? RowCollapsing;
    public event EventHandler<DrawingTreeDataGridRowModelEventArgs>? RowCollapsed;
    internal event Action<IReadOnlyList<DrawingTreeDataGridIndexPath>, NotifyCollectionChangedEventArgs>? StructureChanging;
    protected DrawingTreeDataGridSource()
    {
        _rows = new(this);
        _weakSelf = new(this);
        Columns.Validate = values =>
        {
            if (_lockedExpander is not null && !values.Any(v => ReferenceEquals(v, _lockedExpander)))
                throw new InvalidOperationException("The active expander column cannot be removed or replaced.");
        };
        Columns.CollectionChanged += ColumnsChanged;
    }

    protected void Initialize(IEnumerable items, bool hierarchical)
    {
        IsHierarchical = hierarchical;
        SetItems(items);
    }

    protected void SetItems(IEnumerable items)
    {
        ThrowIfDisposed();
        if (items is null)
            throw new ArgumentNullException(nameof(items));
        var proposed = Index(items);
        var old = _roots;
        var original = _original;
        var expansion = _expansion.ToArray();
        var children = _loadedChildren.ToArray();
        var heights = _rowHeights.ToArray();
        _expansion.Clear();
        _loadedChildren.Clear();
        _rowHeights.Clear();
        _roots = proposed;
        _original = items;
        try
        {
            if (_observed)
                Refresh();
            else
                _projectionDirty = true;
        }
        catch
        {
            _roots = old;
            _original = original;
            _expansion.Clear();
            foreach (var entry in expansion)
                _expansion[entry.Key] = entry.Value;
            _loadedChildren.Clear();
            foreach (var entry in children)
                _loadedChildren[entry.Key] = entry.Value;
            _rowHeights.Clear();
            foreach (var entry in heights)
                _rowHeights[entry.Key] = entry.Value;
            throw;
        }

        CancelLoads();
        _selection?.ResetSource();
        RaisePropertyChanged(nameof(Items));
    }

    private sealed class SourceRows(DrawingTreeDataGridSource owner) : DrawingTreeDataGridRows
    {
        public override int Count => owner.IsHierarchical ? owner._tree.Count : owner._flatOrder?.Length ?? owner._roots.Count;

        public override IDrawingTreeDataGridRowModel this[int index]
        {
            get
            {
                if (index < 0 || index >= Count)
                    throw new ArgumentOutOfRangeException(nameof(index));
                if (owner.IsHierarchical)
                    return owner._tree[index];
                var source = owner._flatOrder?[index] ?? index;
                return owner.CreateRowModel(owner._roots[source], new(source), 0, false, false);
            }
        }
    }

    private static IEnumerable<object?> Enumerate(IList list)
    {
        for (var i = 0; i < list.Count; i++)
            yield return list[i];
    }

    private static IList Index(IEnumerable values)
    {
        if (values is IList list)
            return list;
        var result = new List<object?>();
        foreach (var value in values)
        {
            if (result.Count == 1_000_000)
                throw new InvalidOperationException("The enumerable source exceeds the node budget; provide an indexed source.");
            result.Add(value);
        }

        return result;
    }

    internal DrawingTreeDataGridHierarchicalExpanderColumn? Expander => Columns.OfType<DrawingTreeDataGridHierarchicalExpanderColumn>().SingleOrDefault();

    internal bool TryModel(DrawingTreeDataGridIndexPath path, out object? model)
    {
        model = null;
        if (path.Count == 0 || _disposed)
            return false;
        IList list = _roots;
        for (var level = 0; level < path.Count; level++)
        {
            if (path[level] >= list.Count)
                return false;
            model = list[path[level]];
            if (level + 1 < path.Count)
            {
                if (Children(path.Slice(0, level + 1), model)is not { } children)
                    return false;
                list = IndexChildren(children);
            }
        }

        return true;
    }

    internal IEnumerable? Children(DrawingTreeDataGridIndexPath path, object? model)
    {
        if (_loadedChildren.TryGetValue(path, out var loaded))
            return loaded;
        return Expander?.GetChildModels(model);
    }

    private IList IndexChildren(IEnumerable values) => values is IList list ? list : _childSnapshots.GetValue(values, key => new(Index((IEnumerable)key))).Items;
    public int ModelIndexToRowIndex(DrawingTreeDataGridIndexPath path)
    {
        if (_disposed || path.Count == 0)
            return -1;
        ObserveProjection();
        if (IsHierarchical)
            return _rowIndexes.TryGetValue(path, out var index) ? index : -1;
        if (path.Count != 1 || path[0] >= _roots.Count)
            return -1;
        return _flatReverse?[path[0]] ?? path[0];
    }

    public DrawingTreeDataGridIndexPath RowIndexToModelIndex(int index) => index >= 0 && index < Rows.Count ? Rows[index].ModelIndexPath : default;
    public virtual void ClearSort(DrawingTreeDataGridColumn column)
    {
        if (!ReferenceEquals(_sortColumn, column))
            return;
        var previous = _valueSortColumn;
        _valueSortColumn = null;
        try
        {
            ChangeQuery(_filter, null);
        }
        catch
        {
            _valueSortColumn = previous;
            throw;
        }

        _sortColumn = null;
        foreach (var item in Columns)
            item.SortDirection = null;
    }

    public virtual bool SortBy(DrawingTreeDataGridColumn column, ListSortDirection direction)
    {
        ThrowIfDisposed();
        if (column is null || !Columns.Contains(column) || direction is not (ListSortDirection.Ascending or ListSortDirection.Descending))
            return false;
        var custom = direction == ListSortDirection.Ascending ? column.CompareAscending : column.CompareDescending;
        if (custom is null && column.ValueBinding is null)
            return false;
        Comparison<object?> compare = custom ?? ((left, right) => Compare(column.Read(direction == ListSortDirection.Ascending ? left : right), column.Read(direction == ListSortDirection.Ascending ? right : left)));
        var previousColumn = _valueSortColumn;
        var previousDirection = _valueSortDirection;
        _valueSortColumn = custom is null ? column : null;
        _valueSortDirection = direction;
        try
        {
            ChangeQuery(_filter, compare);
        }
        catch
        {
            _valueSortColumn = previousColumn;
            _valueSortDirection = previousDirection;
            throw;
        }

        _sortColumn = column;
        foreach (var item in Columns)
            item.SortDirection = ReferenceEquals(item, column) ? direction : null;
        return true;
    }

    private static int Compare(object? left, object? right)
    {
        if (ReferenceEquals(left, right))
            return 0;
        if (left is null)
            return -1;
        if (right is null)
            return 1;
        return left is IComparable comparable ? comparable.CompareTo(right) : StringComparer.CurrentCulture.Compare(left.ToString(), right.ToString());
    }

    private protected void ChangeQuery(Func<object?, bool>? filter, Comparison<object?>? comparison)
    {
        var oldFilter = _filter;
        var oldComparison = _comparison;
        _filter = filter;
        _comparison = comparison;
        try
        {
            Refresh();
        }
        catch
        {
            _filter = oldFilter;
            _comparison = oldComparison;
            throw;
        }

        RaisePropertyChanged(nameof(IsFiltered));
        RaisePropertyChanged(nameof(IsSorted));
    }

    protected void SetComparison(Comparison<object?>? comparison)
    {
        var previous = _valueSortColumn;
        _valueSortColumn = null;
        try
        {
            ChangeQuery(_filter, comparison);
        }
        catch
        {
            _valueSortColumn = previous;
            throw;
        }

        _sortColumn = null;
        foreach (var column in Columns)
            column.SortDirection = null;
    }

    public void RefreshFilter() => Refresh();
    public void Refresh()
    {
        ThrowIfDisposed();
        _projectionDirty = false;
        if (_refreshing)
        {
            _pending = true;
            return;
        }

        _refreshing = true;
        try
        {
            var passes = 0;
            do
            {
                _pending = false;
                if (++passes > 8)
                    throw new InvalidOperationException("The source keeps changing during projection.");
                BuildAndPublish();
            }
            while (_pending && !_disposed);
        }
        finally
        {
            _refreshing = false;
        }
    }

    private void ColumnsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        _selection?.ColumnsChanging(e);
        if (IsHierarchical && Expander is { } expander)
        {
            _lockedExpander ??= expander;
            expander.InnerLocked = true;
        }

        foreach (var pair in _columnObservers)
            pair.Key.PropertyChanged -= pair.Value;
        _columnObservers.Clear();
        foreach (var column in Columns.Concat(Columns.OfType<DrawingTreeDataGridHierarchicalExpanderColumn>().Select(c => c.Inner!).Where(c => c is not null)))
        {
            if (_columnObservers.ContainsKey(column))
                continue;
            var weak = new WeakReference<DrawingTreeDataGridSource>(this);
            PropertyChangedEventHandler? callback = null;
            callback = (s, args) =>
            {
                if (!weak.TryGetTarget(out var owner))
                {
                    column.PropertyChanged -= callback;
                    return;
                }

                if (args.PropertyName is nameof(DrawingTreeDataGridColumn.ActualWidth))
                    return;
                if (args.PropertyName is "ChildrenBinding" or "HasChildrenBinding" or "IsExpandedBinding" or "Inner" or "Binding")
                {
                    if (args.PropertyName == "ChildrenBinding")
                    {
                        owner.CancelLoads();
                        owner._loadedChildren.Clear();
                        foreach (var heightPath in owner._rowHeights.Keys.Where(path => path.Count > 1).ToArray())
                            owner._rowHeights.Remove(heightPath);
                        foreach (var path in owner._expansion.Keys.Where(path => path.Count > 1).ToArray())
                            owner._expansion.Remove(path);
                        owner.PathsRemapped?.Invoke(path => path.Count > 1 ? null : path);
                    }
                    else if (args.PropertyName == "IsExpandedBinding")
                        owner._expansion.Clear();
                    if (owner._observed)
                        owner.Refresh();
                    else
                        owner._projectionDirty = true;
                }
                else
                    owner._viewChanged?.Invoke(owner, EventArgs.Empty);
            };
            column.PropertyChanged += callback;
            _columnObservers.Add(column, callback);
        }

        if (_observed)
            Refresh();
        else
            _projectionDirty = true;
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(GetType().Name);
    }

    public virtual void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _revision++;
        var cleanup = new TreeGridCleanup();
        cleanup.Run(CancelLoads);
        var observations = _observations.ToArray();
        _observations.Clear();
        foreach (var observer in observations)
            cleanup.Dispose(observer);
        var columns = _columnObservers.ToArray();
        _columnObservers.Clear();
        foreach (var pair in columns)
            cleanup.Run(() => pair.Key.PropertyChanged -= pair.Value);
        Columns.CollectionChanged -= ColumnsChanged;
        Columns.Validate = null;
        if (_lockedExpander is not null)
            _lockedExpander.InnerLocked = false;
        _lockedExpander = null;
        _tree.Clear();
        _rowIndexes.Clear();
        _rowHeights.Clear();
        _loadedChildren.Clear();
        _expansion.Clear();
        _roots = Array.Empty<object>();
        _original = null;
        _flatOrder = _flatReverse = null;
        cleanup.Run(() => _selection?.ResetSource());
        var handlers = _viewChanged;
        _viewChanged = null;
        StructureChanging = null;
        PathsRemapped = null;
        if (handlers is not null)
            foreach (EventHandler handler in handlers.GetInvocationList())
                cleanup.Run(() => handler(this, EventArgs.Empty));
        cleanup.ThrowIfAny();
    }
}

public abstract class DrawingTreeDataGridSource<TModel> : DrawingTreeDataGridSource
{
    internal override DrawingTreeDataGridSelectionModel CreateSelection(bool cell) => cell ? new DrawingTreeDataGridCellSelectionModel<TModel>(this) : new DrawingTreeDataGridRowSelectionModel<TModel>(this);
    private IEnumerable<TModel> _items = Array.Empty<TModel>();
    public override void Dispose()
    {
        try
        {
            base.Dispose();
        }
        finally
        {
            _items = Array.Empty<TModel>();
        }
    }

    public new IEnumerable<TModel> Items
    {
        get => _items;
        set
        {
            if (value is null)
                throw new ArgumentNullException(nameof(value));
            var old = _items;
            _items = value;
            try
            {
                SetItems(value);
            }
            catch
            {
                _items = old;
                throw;
            }
        }
    }

    protected void InitializeTyped(IEnumerable<TModel> items, bool hierarchical)
    {
        _items = items ?? throw new ArgumentNullException(nameof(items));
        Initialize(items, hierarchical);
        Selection = new DrawingTreeDataGridRowSelectionModel<TModel>(this);
    }

    public DrawingTreeDataGridRowSelectionModel<TModel>? RowSelection => Selection as DrawingTreeDataGridRowSelectionModel<TModel>;
    public DrawingTreeDataGridCellSelectionModel<TModel>? CellSelection => Selection as DrawingTreeDataGridCellSelectionModel<TModel>;
}

public sealed class DrawingFlatTreeDataGridSource<TModel> : DrawingTreeDataGridSource<TModel>
{
    public DrawingFlatTreeDataGridSource(IEnumerable<TModel> items) => InitializeTyped(items, false);
    public void Filter(Func<TModel, bool>? predicate) => ChangeQuery(predicate is null ? null : item => item is TModel model && predicate(model), _comparison);
}

public sealed class DrawingHierarchicalTreeDataGridSource<TModel> : DrawingTreeDataGridSource<TModel>
{
    public DrawingHierarchicalTreeDataGridSource(TModel item) : this(new[] { item })
    {
    }

    public DrawingHierarchicalTreeDataGridSource(IEnumerable<TModel> items) => InitializeTyped(items, true);
    public void Filter(Func<TModel, bool>? predicate) => ChangeQuery(predicate is null ? null : item => item is TModel model && predicate(model), _comparison);
    public void Sort(Comparison<TModel>? comparison) => SetComparison(comparison is null ? null : (left, right) => comparison((TModel)left!, (TModel)right!));
    public void ExpandCollapseRecursive(Func<TModel, bool> predicate) => base.ExpandCollapseRecursive(model => predicate((TModel)model!));
    public void ExpandCollapseRecursive(IDrawingTreeDataGridRowModel row, Func<TModel, bool> predicate) => base.ExpandCollapseRecursive(row, model => predicate((TModel)model!));
    public bool TryGetModelAt(DrawingTreeDataGridIndexPath path, out TModel? model)
    {
        var found = TryModel(path, out var item);
        var compatible = DrawingTreeDataGridSelectionModel.TryModelValue<TModel>(item, out var value);
        model = found && compatible ? value : default;
        return found && compatible;
    }
}
