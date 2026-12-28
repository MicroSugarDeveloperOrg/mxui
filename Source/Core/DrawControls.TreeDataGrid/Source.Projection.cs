using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.DrawControls;
public abstract partial class DrawingTreeDataGridSource
{
    private sealed class ReferenceComparer : IEqualityComparer<object>
    {
        public static readonly ReferenceComparer Instance = new();
        public new bool Equals(object? left, object? right) => ReferenceEquals(left, right);
        public int GetHashCode(object value) => RuntimeHelpers.GetHashCode(value);
    }

    private sealed class CollectionLease(INotifyCollectionChanged source, NotifyCollectionChangedEventHandler handler) : IDisposable
    {
        public void Dispose() => source.CollectionChanged -= handler;
    }

    [Flags]
    private enum ProjectionChange { None = 0, Refresh = 1, Expansion = 2, Children = 4 }

    private sealed class ProjectionProperties(string? sort, string? expansion, string? children, string? hint)
    {
        private static bool Matches(string? observed, string? changed) =>
            observed is not null && (string.IsNullOrEmpty(observed) || string.IsNullOrEmpty(changed) || changed == "Item[]" || changed == observed);

        public ProjectionChange ChangeFor(string? name)
        {
            var change = ProjectionChange.None;
            if (Matches(sort, name) || Matches(hint, name)) change |= ProjectionChange.Refresh;
            if (Matches(expansion, name)) change |= ProjectionChange.Expansion;
            if (Matches(children, name)) change |= ProjectionChange.Children;
            return change;
        }
    }

    private sealed class ProjectionPropertyObserver : IDisposable
    {
        private readonly WeakReference<DrawingTreeDataGridSource> _owner;
        private readonly DrawingTreeDataGridIndexPath _path;
        private readonly ProjectionProperties _properties;
        private readonly PropertyChangedEventHandler _handler;
        private INotifyPropertyChanged? _model;
        private ProjectionChange _pending;
        private bool _notifying;

        public ProjectionPropertyObserver(WeakReference<DrawingTreeDataGridSource> owner, INotifyPropertyChanged model,
            DrawingTreeDataGridIndexPath path, ProjectionProperties properties)
        {
            _owner = owner;
            _model = model;
            _path = path;
            _properties = properties;
            _handler = Changed;
            model.PropertyChanged += _handler;
        }

        private void Changed(object? sender, PropertyChangedEventArgs args)
        {
            if (_model is null) return;
            if (_owner.TryGetTarget(out var owner))
            {
                var change = _properties.ChangeFor(args.PropertyName);
                if (change == ProjectionChange.None) return;
                _pending |= change;
                if (_notifying) return;
                _notifying = true;
                try
                {
                    for (var pass = 0; _model is not null && _pending != ProjectionChange.None; pass++)
                    {
                        if (pass == 64)
                            throw new InvalidOperationException("The binding keeps changing during notification.");
                        change = _pending;
                        _pending = ProjectionChange.None;
                        owner.ProjectionBindingChanged(_path, change);
                    }
                }
                finally
                {
                    _pending = ProjectionChange.None;
                    _notifying = false;
                }
            }
            else
                Dispose();
        }

        public void Dispose()
        {
            if (_model is not { } model) return;
            _model = null;
            model.PropertyChanged -= _handler;
        }
    }

