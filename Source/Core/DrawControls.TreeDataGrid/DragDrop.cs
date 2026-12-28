using System.Collections;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;
public abstract partial class DrawingTreeDataGridSource
{
    private bool _movingRows;
    internal event Action<Func<DrawingTreeDataGridIndexPath, DrawingTreeDataGridIndexPath?>>? PathsRemapped;
    private sealed class MoveToken(object? model)
    {
        internal object? Model { get; } = model;
    }

    internal bool MoveRows(IReadOnlyList<DrawingTreeDataGridIndexPath> paths, DrawingTreeDataGridIndexPath target, DrawingTreeDataGridRowDropPosition position)
    {
        ThrowIfDisposed();
        if (IsSorted || IsFiltered || paths.Count == 0 || position == DrawingTreeDataGridRowDropPosition.None || !TryModel(target, out _))
            return false;
        var distinct = paths.Distinct().OrderBy(path => path).ToArray();
        if (distinct.Any(path => path == target || path.IsAncestorOf(target)))
            return false;
        var moving = distinct.Where(path => !distinct.Any(other => other != path && other.IsAncestorOf(path))).ToArray();
        IList? ListAt(DrawingTreeDataGridIndexPath path) => path.Count == 0 ? _roots : TryModel(path, out var model) && Children(path, model)is IList children ? children : null;
        var parent = position == DrawingTreeDataGridRowDropPosition.Inside ? target : target.Slice(0, target.Count - 1);
        var destination = ListAt(parent);
        if (destination is null || destination.IsReadOnly || destination.IsFixedSize)
            return false;
        var index = position == DrawingTreeDataGridRowDropPosition.Inside ? destination.Count : target[target.Count - 1] + (position == DrawingTreeDataGridRowDropPosition.After ? 1 : 0);
        var plans = new List<(DrawingTreeDataGridIndexPath Path, IList List, int Index, object? Model)>();
        foreach (var path in moving)
        {
            var list = ListAt(path.Slice(0, path.Count - 1));
            if (list is null || list.IsReadOnly || list.IsFixedSize || path[path.Count - 1] >= list.Count)
                return false;
            var model = list[path[path.Count - 1]];
            for (var level = 1; level <= parent.Count; level++)
                if (TryModel(parent.Slice(0, level), out var ancestor) && ReferenceEquals(ancestor, model))
                    return false;
            plans.Add((path, list, path[path.Count - 1], model));
        }

        var snapshots = plans.Select(plan => plan.List).Concat(new[] { destination }).Distinct(ReferenceComparerForLists.Instance).ToDictionary(list => list, list => list.Cast<object?>().ToArray(), ReferenceComparerForLists.Instance);
        var originalTokens = snapshots.ToDictionary(pair => pair.Key, pair => pair.Value.Select(value => new MoveToken(value)).ToArray(), ReferenceComparerForLists.Instance);
        var tokens = originalTokens.ToDictionary(pair => pair.Key, pair => pair.Value.ToList(), ReferenceComparerForLists.Instance);
        var selectedTokens = plans.Select(plan => originalTokens[plan.List][plan.Index]).ToArray();
        var rootBefore = _roots;
        var expansion = _expansion.ToArray();
        var loaded = _loadedChildren.ToArray();
        var oldLoaded = loaded.ToDictionary(pair => pair.Key, pair => pair.Value);
        var heights = _rowHeights.ToArray();
        var chains = new Dictionary<DrawingTreeDataGridIndexPath, (IList List, int Index)[]>();
        (IList List, int Index)[] Chain(DrawingTreeDataGridIndexPath path)
        {
            if (chains.TryGetValue(path, out var existing))
                return existing;
            var chain = new (IList, int)[path.Count];
            IList list = rootBefore;
            for (var level = 0; level < path.Count; level++)
            {
                var original = snapshots.TryGetValue(list, out var snapshot) ? (IList)snapshot : list;
                if (path[level] >= original.Count)
                    throw new ArgumentOutOfRangeException(nameof(path));
                chain[level] = (list, path[level]);
                if (level + 1 < path.Count)
                {
                    var parentPath = path.Slice(0, level + 1);
                    var children = oldLoaded.TryGetValue(parentPath, out var cached) ? cached : Expander?.GetChildModels(original[path[level]]);
                    list = IndexChildren(children ?? Array.Empty<object>());
                }
            }

            chains.Add(path, chain);
            return chain;
        }

        Chain(parent);
        foreach (var plan in plans)
            Chain(plan.Path);
        foreach (var pair in expansion)
            Chain(pair.Key);
        foreach (var pair in loaded)
            Chain(pair.Key);
        if (Selection is IDrawingTreeDataGridRowSelection rowSelection)
            foreach (var path in rowSelection.SelectedIndexes)
                Chain(path);
        if (Selection is IDrawingTreeDataGridCellSelection cellSelection)
            foreach (var cell in cellSelection.SelectedIndexes)
                Chain(cell.RowIndex);
        DrawingTreeDataGridIndexPath? Map(DrawingTreeDataGridIndexPath path)
        {
            if (path.Count == 0)
                return path;
            if (!chains.TryGetValue(path, out var chain))
            {
                try
                {
                    chain = Chain(path);
                }
                catch (ArgumentOutOfRangeException)
                {
                    return null;
                }
            }

            var start = 0;
            var result = new List<int>();
            for (var m = 0; m < plans.Count; m++)
                if (plans[m].Path == path || plans[m].Path.IsAncestorOf(path))
                {
                    if (Map(parent)is not { } mappedParent)
                        return null;
                    result.AddRange(mappedParent);
                    var newIndex = tokens[destination].IndexOf(selectedTokens[m]);
                    if (newIndex < 0)
                        return null;
                    result.Add(newIndex);
                    start = plans[m].Path.Count;
                    break;
                }

            for (var level = start; level < chain.Length; level++)
            {
                var(list, oldIndex) = chain[level];
                var mapped = originalTokens.TryGetValue(list, out var original) ? tokens[list].IndexOf(original[oldIndex]) : oldIndex;
                if (mapped < 0)
                    return null;
                result.Add(mapped);
            }

            return new DrawingTreeDataGridIndexPath(result);
        }

        var wasRefreshing = _refreshing;
        _refreshing = true;
        _movingRows = true;
        var committed = false;
        try
        {
            var before = index;
            foreach (var plan in plans)
                if (ReferenceEquals(plan.List, destination) && plan.Index < before)
                    index--;
            foreach (var group in plans.GroupBy(plan => plan.List, ReferenceComparerForLists.Instance))
                foreach (var plan in group.OrderByDescending(plan => plan.Index))
                {
                    plan.List.RemoveAt(plan.Index);
                    tokens[plan.List].RemoveAt(plan.Index);
                }

            for (var m = 0; m < plans.Count; m++)
            {
                destination.Insert(index, plans[m].Model);
                tokens[destination].Insert(index++, selectedTokens[m]);
            }

            if (_disposed || !ReferenceEquals(rootBefore, _roots))
                throw new OperationCanceledException("The source changed during row movement.");
            _expansion.Clear();
            foreach (var pair in expansion)
                if (Map(pair.Key)is { } path)
                    _expansion[path] = pair.Value;
            _loadedChildren.Clear();
            foreach (var pair in loaded)
                if (Map(pair.Key)is { } path)
                    _loadedChildren[path] = pair.Value;
            _rowHeights.Clear();
            foreach (var pair in heights)
                if (Map(pair.Key)is { } path)
                    _rowHeights[path] = pair.Value;
            committed = true;
            PathsRemapped?.Invoke(Map);
            return true;
        }
        catch (Exception mutation)
        {
            if (committed)
                throw;
            var errors = new List<Exception>
            {
                mutation
            };
            foreach (var snapshot in snapshots)
                try
                {
                    snapshot.Key.Clear();
                    foreach (var model in snapshot.Value)
                        snapshot.Key.Add(model);
                }
                catch (Exception rollback)
                {
                    errors.Add(rollback);
                }

            if (errors.Count > 1)
                throw new AggregateException("Row movement and rollback failed.", errors);
            return false;
        }
        finally
        {
            _movingRows = false;
            _refreshing = wasRefreshing;
            if (!wasRefreshing && !_disposed)
                Refresh();
        }
    }

