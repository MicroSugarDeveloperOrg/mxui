namespace MicroSugar.Mxui.DrawControls;

/// <summary>Default viewport; replaceable without subclassing this implementation.</summary>
public class DrawingListBoxPresenter : DrawingScrollViewer, IDrawingListBoxPresenter, IDrawingItemsViewport
{
    // Keep the list default below template, attached owner and local settings.
    static DrawingListBoxPresenter() =>
        HorizontalScrollBarVisibilityProperty.OverrideMetadata<DrawingListBoxPresenter, ScrollBarVisibility>(ScrollBarVisibility.Auto);

    private long _presentationRevision;
    public DrawingListBoxPresenter() => Invalidated += (_, _) => _presentationRevision++;
    public long PresentationRevision => _presentationRevision;
    public bool TryHitItem(Point position, out DrawingItemsViewportHit hit) =>
        DrawingItemsViewportHitTesting.TryHit(this, Items, position, PresentationRevision, out hit);
    private IDrawingListBoxPresentationContext? _context;
    private DrawingListBoxItems? _rows;
    public IDisposable Attach(IDrawingListBoxPresentationContext context)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (IsDisposed || !context.IsActive) throw new ObjectDisposedException(nameof(DrawingListBoxPresenter));
        if (_context is not null) throw new InvalidOperationException("Presenter is already attached.");
        _context = context;
        var lease = new Attachment(this, context);
        try
        {
            var items = new DrawingListBoxItems(context) { ContainerRecycleLimit = 32 };
            _rows = items;
            context.OwnGeneratedElement(items);
            ItemExtent = context.ItemExtent;
            items.Synchronize(); Items = items; SynchronizeContainers();
            return lease;
        }
        catch (Exception error)
        {
            var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => throw error);
            cleanup.Run(lease.Dispose); cleanup.ThrowIfAny(); throw;
        }
    }
    private sealed class Attachment(DrawingListBoxPresenter presenter, IDrawingListBoxPresentationContext context) : IDisposable
    {
        private DrawingListBoxPresenter? _presenter = presenter;
        public void Dispose()
        {
            var current = _presenter; _presenter = null;
            if (current is null || !ReferenceEquals(current._context, context)) return;
            current._context = null;
            var rows = current._rows; current._rows = null;
            var cleanup = new DrawingNotificationBatch();
            if (!current.IsDisposed) cleanup.Run(() => current.Items = null);
            cleanup.Dispose(rows); cleanup.ThrowIfAny();
        }
    }
    public void Synchronize()
    {
        if (IsDisposed || _context is not { IsActive: true } context || Items is not DrawingListBoxItems items) return;
        ItemExtent = context.ItemExtent; items.Synchronize();
    }
    public void SynchronizeContainers() { if (!IsDisposed && Items is DrawingListBoxItems items) items.SynchronizeSelection(); }
    public void RefreshItems() { if (!IsDisposed && _context is { IsActive: true }) { Items?.RefreshItems(); RefreshViewport(); } }
    public void ScrollIntoView(int index)
    {
        if (IsDisposed || _context is not { IsActive: true } || Items is not { } items) return;
        var bounds = items.GetItemBounds(index);
        if (items is DrawingVirtualizingItemsControl { IsHorizontal: true })
        {
            // Horizontal item widths are estimates until realized, so a target can move once the items around it are
            // measured; settle in a few passes instead of trusting the first estimate.
            for (var pass = 0; pass < 4 && !IsDisposed; pass++)
            {
                if (pass > 0) bounds = items.GetItemBounds(index);
                if (bounds.Left < HorizontalOffset) ScrollTo(bounds.Left, VerticalOffset);
                else if (bounds.Right > HorizontalOffset + ViewportWidth) ScrollTo(Math.Max(0, bounds.Right - ViewportWidth), VerticalOffset);
                else return;
                UpdateLayout();
            }
            return;
        }
        if (items is DrawingVirtualizingItemsControl { UsesListBoxExtentEstimation: true } estimated)
            RevealEstimatedListBoxItem(estimated, index);
        else if (bounds.Top < VerticalOffset) ScrollTo(bounds.Top);
        else if (bounds.Bottom > VerticalOffset + ViewportHeight) ScrollTo(Math.Max(0, bounds.Bottom - ViewportHeight));
    }
    public IDrawingSemanticSelectionItemElement? GetSemanticItem(int index)
    {
        if (IsDisposed || _context is not { IsActive: true }) return null;
        ScrollIntoView(index); UpdateLayout();
        return Items?.ItemContainers.OfType<IDrawingSemanticSelectionItemElement>().FirstOrDefault(item => item.SemanticItemIndex == index);
    }
    protected override Size MeasureOverride(Size constraint) => base.MeasureOverride(new Size(constraint.Width,
        _context is { IsActive: true, Height: var height } && IsExplicitLayoutLength(height) ? Math.Min(constraint.Height, height) : constraint.Height));
    protected override void OnDispose()
    {
        _context = null; var rows = _rows; _rows = null;
        var cleanup = new DrawingNotificationBatch(); cleanup.Run(base.OnDispose); cleanup.Dispose(rows); cleanup.ThrowIfAny();
    }
}

