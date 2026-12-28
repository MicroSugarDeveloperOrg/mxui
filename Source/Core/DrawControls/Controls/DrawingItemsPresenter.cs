namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Standard XAML <c>ItemsPresenter</c> for the two-part ListBox template:
/// <c>DrawingScrollViewer#PART_ScrollViewer</c> whose content is <c>DrawingItemsPresenter#PART_ItemsPresenter</c>.
/// It generates and virtualizes the rows; the enclosing scroll viewer owns the offset, viewport and scrollbars,
/// and other template content may scroll alongside it. The single-part <see cref="DrawingListBoxPresenter"/>
/// (viewport and rows in one element) remains the default theme structure.
/// </summary>
/// <remarks>A scroll viewer presents a virtualizing items control assigned as its Content through its
/// virtualizing Items channel, so placing this element as the viewer's XAML child is enough.</remarks>
public class DrawingItemsPresenter : DrawingVirtualizingItemsControl, IDrawingListBoxPresenter, IDrawingItemsViewport
{
    // Generates rows only; its own ink stays in LayoutRect like its base. Custom subclasses declare their own.
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingItemsPresenter);
    public override Type? ChildClipStateOwner => typeof(DrawingItemsPresenter);
    private IDrawingListBoxPresentationContext? _context;
    private long _presentationRevision;

    public DrawingItemsPresenter()
    {
        ContainerRecycleLimit = 32;
        Invalidated += (_, _) => _presentationRevision++;
    }

    /// <summary>The scroll viewer presenting this element, or null when it is not a scroll viewer's items child.</summary>
    public DrawingScrollViewer? ScrollOwner =>
        LogicalParent is DrawingScrollViewer viewer && ReferenceEquals(viewer.Items, this) ? viewer : null;

    public long PresentationRevision => _presentationRevision;
    public bool TryHitItem(Point position, out DrawingItemsViewportHit hit) =>
        DrawingItemsViewportHitTesting.TryHit(this, this, position, PresentationRevision, out hit);

    protected override IDrawingElement DataTemplateScope => _context is { IsActive: true } context ? context.Scope : this;
    protected override IDrawingDataTemplate DefaultDataTemplate => DrawingListBox.DefaultItemTemplate;

    public IDisposable Attach(IDrawingListBoxPresentationContext context)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (IsDisposed || !context.IsActive) throw new ObjectDisposedException(nameof(DrawingItemsPresenter));
        if (_context is not null) throw new InvalidOperationException("Presenter is already attached.");
        _context = context;
        var lease = new Attachment(this, context);
        try { Synchronize(); return lease; }
        catch (Exception error)
        {
            var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => throw error);
            cleanup.Run(lease.Dispose); cleanup.ThrowIfAny(); throw;
        }
    }

    private sealed class Attachment(DrawingItemsPresenter presenter, IDrawingListBoxPresentationContext context) : IDisposable
    {
        private DrawingItemsPresenter? _presenter = presenter;
        public void Dispose()
        {
            var current = _presenter; _presenter = null;
            if (current is null || !ReferenceEquals(current._context, context)) return;
            current._context = null;
            // Generated rows belong to this attachment; the presenter itself belongs to the template.
            if (!current.IsDisposed)
            {
                current.UpdateListBoxExtentEstimation(false);
                current.ItemsSource = null;
            }
        }
    }

    public void Synchronize()
    {
        if (IsDisposed || _context is not { IsActive: true } context) return;
        if (ScrollOwner is { } owner) owner.ItemExtent = context.ItemExtent;
        (context.Scope as DrawingListBox)?.RegisterRows(this);
        ItemsPanel = context.ItemsPanel; ItemTemplate = context.ItemTemplate; ItemsSource = context.Items;
        UpdateListBoxExtentEstimation(context.Scope is DrawingListBox { AutoEstimateItemExtent: true });
        SynchronizeContainers();
    }

    public void SynchronizeContainers()
    {
        if (!IsDisposed && _context is { } context) DrawingListBoxRows.SynchronizeSelection(this, context);
    }

    void IDrawingListBoxPresenter.RefreshItems()
    {
        if (IsDisposed || _context is not { IsActive: true }) return;
        RefreshItems(); ScrollOwner?.RefreshViewport();
    }

    public void ScrollIntoView(int index)
    {
        if (IsDisposed || _context is not { IsActive: true }) return;
        var bounds = GetItemBounds(index);
        if (ScrollOwner is { } owner)
        {
            if (UsesListBoxExtentEstimation) owner.RevealEstimatedListBoxItem(this, index);
            else if (bounds.Top < owner.VerticalOffset) owner.ScrollTo(bounds.Top);
            else if (bounds.Bottom > owner.VerticalOffset + owner.ViewportHeight) owner.ScrollTo(Math.Max(0, bounds.Bottom - owner.ViewportHeight));
            return;
        }
        // Inside ordinary scrolled content (every row is presented at its offset): bring the row into the nearest
        // enclosing viewer (standard BringIntoView behavior).
        if (bounds.Height <= 0 || LayoutRect.Width <= 0) return;
        for (var node = VisualParent; node is not null; node = node.VisualParent)
            if (node is DrawingScrollContentPresenter { ScrollOwner: { } viewer })
            { viewer.BringIntoView(this, new Rect(0, bounds.Top, LayoutRect.Width, bounds.Height)); return; }
    }

    public IDrawingSemanticSelectionItemElement? GetSemanticItem(int index)
    {
        if (IsDisposed || _context is not { IsActive: true }) return null;
        ScrollIntoView(index); ((IDrawingElement?)ScrollOwner ?? this).UpdateLayout();
        return ItemContainers.OfType<IDrawingSemanticSelectionItemElement>().FirstOrDefault(item => item.SemanticItemIndex == index);
    }

    /// <summary>Not a scroll viewer's items child (e.g. a header scrolls with the items inside a panel): no viewer
    /// supplies a viewport, so every item is presented, as by an ordinary panel. Prefer the direct child shape for
    /// long lists; it virtualizes.</summary>
    protected override Size MeasureOverride(Size constraint)
    {
        if (ScrollOwner is null && _context is { IsActive: true } context && ItemsSource is System.Collections.ICollection items)
            SetViewport(0, items.Count * context.ItemExtent, context.ItemExtent);
        return base.MeasureOverride(constraint);
    }

    protected override DrawingItemContainer CreateContainer(object? item, IDrawingDataTemplate template) =>
        _context is { IsActive: true } context ? DrawingListBoxRows.Create(context, item, template) : base.CreateContainer(item, template);
    protected override void OnItemsChanged() { base.OnItemsChanged(); SynchronizeContainers(); }
    protected override void OnContainersChanged() { base.OnContainersChanged(); SynchronizeContainers(); }
    protected override DrawingListBox? ContainerEventOwner => _context is { IsActive: true } context ? context.Scope as DrawingListBox : null;
    protected override void OnDispose() { _context = null; base.OnDispose(); }
}