    private sealed class ReferenceComparerForLists : IEqualityComparer<IList>
    {
        public static readonly ReferenceComparerForLists Instance = new();
        public bool Equals(IList? a, IList? b) => ReferenceEquals(a, b);
        public int GetHashCode(IList value) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value);
    }
}

public partial class DrawingTreeDataGrid
{
    public bool MoveRows(IReadOnlyList<DrawingTreeDataGridIndexPath> paths, DrawingTreeDataGridIndexPath target, DrawingTreeDataGridRowDropPosition position)
    {
        if (paths is null)
            throw new ArgumentNullException(nameof(paths));
        EnsureSource();
        return IsInputEnabled && CommitEdit() && _active?.MoveRows(paths, target, position) == true;
    }

    private IReadOnlyList<DrawingTreeDataGridIndexPath>? _dragPaths;
    private DrawingTreeDataGridSource? _dragSource;
    private object? _dragData;
    private long _dragVersion;
    private DragEffect _dragEffect;
    internal bool CanStartRowDrag => IsInputEnabled && (EffectiveDragRows || RowDragStarted is not null);

    internal bool StartRowDrag(DrawingTreeDataGridIndexPath path)
    {
        if (!IsInputEnabled || !CanStartRowDrag || !CommitEdit() || _active is not { } source)
            return false;
        var paths = Selection is IDrawingTreeDataGridRowSelection { Count: > 0 } selection && selection.IsSelected(path) ? selection.SelectedIndexes : new[]
        {
            path
        };
        var args = new DrawingTreeDataGridRowDragStartedEventArgs(paths.ToArray(), paths.Select(path => source.TryModel(path, out var model) ? model : null));
        RowDragStarted?.Invoke(this, args);
        if (args.Cancel || args.AllowedEffects == DragEffect.None || !ReferenceEquals(source, _active))
            return false;
        _dragAnchor = path;
        _dragPaths = args.ModelIndexes;
        _dragSource = source;
        _dragVersion = source.Version;
        _dragData = args.Data;
        _dragEffect = args.AllowedEffects;
        return true;
    }

