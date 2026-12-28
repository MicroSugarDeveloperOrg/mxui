using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Borrowed tab data with separately owned header and content slots; never given a native handler.</summary>
public partial class DrawingTabItem : DrawingContentControl, IDrawingTabItem
{
    public static readonly BindableProperty<DrawingTabItem, object?> HeaderProperty =
        BindableProperty<DrawingTabItem, object?>.Create(nameof(Header), null,
            validateValue: static (c, value) => CanAcceptSlot(c, value, c.Header),
            propertyChanged: static (c, old, value) => c.ChangeHeader(old, value));
    public static readonly BindableProperty<DrawingTabItem, IDrawingDataTemplate?> HeaderTemplateProperty =
        BindableProperty<DrawingTabItem, IDrawingDataTemplate?>.Create(nameof(HeaderTemplate), null);
    /// <summary>Selected in its tab control (two-way). Selecting an item selects it in the owner; the owner keeps one selection.</summary>
    public static readonly BindableProperty<DrawingTabItem, bool> IsSelectedProperty =
        BindableProperty<DrawingTabItem, bool>.Create(nameof(IsSelected), false, defaultBindingMode: BindingMode.TwoWay,
            propertyChanged: static (item, _, value) => { if (value && !item._synchronizing && item._owner is { IsDisposed: false } owner && !ReferenceEquals(owner.SelectedItem, item)) owner.SelectedItem = item; });
    private static readonly BindablePropertyKey<DrawingTabItem, Dock> TabStripPlacementKey =
        BindableProperty<DrawingTabItem, Dock>.CreateReadOnly(nameof(TabStripPlacement), Dock.Top);
    /// <summary>The owner's tab strip placement (read-only).</summary>
    public static readonly BindableProperty<DrawingTabItem, Dock> TabStripPlacementProperty = TabStripPlacementKey.BindableProperty;
    public bool IsSelected { get => GetValue(IsSelectedProperty); set => SetValue(IsSelectedProperty, value); }
    public Dock TabStripPlacement => GetValue(TabStripPlacementProperty);
    private DrawingTabControl? _owner;
    private bool _synchronizing;
    internal void SynchronizeOwner(DrawingTabControl owner, bool selected)
    {
        _owner = owner; _synchronizing = true;
        try { IsSelected = selected; SetValue(TabStripPlacementKey, owner.TabStripPlacement); }
        finally { _synchronizing = false; }
    }
    public object? Header { get => GetValue(HeaderProperty); set => SetValue(HeaderProperty, value); }
    public IDrawingDataTemplate? HeaderTemplate { get => GetValue(HeaderTemplateProperty); set => SetValue(HeaderTemplateProperty, value); }
    private void ChangeHeader(object? old, object? value)
    {
        if (old is IDrawingElement before) { before.Disposed -= HeaderDisposed; LogicalOnlyChildren.Remove(before); }
        if (value is IDrawingElement after) { LogicalOnlyChildren.Add(after); after.Disposed += HeaderDisposed; }
    }
    private void HeaderDisposed(object? sender, EventArgs e) { if (ReferenceEquals(Header, sender)) Header = null; }
    protected override void OnDispose() { if (Header is IDrawingElement header) header.Disposed -= HeaderDisposed; base.OnDispose(); }
}
