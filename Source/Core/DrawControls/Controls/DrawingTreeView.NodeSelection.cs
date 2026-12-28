namespace MicroSugar.Mxui.DrawControls;

// Explicit DrawingTreeViewItem nodes mirror the tree's selection in IsSelected (standard TreeViewItem.IsSelected).
public partial class DrawingTreeView
{
    private readonly List<DrawingTreeViewItem> _selectedNodes = new();

    private void PublishNodeSelection()
    {
        if (IsDisposed) return;
        var now = new List<DrawingTreeViewItem>();
        foreach (var row in _selectedRows) if (row.Item is DrawingTreeViewItem node && !now.Contains(node)) now.Add(node);
        if (SelectedItem is DrawingTreeViewItem primary && !now.Contains(primary)) now.Add(primary);
        foreach (var node in _selectedNodes.ToArray()) if (!now.Contains(node)) node.SetSelectedFromTree(false);
        foreach (var node in now) node.SetSelectedFromTree(true);
        _selectedNodes.Clear(); _selectedNodes.AddRange(now);
    }

    internal void SetNodeSelected(DrawingTreeViewItem node, bool selected)
    {
        if (IsDisposed) return;
        var visible = _rows.Any(row => ReferenceEquals(row.Item, node));
        var multiple = (SelectionMode & SelectionMode.Multiple) != 0;
        if (selected)
        {
            if (IsItemSelected(node) || ReferenceEquals(SelectedItem, node)) return;
            if (visible && multiple) SelectItem(node, toggle: true); else SelectedItem = node;
        }
        else if (visible && IsItemSelected(node)) SelectItem(node, toggle: true);
        else if (ReferenceEquals(SelectedItem, node)) SelectedItem = null;
        // A refused change (e.g. AlwaysSelected) restores the node's flag from the tree.
        PublishNodeSelection();
    }
}