    internal void CancelRowDrag()
    {
        StopDragAutoScroll();
        _dragPaths = null;
        _dragSource = null;
        _dragData = null;
    }

    internal bool UpdateRowDrag(Point point, bool drop)
    {
        if (_dragPaths is null || _active is null || !ReferenceEquals(_active, _dragSource) || _active.Version != _dragVersion || RowsPresenter is null)
        {
            CancelRowDrag();
            return false;
        }

        if (!drop)
            UpdateDragAutoScroll(point);
        var candidate = RowsPresenter.GetRealizedElements().OfType<DrawingTreeDataGridRow>().FirstOrDefault(row => DrawingVisualGeometry.GetBounds(this, row)is { } bounds && bounds.Contains(point.X, point.Y));
        if (candidate?.RowModel is not { } model)
            return false;
        if (DrawingVisualGeometry.GetBounds(this, candidate)is not { } rowBounds)
            return false;
        var ratio = (point.Y - rowBounds.Y) / Math.Max(1, rowBounds.Height);
        var position = ratio < 0.25 ? DrawingTreeDataGridRowDropPosition.Before : ratio > 0.75 ? DrawingTreeDataGridRowDropPosition.After : DrawingTreeDataGridRowDropPosition.Inside;
        if (!_active.IsHierarchical && position == DrawingTreeDataGridRowDropPosition.Inside)
            position = DrawingTreeDataGridRowDropPosition.After;
        var source = _active;
        var paths = _dragPaths;
        var version = source.Version;
        var args = new DrawingTreeDataGridRowDragEventArgs(paths, candidate, new DragEventArgs(new DragData { Payload = _dragData ?? paths }, point.X - rowBounds.X, point.Y - rowBounds.Y) { Effect = _dragEffect }, position)
        {
            Data = _dragData
        };
        RowDragOver?.Invoke(this, args);
        if (!drop)
        {
            return !args.Cancel;
        }

        try
        {
            if (args.Cancel)
                return false;
            RowDrop?.Invoke(this, args);
            return !args.Cancel && (args.Handled || ReferenceEquals(_active, source) && source.Version == version && args.Inner.Effect == DragEffect.Move && EffectiveDragRows && source.MoveRows(paths, model.ModelIndexPath, args.Position));
        }
        finally
        {
            CancelRowDrag();
        }
    }
}
