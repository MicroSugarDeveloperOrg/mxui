namespace MicroSugar.Mxui.StatusNotifier;

/// <summary>将内部菜单节点转换为 com.canonical.dbusmenu 属性约定。</summary>
internal static class DbusMenuSerializer
{
    internal static IDictionary<string, object> GetProperties(DbusMenuNode node, IReadOnlyCollection<string>? requestedProperties = null)
    {
        var properties = new Dictionary<string, object>();
        if (node.IsSeparator)
        {
            properties["type"] = "separator";
            properties["visible"] = true;
            return Filter(properties, requestedProperties);
        }

        properties["label"] = node.Label ?? string.Empty;
        properties["enabled"] = node.IsEnabled;
        properties["visible"] = true;
        if (node.IsChecked)
        {
            properties["toggle-type"] = "checkmark";
            properties["toggle-state"] = 1;
        }
        if (node.Children.Count > 0)
            properties["children-display"] = "submenu";
        return Filter(properties, requestedProperties);
    }

    private static IDictionary<string, object> Filter(
        Dictionary<string, object> properties,
        IReadOnlyCollection<string>? requestedProperties)
    {
        // 空数组在协议中表示请求所有属性。
        if (requestedProperties is null || requestedProperties.Count == 0) return properties;
        foreach (var key in properties.Keys.ToArray())
            if (!requestedProperties.Contains(key)) properties.Remove(key);
        return properties;
    }
}