    private void BuildAndPublish()
    {
        var revision = _revision;
        var collections = new Dictionary<object, List<DrawingTreeDataGridIndexPath>>(ReferenceComparer.Instance);
        var bindings = new List<(object? Model, DrawingTreeDataGridIndexPath Path, DrawingTreeDataGridBinding Binding, ProjectionChange Kind)>();
        var directTargets = new List<(INotifyPropertyChanged Model, DrawingTreeDataGridIndexPath Path)>();
        var expander = IsHierarchical ? Expander : null;
        var sortBinding = _valueSortColumn?.ValueBinding;
        var expansionBinding = expander?.IsExpandedBinding;
        var childrenBinding = expander?.ChildrenBinding;
        var hasBinding = expander?.HasChildrenBinding;
        var directProperties = (sortBinding is not null || expansionBinding is not null || childrenBinding is not null || hasBinding is not null) &&
            IsDirect(sortBinding) && IsDirect(expansionBinding) && IsDirect(childrenBinding) && IsDirect(hasBinding)
            ? new ProjectionProperties(sortBinding?.DirectPropertyName, expansionBinding?.DirectPropertyName, childrenBinding?.DirectPropertyName, hasBinding?.DirectPropertyName)
            : null;

        static bool IsDirect(DrawingTreeDataGridBinding? binding) => binding is null || binding.DirectPropertyName is not null;
        void ObserveBindings(object? model, DrawingTreeDataGridIndexPath path)
        {
            if (directProperties is not null && model is INotifyPropertyChanged notifying)
            {
                directTargets.Add((notifying, path));
                return;
            }
            if (sortBinding is not null) bindings.Add((model, path, sortBinding, ProjectionChange.Refresh));
            if (expansionBinding is not null) bindings.Add((model, path, expansionBinding, ProjectionChange.Expansion));
            if (childrenBinding is not null) bindings.Add((model, path, childrenBinding, ProjectionChange.Children));
            if (hasBinding is not null) bindings.Add((model, path, hasBinding, ProjectionChange.Refresh));
        }
        void Watch(object collection, DrawingTreeDataGridIndexPath parent)
        {
            if (collection is not INotifyCollectionChanged)
                return;
            if (!collections.TryGetValue(collection, out var paths))
                collections.Add(collection, paths = new());
            if (!paths.Contains(parent))
                paths.Add(parent);
        }

        Watch(_original ?? _roots, default);
        var rootCapacity = IsHierarchical && _filter is null ? Math.Min(_roots.Count, 1_000_000) : 0;
        var proposedTree = new List<TreeGridRowModel>(rootCapacity);
        var proposedMap = new Dictionary<DrawingTreeDataGridIndexPath, int>(rootCapacity);
        int[]? flat = null;
        int[]? reverse = null;
        if (IsHierarchical)
        {
            var ancestors = new HashSet<object>(ReferenceComparer.Instance);
            void Walk(IList items, DrawingTreeDataGridIndexPath parent, int depth)
            {
                if (depth > 1024)
                    throw new InvalidOperationException("The hierarchy exceeds the depth budget.");
                var order = Ordered(items);
                var position = 0;
                foreach (var index in order)
                {
                    if (proposedTree.Count >= 1_000_000)
                        throw new InvalidOperationException("The expanded hierarchy exceeds the node budget.");
                    var model = items[index];
                    var path = parent.Append(index);
                    if (model is not null && ancestors.Contains(model))
                        throw new InvalidOperationException("A cycle was found in the row hierarchy.");
                    ObserveBindings(model, path);
                    var expanded = _expansion.TryGetValue(path, out var explicitValue) ? explicitValue : expander?.GetModelIsExpanded(model) == true;
                    IEnumerable? childSource = null;
                    var hasChildren = expander is not null && (expander.HasChildrenBinding?.Read(model)is bool hint ? hint : (childSource = Children(path, model))is { } children && IndexChildren(children).Count > 0);
                    if (!hasChildren && _loadedChildren.TryGetValue(path, out var loaded))
                        hasChildren = loaded.Count > 0;
                    // A supplied hint is authoritative: collapsed lazy nodes need not load children.
                    if (expanded || expander?.HasChildrenBinding is null)
                        childSource ??= Children(path, model);
                    if (childSource is not null)
                        Watch(childSource, path);
                    var row = CreateRowModel(model, path, depth, hasChildren, expanded, ++position, order.Length);
                    proposedMap.Add(path, proposedTree.Count);
                    proposedTree.Add(row);
                    if (!expanded || !hasChildren)
                        continue;
                    childSource ??= Children(path, model);
                    if (childSource is null)
                        continue;
                    Watch(childSource, path);
                    if (model is not null)
                        ancestors.Add(model);
                    Walk(IndexChildren(childSource), path, depth + 1);
                    if (model is not null)
                        ancestors.Remove(model);
                }
            }

            Walk(_roots, default, 0);
        }
        else if (_filter is not null || _comparison is not null)
        {
            flat = Ordered(_roots);
            reverse = Enumerable.Repeat(-1, _roots.Count).ToArray();
            for (var i = 0; i < flat.Length; i++)
                reverse[flat[i]] = i;
        }

        if (!IsHierarchical && sortBinding is not null)
            for (var index = 0; index < _roots.Count; index++)
                ObserveBindings(_roots[index], new(index));
        if (_pending || revision != _revision)
            return;
        var observations = new List<IDisposable>(collections.Count + directTargets.Count + bindings.Count);
        var weak = _weakSelf;
        try
        {
            foreach (var pair in collections)
            {
                var collection = (INotifyCollectionChanged)pair.Key;
                var paths = pair.Value.ToArray();
                NotifyCollectionChangedEventHandler? callback = null;
                callback = (sender, args) =>
                {
                    if (weak.TryGetTarget(out var owner))
                    {
                        owner._childSnapshots.Remove(collection);
                        owner.CollectionChanged(paths, args);
                    }
                    else
                        collection.CollectionChanged -= callback;
                };
                collection.CollectionChanged += callback;
                observations.Add(new CollectionLease(collection, callback));
            }

            if (directProperties is not null)
                foreach (var (model, path) in directTargets)
                    observations.Add(new ProjectionPropertyObserver(weak, model, path, directProperties));

            foreach (var binding in bindings)
            {
                observations.Add(binding.Binding.Observe(binding.Model, () =>
                {
                    if (weak.TryGetTarget(out var owner))
                        owner.ProjectionBindingChanged(binding.Path, binding.Kind);
                }));
            }
        }
        catch
        {
            foreach (var observation in observations)
                observation.Dispose();
            throw;
        }

        var retired = _observations;
        _observations = observations;
        _flatOrder = flat;
        _flatReverse = reverse;
        _tree = proposedTree;
        _rowIndexes = proposedMap;
        if (IsHierarchical && expander is not null)
        {
            _lockedExpander ??= expander;
            expander.InnerLocked = true;
        }

        _revision++;
        foreach (var observation in retired)
            observation.Dispose();
        _selection?.PruneInvalid();
        _rows.PublishReset();
        _viewChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ProjectionBindingChanged(DrawingTreeDataGridIndexPath parent, ProjectionChange change)
    {
        if (_disposed || _writingExpansion)
            return;
        if ((change & ProjectionChange.Expansion) != 0)
            _expansion.Remove(parent);
        if ((change & ProjectionChange.Children) != 0)
        {
            CancelBranchLoads(parent);
            foreach (var path in _loadedChildren.Keys.Where(path => path == parent || parent.IsAncestorOf(path)).ToArray())
                _loadedChildren.Remove(path);
            foreach (var path in _expansion.Keys.Where(path => parent.IsAncestorOf(path)).ToArray())
                _expansion.Remove(path);
            foreach (var path in _rowHeights.Keys.Where(path => parent.IsAncestorOf(path)).ToArray())
                _rowHeights.Remove(path);
            StructureChanging?.Invoke(new[] { parent }, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        }
        Refresh();
    }

    private int[] Ordered(IList items)
    {
        var count = items.Count;
        var result = new int[count];
        var included = 0;
        for (var i = 0; i < count; i++)
            if (_filter is null || _filter(items[i]))
                result[included++] = i;
        if (included != count)
            Array.Resize(ref result, included);
        if (_valueSortColumn is { } column)
        {
            var keys = new object? [items.Count];
            foreach (var index in result)
                keys[index] = column.Read(items[index]);
            var ascending = _valueSortDirection == ListSortDirection.Ascending;
            int CompareIndices(int left, int right)
            {
                var order = ascending ? Compare(keys[left], keys[right]) : Compare(keys[right], keys[left]);
                return order == 0 ? left.CompareTo(right) : order;
            }

            // An already sorted source only needs a linear check. Ties keep source order.
            for (var i = 1; i < result.Length; i++)
                if (CompareIndices(result[i - 1], result[i]) > 0)
                {
                    Array.Sort(result, CompareIndices);
                    break;
                }
        }
        else if (_comparison is { } comparison)
            Array.Sort(result, (left, right) =>
            {
                var order = comparison(items[left], items[right]);
                return order == 0 ? left.CompareTo(right) : order;
            });
        return result;
    }

    private static bool HasAny(IEnumerable? values)
    {
        if (values is null)
            return false;
        if (values is ICollection collection)
            return collection.Count > 0;
        var iterator = values.GetEnumerator();
        try
        {
            return iterator.MoveNext();
        }
        finally
        {
            (iterator as IDisposable)?.Dispose();
        }
    }

    private void CollectionChanged(IReadOnlyList<DrawingTreeDataGridIndexPath> parents, NotifyCollectionChangedEventArgs args)
    {
        if (_disposed)
            return;
        _revision++;
        CancelLoads();
        if (_movingRows)
        {
            _pending = true;
            return;
        }

        foreach (var parent in parents)
        {
            Remap(_expansion, parent, args);
            Remap(_loadedChildren, parent, args);
            Remap(_rowHeights, parent, args);
        }

        StructureChanging?.Invoke(parents, args);
        Refresh();
    }

    internal static DrawingTreeDataGridIndexPath? RemapPath(DrawingTreeDataGridIndexPath path, DrawingTreeDataGridIndexPath parent, NotifyCollectionChangedEventArgs args)
    {
        if (!parent.IsAncestorOf(path))
            return path;
        var index = path[parent.Count];
        var value = index;
        switch (args.Action)
        {
            case NotifyCollectionChangedAction.Add:
                if (args.NewStartingIndex < 0)
                    return null;
                if (index >= args.NewStartingIndex)
                    value += args.NewItems?.Count ?? 0;
                break;
            case NotifyCollectionChangedAction.Remove:
                if (args.OldStartingIndex < 0)
                    return null;
                var removed = args.OldItems?.Count ?? 0;
                if (index >= args.OldStartingIndex && index < args.OldStartingIndex + removed)
                    return null;
                if (index >= args.OldStartingIndex + removed)
                    value -= removed;
                break;
            case NotifyCollectionChangedAction.Replace:
                if (args.OldStartingIndex < 0)
                    return null;
                var oldCount = args.OldItems?.Count ?? 0;
                var newCount = args.NewItems?.Count ?? 0;
                if (index >= args.OldStartingIndex && index < args.OldStartingIndex + oldCount)
                    return null;
                if (index >= args.OldStartingIndex + oldCount)
                    value += newCount - oldCount;
                break;
            case NotifyCollectionChangedAction.Move:
                if (args.OldStartingIndex < 0 || args.NewStartingIndex < 0)
                    return null;
                var count = args.OldItems?.Count ?? 1;
                if (index >= args.OldStartingIndex && index < args.OldStartingIndex + count)
                    value = args.NewStartingIndex + index - args.OldStartingIndex;
                else
                {
                    if (index >= args.OldStartingIndex + count)
                        value -= count;
                    if (value >= args.NewStartingIndex)
                        value += count;
                }

                break;
            case NotifyCollectionChangedAction.Reset:
                return null;
        }

        if (value == index)
            return path;
        var parts = path.ToArray();
        parts[parent.Count] = value;
        return new(parts);
    }

    private static void Remap<T>(Dictionary<DrawingTreeDataGridIndexPath, T> values, DrawingTreeDataGridIndexPath parent, NotifyCollectionChangedEventArgs args)
    {
        var old = values.ToArray();
        values.Clear();
        foreach (var entry in old)
            if (RemapPath(entry.Key, parent, args)is { } path)
                values[path] = entry.Value;
    }
}
