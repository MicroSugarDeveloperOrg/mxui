namespace MicroSugar.Mxui.StatusNotifier;

/// <summary>菜单协议层的可变状态：布局版本和由节点 id 触发的命令。</summary>
internal sealed class DbusMenuState
{
    private readonly ITrayMenu _menu;
    private readonly Dictionary<ITrayMenuItemBase, int> _ids = new(ReferenceComparer<ITrayMenuItemBase>.Instance);
    private DbusMenuLayout _layout;
    private int _nextId;

    internal uint Revision { get; private set; } = 1;
    internal DbusMenuLayout Layout => _layout;

    internal DbusMenuState(ITrayMenu menu)
    {
        _menu = menu ?? throw new ArgumentNullException(nameof(menu));
        _layout = new DbusMenuLayout(menu, GetId);
    }

    /// <summary>在 Core 菜单项或集合变更后调用，供协议层发送 LayoutUpdated。</summary>
    internal DbusMenuRefresh Refresh()
    {
        var oldLayout = _layout;
        _layout = new DbusMenuLayout(_menu, GetId);
        RemoveDetachedIds();
        var layoutChanged = !HasSameStructure(oldLayout.Root, _layout.Root);
        var updates = layoutChanged
            ? Array.Empty<DbusMenuPropertyUpdate>()
            : GetPropertyUpdates(oldLayout.Root, _layout.Root);
        if (layoutChanged) Revision++;
        return new DbusMenuRefresh(Revision, layoutChanged, updates);
    }

    internal void Activate(int id)
    {
        if (!_layout.TryGetCommand(id, out var item) || item is null) return;
        if (item.IsEnabled && item.Command?.CanExecute(null) == true)
            item.Command.Execute(null);
    }

    internal bool TryGetNode(int id, out DbusMenuNode? node)
        => TryGetNode(Layout.Root, id, out node);

    internal bool Contains(int id) => TryGetNode(id, out _);

    private static bool TryGetNode(DbusMenuNode current, int id, out DbusMenuNode? node)
    {
        if (current.Id == id)
        {
            node = current;
            return true;
        }
        foreach (var child in current.Children)
            if (TryGetNode(child, id, out node)) return true;
        node = null;
        return false;
    }

    private int GetId(ITrayMenuItemBase item)
    {
        if (_ids.TryGetValue(item, out var id)) return id;
        id = ++_nextId;
        _ids.Add(item, id);
        return id;
    }

    private void RemoveDetachedIds()
    {
        var attached = new HashSet<ITrayMenuItemBase>(ReferenceComparer<ITrayMenuItemBase>.Instance);
        CollectItems(_menu.Items, attached);
        foreach (var item in _ids.Keys.Where(item => !attached.Contains(item)).ToArray())
            _ids.Remove(item);
    }

    private static void CollectItems(IList<ITrayMenuItemBase> items, ISet<ITrayMenuItemBase> attached)
    {
        foreach (var item in items)
        {
            attached.Add(item);
            if (item is ITrayMenuItem menuItem) CollectItems(menuItem.Items, attached);
        }
    }

    private static bool HasSameStructure(DbusMenuNode left, DbusMenuNode right)
    {
        if (left.Id != right.Id || left.Children.Count != right.Children.Count) return false;
        for (var index = 0; index < left.Children.Count; index++)
            if (!HasSameStructure(left.Children[index], right.Children[index])) return false;
        return true;
    }

    private static DbusMenuPropertyUpdate[] GetPropertyUpdates(DbusMenuNode oldRoot, DbusMenuNode newRoot)
    {
        var updates = new List<DbusMenuPropertyUpdate>();
        CollectPropertyUpdates(oldRoot, newRoot, updates);
        return updates.ToArray();
    }

    private static void CollectPropertyUpdates(DbusMenuNode oldNode, DbusMenuNode newNode, List<DbusMenuPropertyUpdate> updates)
    {
        var oldProperties = DbusMenuSerializer.GetProperties(oldNode);
        var newProperties = DbusMenuSerializer.GetProperties(newNode);
        var changed = new Dictionary<string, object>();
        foreach (var pair in newProperties)
            if (!oldProperties.TryGetValue(pair.Key, out var oldValue) || !Equals(oldValue, pair.Value))
                changed.Add(pair.Key, pair.Value);
        var removed = oldProperties.Keys.Where(key => !newProperties.ContainsKey(key)).ToArray();
        if (changed.Count > 0 || removed.Length > 0)
            updates.Add(new DbusMenuPropertyUpdate(newNode.Id, changed, removed));

        for (var index = 0; index < oldNode.Children.Count; index++)
            CollectPropertyUpdates(oldNode.Children[index], newNode.Children[index], updates);
    }
}

internal readonly record struct DbusMenuRefresh(
    uint Revision,
    bool LayoutChanged,
    DbusMenuPropertyUpdate[] PropertyUpdates)
{
    internal bool HasChanges => LayoutChanged || PropertyUpdates.Length > 0;
}

/// <summary>dbusmenu 的单项属性增量结构 <c>(ia{sv})</c>。</summary>
internal readonly record struct DbusMenuPropertyUpdate(
    int Id,
    IDictionary<string, object> UpdatedProperties,
    string[] RemovedProperties);

internal sealed class ReferenceComparer<T> : IEqualityComparer<T> where T : class
{
    internal static readonly ReferenceComparer<T> Instance = new();
    public bool Equals(T? x, T? y) => ReferenceEquals(x, y);
    public int GetHashCode(T obj) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
}
