namespace MicroSugar.Mxui.StatusNotifier;

/// <summary>从平台无关菜单创建 D-Bus Menu 的稳定快照。</summary>
internal sealed class DbusMenuLayout
{
    private readonly Dictionary<int, ITrayMenuItem> _commands = new();

    internal DbusMenuNode Root { get; }

    internal DbusMenuLayout(ITrayMenu menu, Func<ITrayMenuItemBase, int> getId)
    {
        Root = new DbusMenuNode(0, null, false, true, false, Array.Empty<DbusMenuNode>());
        Root = BuildRoot(menu, getId);
    }

    internal bool TryGetCommand(int id, out ITrayMenuItem? item)
        => _commands.TryGetValue(id, out item);

    private DbusMenuNode BuildRoot(ITrayMenu menu, Func<ITrayMenuItemBase, int> getId)
        => new(0, null, false, true, false, BuildChildren(menu.Items, getId));

    private IReadOnlyList<DbusMenuNode> BuildChildren(IList<ITrayMenuItemBase> items, Func<ITrayMenuItemBase, int> getId)
    {
        var nodes = new List<DbusMenuNode>(items.Count);
        foreach (var item in items)
        {
            var id = getId(item);
            if (item is ITrayMenuSeparator)
            {
                nodes.Add(new DbusMenuNode(id, null, true, false, false, Array.Empty<DbusMenuNode>()));
                continue;
            }
            if (item is not ITrayMenuItem menuItem) continue;

            _commands.Add(id, menuItem);
            nodes.Add(new DbusMenuNode(
                id,
                menuItem.Text,
                false,
                menuItem.IsEnabled && (menuItem.Command?.CanExecute(null) ?? true),
                menuItem.IsChecked,
                BuildChildren(menuItem.Items, getId)));
        }
        return nodes;
    }
}

internal sealed record DbusMenuNode(
    int Id,
    string? Label,
    bool IsSeparator,
    bool IsEnabled,
    bool IsChecked,
    IReadOnlyList<DbusMenuNode> Children);
