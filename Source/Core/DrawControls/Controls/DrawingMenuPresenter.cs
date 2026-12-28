using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Template part that lends explicit menu nodes their visual positions; never owns the nodes.</summary>
public partial class DrawingMenuPresenter : DrawingStack, IDrawingMenuPresenter
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingMenuPresenter);
    public override Type? ChildClipStateOwner => typeof(DrawingMenuPresenter);
    private IDrawingMenuPresentationContext? _context;
    private IDisposable? _legacyLease;
    private DrawingMenuPresentationContext? _legacyContext;
    private readonly DrawingBorrowedItemsPresentation _presentation;
    public bool IsBorrowedChild(IDrawingElement child) => _presentation.IsBorrowedChild(child);
    internal bool IsRetiringItem(IDrawingElement item) => _context is { } context &&
        _presentation.IsBorrowedChild(item) && !ReferenceEquals(item, _more) && !context.Items.Contains(item);
    public virtual void PresentItems(IReadOnlyList<IDrawingElement> items) { ResetOverflow(items); _presentation.PresentItems(items); }
    internal static void ReleaseRetiringItems(IEnumerable<IDrawingElement> items)
    {
        // Only inactive borrowed rows may yield to a new presentation. Active
        // or unrelated content retains the normal ownership validation below.
        foreach (var item in items)
            if (item.VisualParent is DrawingMenuPresenter previous && previous.IsRetiringItem(item)) previous.ReleaseRetiringItem(item);
    }
    /// <summary>Release an inactive borrowed row requested by a new presentation, cancelling its theme appearance first.</summary>
    protected virtual void ReleaseRetiringItem(IDrawingElement item) => Children.Remove(item);
    private readonly IDisposable[] _input;
    private double _offset, _extent;
    private double _measuredCrossConstraint;
    private Orientation _measuredOrientation;
    private uint _extentRevision;
    private bool _hasMeasuredExtent;
    private IDrawingElement? _panTarget;
    private int _panId;
    private double _panStart, _panLast;
    private bool _panning;
    public DrawingMenuPresenter() : base(DrawingChildRelationship.Visual)
    {
        _presentation = new(this);
        ClipToBounds = true;
        _input = new[]
        {
            DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerWheelChanged, (_, args) =>
            {
                if (args.Handled || Orientation != Orientation.Vertical || !IsInputEnabled || args.Pointer.DeltaY is not double delta) return;
                var previous = _offset; SetOffset(_offset - delta);
                if (_offset != previous) args.Handled = true;
            }),
            DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerPressed, (_, args) =>
            {
                if (args.Handled || _panTarget is not null || Orientation != Orientation.Vertical || !IsInputEnabled ||
                    _extent <= LayoutRect.Height || args.Pointer.Device is not (PointerDeviceType.Touch or PointerDeviceType.Pen) ||
                    args.GetPosition(this) is not { } point) return;
                _panTarget = args.OriginalSource; _panId = args.Pointer.PointerId ?? 0; _panStart = _panLast = point.Y; _panning = false;
            }),
            DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerMoved, (_, args) => Pan(args)),
            DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerReleased, (_, args) => EndPan(args)),
            DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerCancelled, (_, args) => EndPan(args))
        };
    }
    internal void Bind(DrawingMenuItemCollection? items, Orientation orientation = Orientation.Vertical)
    {
        var lease = _legacyLease; _legacyLease = null;
        var context = _legacyContext; _legacyContext = null;
        var cleanup = new DrawingNotificationBatch(); cleanup.Dispose(context); cleanup.Dispose(lease); cleanup.ThrowIfAny();
        if (items is null || IsDisposed) return;
        _legacyContext = new DrawingMenuPresentationContext(items, orientation);
        try { _legacyLease = Attach(_legacyContext); }
        catch { _legacyContext.Dispose(); _legacyContext = null; throw; }
    }
    public IDisposable Attach(IDrawingMenuPresentationContext context)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (IsDisposed || !context.IsActive) throw new ObjectDisposedException(nameof(DrawingMenuPresenter));
        if (_context is not null) throw new InvalidOperationException("Presenter is already attached.");
        _context = context; _offset = 0; _panTarget = null; _panning = false;
        var lease = new Attachment(this, context);
        try { Orientation = context.Orientation; context.Changed += Changed; Synchronize(); return lease; }
        catch (Exception error)
        { var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => throw error); cleanup.Run(lease.Dispose); cleanup.ThrowIfAny(); throw; }
    }
    private sealed class Attachment(DrawingMenuPresenter presenter, IDrawingMenuPresentationContext context) : IDisposable
    {
        private DrawingMenuPresenter? _presenter = presenter;
        public void Dispose()
        {
            var current = _presenter; _presenter = null;
            if (current is null) return;
            var cleanup = new DrawingNotificationBatch();
            if (ReferenceEquals(current._context, context))
            { current._context = null; current._panTarget = null; current._panning = false; cleanup.Run(() => current.PresentItems(Array.Empty<IDrawingElement>())); }
            cleanup.Run(() => context.Changed -= current.Changed); cleanup.ThrowIfAny();
        }
    }
    private void Pan(DrawingRoutedPointerEventArgs args)
    {
        if (_panTarget is not { IsDisposed: false } target || (args.Pointer.PointerId ?? 0) != _panId ||
            !IsInputEnabled || args.GetPosition(this) is not { } point) return;
        if (!_panning && Math.Abs(point.Y - _panStart) < 6) return;
        if (!_panning)
        {
            _panning = true;
            // Keep the scene's capture for motion/release, but disarm the borrowed item.
            target.OnPointerCancelled(new PointerEventArgs(PointerPhase.Cancelled, args.Pointer.Device) { PointerId = _panId });
        }
        SetOffset(_offset + _panLast - point.Y); _panLast = point.Y; args.Handled = true;
    }
    private void EndPan(DrawingRoutedPointerEventArgs args)
    {
        if (_panTarget is null || args.Pointer.PointerId is int id && id != _panId) return;
        if (_panning) args.Handled = true;
        _panTarget = null; _panning = false;
    }
    private void Changed(object? sender, EventArgs e) => Synchronize();
    private void Synchronize()
    {
        if (IsDisposed) return;
        if (_context is { IsActive: true } active) Orientation = active.Orientation;
        PresentItems(_context is { IsActive: true } context ? context.Items : Array.Empty<IDrawingElement>());
    }
    protected override Size MeasureOverride(Size constraint)
    {
        if (FitOverflow(constraint) is { } overflowSize) return overflowSize;
        var revision = MeasureRevision;
        // Borrowed menu rows have an intrinsic width even when their templates use star tracks.
        var natural = base.MeasureOverride(Orientation == Orientation.Vertical ? new Size(double.PositiveInfinity, constraint.Height) : constraint);
        var result = new Size(Math.Min(constraint.Width, natural.Width), Math.Min(constraint.Height, natural.Height));
        _extent = 0;
        var count = 0;
        foreach (var child in DrawingElementCollection.SnapshotOf(Children))
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, this)) continue;
            _extent += (count++ == 0 ? 0 : Spacing) + GetItemExtent(child, Orientation.Vertical);
        }
        _measuredOrientation = Orientation;
        _measuredCrossConstraint = Orientation == Orientation.Horizontal ? constraint.Height : constraint.Width;
        _extentRevision = revision;
        _hasMeasuredExtent = true;
        return result;
    }
    protected override void ArrangeOverride(Size size)
    {
        if (ArrangeOverflow(size)) return;
        // Stacking-axis viewport changes do not change item measurement. Keep
        // the measured extent when the cross-axis constraint and revision agree.
        // Width/wrapping, orientation, content and style invalidations remeasure.
        var crossConstraint = Orientation == Orientation.Horizontal ? size.Height : size.Width;
        if (!_hasMeasuredExtent || !IsMeasureValid || _extentRevision != MeasureRevision ||
            _measuredOrientation != Orientation || _measuredCrossConstraint != crossConstraint)
            MeasureOverride(size);
        _offset = Math.Max(0, Math.Min(_offset, _extent - size.Height));
        var horizontal = Orientation == Orientation.Horizontal;
        var position = horizontal ? 0 : -_offset;
        var count = 0;
        foreach (var child in DrawingElementCollection.SnapshotOf(Children))
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, this)) continue;
            if (count++ > 0) position += Spacing;
            var extent = horizontal ? child.DesiredSize.Width : child.DesiredSize.Height;
            child.Arrange(horizontal ? new Rect(position, 0, extent, size.Height) : new Rect(0, position, size.Width, extent));
            position += GetItemExtent(child, Orientation);
        }
    }
    /// <summary>Layout slot extent; themes may animate disclosure while arranging each borrowed item at its natural size.</summary>
    protected virtual double GetItemExtent(IDrawingElement item, Orientation orientation) => orientation == Orientation.Horizontal ? item.DesiredSize.Width : item.DesiredSize.Height;
    private void SetOffset(double offset)
    {
        if (!DrawingRangeBase.Finite(offset)) return;
        offset = Math.Max(0, Math.Min(offset, _extent - LayoutRect.Height));
        if (_offset == offset) return;
        _offset = offset; InvalidateArrange();
    }
    public void EnsureVisible(IDrawingElement item)
    {
        if (Orientation != Orientation.Vertical || LayoutRect.Height <= 0) return;
        var bounds = item.LayoutRect;
        if (bounds.Y < 0) SetOffset(_offset + bounds.Y);
        else if (bounds.Bottom > LayoutRect.Height) SetOffset(_offset + bounds.Bottom - LayoutRect.Height);
    }
    protected override void OnDispose()
    {
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(DisposeOverflow);
        foreach (var handler in _input) cleanup.Dispose(handler);
        cleanup.Run(() => Bind(null));
        var context = _context; _context = null;
        if (context is not null) cleanup.Run(() => context.Changed -= Changed);
        cleanup.Dispose(_presentation); cleanup.Run(base.OnDispose); cleanup.ThrowIfAny();
    }
}
