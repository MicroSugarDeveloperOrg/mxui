using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Explicit, borrowed hierarchical node. Expanded state and header survive row virtualization.</summary>
[MicroSugar.Mxui.Markup.ContentProperty(nameof(Items))]
public class DrawingTreeViewItem : DrawingExpander, IDrawingTreeViewItem
{
    /// <summary>Whether the owning tree selects this node (standard TreeViewItem.IsSelected, two-way). Setting it
    /// selects or deselects the node in its tree.</summary>
    public static readonly BindableProperty<DrawingTreeViewItem, bool> IsSelectedProperty =
        BindableProperty<DrawingTreeViewItem, bool>.Create(nameof(IsSelected), false, defaultBindingMode: BindingMode.TwoWay,
            propertyChanged: static (item, _, value) => item.RequestSelection(value));
    private static readonly BindablePropertyKey<DrawingTreeViewItem, int> LevelKey =
        BindableProperty<DrawingTreeViewItem, int>.CreateReadOnly(nameof(Level), 0);
    /// <summary>Nesting depth: 0 for a root node, its parent's level + 1 otherwise.</summary>
    public static readonly BindableProperty<DrawingTreeViewItem, int> LevelProperty = LevelKey.BindableProperty;
    public bool IsSelected { get => GetValue(IsSelectedProperty); set => SetValue(IsSelectedProperty, value); }
    public int Level => GetValue(LevelProperty);
    public DrawingTreeViewItemCollection Items { get; }
    IDrawingElementCollection IDrawingTreeViewItem.Items => Items;
    public DrawingTreeViewItem() => Items = new(this);
    protected override void OnDispose() { Items.Clear(); base.OnDispose(); }

    private bool _publishing;
    internal void SetSelectedFromTree(bool selected)
    {
        if (IsSelected == selected) return;
        _publishing = true;
        try { IsSelected = selected; } finally { _publishing = false; }
    }
    private void RequestSelection(bool selected)
    {
        if (_publishing || IsDisposed) return;
        for (var node = LogicalParent; node is not null; node = node.LogicalParent)
            if (node is DrawingTreeView tree) { tree.SetNodeSelected(this, selected); return; }
    }
    internal void UpdateLevel()
    {
        var level = LogicalParent is DrawingTreeViewItem parent ? parent.Level + 1 : 0;
        if (level == Level) return;
        SetValue(LevelKey, level);
        foreach (var child in Items) if (child is DrawingTreeViewItem node) node.UpdateLevel();
    }
}
