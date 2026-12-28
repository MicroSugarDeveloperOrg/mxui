using System.ComponentModel;
namespace MicroSugar.Mxui.DrawControls;
internal sealed class DrawingMenuPresentationContext : IDrawingMenuPresentationContext, IDisposable
{
    private DrawingMenuItemCollection? _source;
    private readonly DrawingMenu? _owner;
    private readonly Orientation _orientation;
    private readonly List<DrawingMenuItem> _observed = new();
    private bool _refreshing;
    public bool IsActive => _source is not null && _owner?.IsDisposed != true;
    public IReadOnlyList<IDrawingElement> Items { get; private set; } = Array.Empty<IDrawingElement>();
    public Orientation Orientation => _owner is null ? _orientation : _owner.Mode == DrawingMenuMode.Horizontal ? Orientation.Horizontal : Orientation.Vertical;
    public event EventHandler? Changed;
    internal DrawingMenuPresentationContext(DrawingMenuItemCollection source, Orientation orientation, DrawingMenu? owner = null)
    {
        _source = source; _orientation = orientation; _owner = owner;
        source.ContentsChanged += ChangedSource;
        if (owner is not null) owner.PropertyChanged += OwnerChanged;
        try { Refresh(); } catch { Dispose(); throw; }
    }
    private void OwnerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DrawingMenu.SelectedKey) or nameof(DrawingMenu.IsNavigationEnabled))
        {
            if (_owner is null || _refreshing) return;
            using var update = DrawingUpdates.Begin(_owner); using var styles = DrawingStyles.BeginUpdate();
            Select(_owner.Items);
            bool Select(DrawingMenuItemCollection nodes)
            {
                var any = false;
                foreach (var item in nodes.OfType<DrawingMenuItem>().Where(item => !item.IsDisposed))
                {
                    var descendant = Select(item.Items);
                    var selected = !item.IsGroupHeader && _owner?.IsNavigationEnabled == true && _owner.SelectedKey is not null && Equals(_owner.SelectedKey, item.Key ?? item);
                    item.SetNavigationState(selected, descendant, _owner!.Mode); any |= selected || descendant;
                }
                return any;
            }
        }
        else if (e.PropertyName is nameof(DrawingMenu.Mode) or nameof(DrawingMenu.IsInlineCollapsed)) ChangedSource(sender, EventArgs.Empty);
    }
    private void ItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DrawingMenuItem.IsVisible) && sender is DrawingMenuItem item &&
            _owner is { Mode: DrawingMenuMode.Inline } owner && !VisibilityChangesItems(item, owner)) return;

        if (e.PropertyName is nameof(DrawingMenuItem.IsExpanded) or nameof(DrawingMenuItem.Key) or
            nameof(DrawingMenuItem.IsVisible) or nameof(DrawingMenuItem.IsGroupHeader))
            ChangedSource(sender, EventArgs.Empty);
    }

    private static bool VisibilityChangesItems(DrawingMenuItem item, DrawingMenu owner)
    {
        // An invisible row takes no space and can retain its presenter position.
        // Changing visibility inside a shown branch only changes membership when
        // it reveals or suppresses visible children.
        for (var parent = item.LogicalParent; parent is DrawingMenuItem ancestor; parent = ancestor.LogicalParent)
            if (!ancestor.IsVisible || !PresentsChildren(ancestor, owner)) return true;

        return PresentsChildren(item, owner) && item.Items.Any(static child => !child.IsDisposed && child.IsVisible);
    }

    private static bool PresentsChildren(DrawingMenuItem item, DrawingMenu? owner)
        => item.IsGroupHeader || owner?.UsesInlineChildren == true && item.IsExpanded;
    private void Unobserve()
    { foreach (var item in _observed) { item.PropertyChanged -= ItemChanged; item.Items.ContentsChanged -= ChangedSource; } _observed.Clear(); }
    private void Refresh()
    {
        var source = _source; if (source is null || _refreshing) return;
        _refreshing = true;
        try
        {
            Unobserve(); var visible = new List<IDrawingElement>();
            Visit(source, true); Items = visible.AsReadOnly();
            bool Visit(DrawingMenuItemCollection nodes, bool shown)
            {
                var any = false;
                foreach (var node in nodes.ToArray())
                {
                    if (node.IsDisposed) continue;
                    // Hidden rows already contribute no layout, paint or input.
                    // Keep their visual lease while filtering a whole branch;
                    // removing them would unload/reapply unchanged templates
                    // after the disclosure animation on every search keystroke.
                    if ((shown || !node.IsVisible) && !(node is DrawingMenuItem { IsGroupHeader: true } && _owner is { Mode: DrawingMenuMode.Inline, IsInlineCollapsed: true })) visible.Add(node);
                    if (node is not DrawingMenuItem item) continue;
                    _observed.Add(item); item.PropertyChanged += ItemChanged; item.Items.ContentsChanged += ChangedSource;
                    item.RefreshMenuState();
                    var descendants = Visit(item.Items, shown && item.IsVisible && PresentsChildren(item, _owner));
                    var selected = !item.IsGroupHeader && _owner?.IsNavigationEnabled == true && _owner.SelectedKey is not null && Equals(_owner.SelectedKey, item.Key ?? item);
                    if (_owner is not null) item.SetNavigationState(selected, descendants, _owner.Mode); any |= selected || descendants;
                }
                return any;
            }
        }
        finally { _refreshing = false; }
    }
    private void ChangedSource(object? sender, EventArgs args)
    {
        if (_refreshing || !IsActive) return;
        if (DrawingStyleUpdateBatch.Defer(this, PublishChanges)) return;
        PublishChanges();
    }
    private void PublishChanges()
    {
        if (!IsActive) return;
        using var update = _owner is null ? null : DrawingUpdates.Begin(_owner); using var styles = DrawingStyles.BeginUpdate();
        Refresh(); if (IsActive) Changed?.Invoke(this, EventArgs.Empty);
    }
    public void Dispose()
    {
        var source = _source; _source = null; Unobserve();
        if (_owner is not null) _owner.PropertyChanged -= OwnerChanged;
        Items = Array.Empty<IDrawingElement>(); Changed = null;
        if (source is not null) source.ContentsChanged -= ChangedSource;
    }
}
