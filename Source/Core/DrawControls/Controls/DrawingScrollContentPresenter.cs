namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// The viewport of a <see cref="DrawingScrollViewer"/> template (standard XAML <c>ScrollContentPresenter</c>), named
/// <c>PART_ContentPresenter</c>. It clips and hosts the viewer's borrowed Content or Items; its bounds are the
/// scrolling viewport. Offsets, virtualization, inertia and independent scrolling remain owned by the viewer, so a
/// template only decides where the viewport and the scrollbars are placed.
/// </summary>
public class DrawingScrollContentPresenter : DrawingControl, IDrawingContainer
{
    private DrawingScrollViewer? _owner;

    public DrawingScrollContentPresenter()
    {
        Children = new DrawingElementCollection(this, DrawingChildRelationship.Visual);
        ClipToBounds = true;
    }

    /// <summary>The hosted Content or Items of the owning viewer (at most one child); managed by the viewer.</summary>
    internal DrawingElementCollection Children { get; }
    IDrawingElementCollection IDrawingContainer.Children => Children;

    /// <summary>The viewer whose Content or Items this presenter hosts (WPF ScrollContentPresenter.ScrollOwner).</summary>
    public DrawingScrollViewer? ScrollOwner => _owner;
    // Standard ScrollContentPresenter members read through to the owning viewer's current state (bind to the
    // DrawingScrollViewer itself for change notification); without an owner they report no scrolling.
    public bool CanHorizontallyScroll => _owner is { } owner && owner.HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled;
    public bool CanVerticallyScroll => _owner is { } owner && owner.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled;
    public Size Extent => _owner?.Extent ?? default;
    public Size Viewport => _owner is { } owner ? new Size(owner.ViewportWidth, owner.ViewportHeight) : default;
    /// <summary>The scroll position; setting it scrolls the owning viewer.</summary>
    public Point Offset
    {
        get => _owner?.Offset ?? default;
        set { if (_owner is { IsDisposed: false } owner) owner.Offset = value; }
    }
    public override Type? ChildClipStateOwner => typeof(DrawingScrollContentPresenter);

    internal void Attach(DrawingScrollViewer owner, IDrawingElement? child)
    {
        _owner = owner;
        if (child is not null && !Children.Contains(child)) Children.Add(child);
        InvalidateMeasure();
    }

    /// <summary>Releases every hosted child: they are all borrowed from the viewer and must survive template teardown.</summary>
    internal void Detach()
    {
        foreach (var child in Children.ToArray()) Children.Remove(child);
        _owner = null;
    }



    protected override Size MeasureOverride(Size constraint)
        => _owner is { IsDisposed: false } owner ? owner.MeasureViewport(constraint) : base.MeasureOverride(constraint);

    protected override void ArrangeOverride(Size size)
    {
        if (_owner is { IsDisposed: false } owner) owner.ArrangeViewport(size);
        else base.ArrangeOverride(size);
    }

    protected override void OnDispose()
    {
        // Content is borrowed from the viewer: never dispose it with the template.
        foreach (var child in Children.ToArray()) Children.Remove(child);
        _owner = null;
        base.OnDispose();
    }
}
