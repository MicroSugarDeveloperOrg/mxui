namespace MicroSugar.Mxui.DrawControls;

internal sealed partial class DrawingDataGridView
{
    private Predicate<object?>? _filter;
    private DrawingDataGridGroupDescription[] _groupDescriptions = Array.Empty<DrawingDataGridGroupDescription>();
    public IReadOnlyList<DrawingDataGridGroup> Groups { get; private set; } = Array.Empty<DrawingDataGridGroup>();
    public void Configure(Predicate<object?>? filter, DrawingDataGridGroupDescription[] groups, Action accepted)
    {
        var previousFilter = _filter; var previousGroups = _groupDescriptions;
        _filter = filter; _groupDescriptions = groups;
        int[]? order; object?[][]? keys; IReadOnlyList<DrawingDataGridGroup> roots;
        try { (order, keys, roots) = BuildProjection(_sort); }
        catch { _filter = previousFilter; _groupDescriptions = previousGroups; throw; }
        _keys = keys; Groups = roots;
        UpdateObservers();
        if (order is null) _order = _reverse = null; else PublishOrder(order);
        accepted(); CollectionChanged?.Invoke(this, new(System.Collections.Specialized.NotifyCollectionChangedAction.Reset));
    }
    private (int[] Order, IReadOnlyList<DrawingDataGridGroup> Groups) GroupOrder(int[] order)
    {
        if (_groupDescriptions.Length == 0) return (order, Array.Empty<DrawingDataGridGroup>());
        var flat = new List<int>(order.Length); var nullKey = new object();
        IReadOnlyList<DrawingDataGridGroup> Build(IEnumerable<int> indices, int level, IReadOnlyList<DrawingDataGridGroup> oldGroups, DrawingDataGridGroup? parent)
        {
            var description = _groupDescriptions[level]; var buckets = new Dictionary<object, List<int>>(); var bucketOrder = new List<object>();
            var previousGroups = new Dictionary<object, DrawingDataGridGroup>();
            foreach (var group in oldGroups) previousGroups[group.Key ?? nullKey] = group;
            foreach (var source in indices)
            {
                var key = description.Binding.Read(_items[source]) ?? nullKey;
                if (!buckets.TryGetValue(key, out var bucket)) { buckets.Add(key, bucket = new()); bucketOrder.Add(key); }
                bucket.Add(source);
            }
            var result = new List<DrawingDataGridGroup>(buckets.Count);
            foreach (var key in bucketOrder)
            {
                var value = ReferenceEquals(key, nullKey) ? null : key;
                previousGroups.TryGetValue(key, out var previous);
                if (previous?.Header != description.Header) previous = null;
                var group = new DrawingDataGridGroup(value, description.Header, level) { Parent = parent, StartRowIndex = flat.Count, IsExpanded = previous?.IsExpanded ?? true };
                var bucket = buckets[key];
                if (level + 1 < _groupDescriptions.Length) group.Children = Build(bucket, level + 1, previous?.Children ?? Array.Empty<DrawingDataGridGroup>(), group);
                else flat.AddRange(bucket);
                group.RowCount = flat.Count - group.StartRowIndex; result.Add(group);
            }
            return result.AsReadOnly();
        }
        var roots = Build(order, 0, Groups, null); return (flat.ToArray(), roots);
    }
}
