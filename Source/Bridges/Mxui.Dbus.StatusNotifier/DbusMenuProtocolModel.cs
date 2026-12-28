namespace MicroSugar.Mxui.StatusNotifier;

/// <summary>
/// dbusmenu 节点的 D-Bus 结构 <c>(ia{sv}av)</c>。
/// 子项是 Variant 数组，以便每个元素递归包裹同一结构。
/// </summary>
internal readonly record struct DbusMenuLayoutNode(
    int Id,
    IDictionary<string, object> Properties,
    object[] Children);

internal static class DbusMenuProtocolModel
{
    internal static DbusMenuLayoutNode CreateLayout(
        DbusMenuState state,
        int parentId,
        int recursionDepth,
        string[] propertyNames)
    {
        if (!state.TryGetNode(parentId, out var root) || root is null)
            root = state.Layout.Root;
        return Convert(root, recursionDepth, propertyNames);
    }

    internal static DbusMenuItemProperties[] GetGroupProperties(DbusMenuState state, int[] ids, string[] propertyNames)
    {
        var items = new List<DbusMenuItemProperties>(ids.Length);
        foreach (var id in ids)
        {
            if (state.TryGetNode(id, out var node) && node is not null)
                items.Add(new DbusMenuItemProperties(id, DbusMenuSerializer.GetProperties(node, propertyNames)));
        }
        return items.ToArray();
    }

    internal static object GetProperty(DbusMenuState state, int id, string propertyName)
    {
        if (!state.TryGetNode(id, out var node) || node is null)
            throw new KeyNotFoundException($"dbusmenu item {id} does not exist.");
        var properties = DbusMenuSerializer.GetProperties(node, new[] { propertyName });
        if (!properties.TryGetValue(propertyName, out var value))
            throw new KeyNotFoundException($"dbusmenu item {id} has no '{propertyName}' property.");
        return value;
    }

    private static DbusMenuLayoutNode Convert(DbusMenuNode node, int recursionDepth, string[] propertyNames)
    {
        // 负数表示完整递归；0 则只返回请求的根节点。
        var includeChildren = recursionDepth != 0;
        var nextDepth = recursionDepth < 0 ? -1 : recursionDepth - 1;
        var children = includeChildren
            ? node.Children.Select(child => (object)Convert(child, nextDepth, propertyNames)).ToArray()
            : Array.Empty<object>();
        return new DbusMenuLayoutNode(node.Id, DbusMenuSerializer.GetProperties(node, propertyNames), children);
    }
}

/// <summary>dbusmenu 的单项属性结构 <c>(ia{sv})</c>。</summary>
internal readonly record struct DbusMenuItemProperties(int Id, IDictionary<string, object> Properties);

/// <summary>dbusmenu 的已移除属性结构 <c>(ias)</c>。</summary>
internal readonly record struct DbusMenuRemovedProperties(int Id, string[] Properties);

/// <summary>dbusmenu 的批量事件结构 <c>(isvu)</c>。</summary>
internal readonly record struct DbusMenuEvent(int Id, string EventId, object Data, uint Timestamp);