/// <summary>Optional shared generated-row implementation for independent list presenters.
/// Owns generated containers, never source data. The template session owns this control.</summary>
public sealed class DrawingListBoxItems(IDrawingListBoxPresentationContext context) : DrawingVirtualizingItemsControl
{
    // Generates rows only; its own ink stays in LayoutRect like its base.
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingListBoxItems);
    public override Type? ChildClipStateOwner => typeof(DrawingListBoxItems);
    // Retirement invalidates the owner before visual detachment. Ancestry observers
    // may still ask for a scope while this generated control is being removed.
    protected override IDrawingElement DataTemplateScope => context.IsActive ? context.Scope : this;
    protected override IDrawingDataTemplate DefaultDataTemplate => DrawingListBox.DefaultItemTemplate;
    public void Synchronize()
    {
        if (IsDisposed || !context.IsActive) return;
        (context.Scope as DrawingListBox)?.RegisterRows(this);
        AlternationCount = (context.Scope as DrawingListBox)?.AlternationCount ?? 0;
        ItemsPanel = context.ItemsPanel; ItemTemplate = context.ItemTemplate; ItemsSource = context.Items;
        UpdateListBoxExtentEstimation(context.Scope is DrawingListBox { AutoEstimateItemExtent: true });
        SynchronizeSelection();
    }
    public void SynchronizeSelection() { if (!IsDisposed) DrawingListBoxRows.SynchronizeSelection(this, context); }
    protected override DrawingItemContainer CreateContainer(object? item, IDrawingDataTemplate template) =>
        DrawingListBoxRows.Create(context, item, template);
    protected override void OnItemsChanged() { base.OnItemsChanged(); SynchronizeSelection(); }
    protected override void OnContainersChanged() { base.OnContainersChanged(); SynchronizeSelection(); }
    protected override DrawingListBox? ContainerEventOwner => context.IsActive ? context.Scope as DrawingListBox : null;
}

/// <summary>Row generation shared by the single-part presenter and <see cref="DrawingItemsPresenter"/>.</summary>
internal static class DrawingListBoxRows
{
    public static void SynchronizeSelection(DrawingVirtualizingItemsControl rows, IDrawingListBoxPresentationContext context)
    {
        if (!context.IsActive) return;
        for (var i = 0; i < rows.ItemContainers.Count; i++)
            if (rows.ItemContainers[i] is DrawingListBoxItem row)
            { row.SetContext(context); row.ItemIndex = rows.RealizationStart + i; row.SynchronizeSelection(context.IsSelected(row.ItemIndex)); }
    }
    public static DrawingItemContainer Create(IDrawingListBoxPresentationContext context, object? item, IDrawingDataTemplate template)
    {
        var row = (context.Scope as DrawingListBox)?.CreateItemContainer() ?? new DrawingListBoxItem();
        if ((context.Scope as DrawingListBox)?.ItemContainerTheme is { } theme) row.Theme = theme;
        try { row.SetContext(context); row.Activate(item, template); return row; }
        catch { row.Dispose(); throw; }
    }
}
