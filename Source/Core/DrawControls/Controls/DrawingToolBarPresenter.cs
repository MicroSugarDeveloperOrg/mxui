using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Default functional strip; user items remain logically owned by the ToolBar.
/// Can be replaced by any IDrawingToolBarPresenter, without subclassing this implementation.</summary>
public class DrawingToolBarPresenter : DrawingStack, IDrawingToolBarPresenter
{
    private IDrawingToolBarPresentationContext? _context;
    private readonly DrawingBorrowedItemsPresentation _presentation;
    private IReadOnlyList<IDrawingElement> _inline = Array.Empty<IDrawingElement>();
    private bool _partitioning;
    public static readonly BindableProperty<DrawingToolBarPresenter, DrawingFlyout?> OverflowPopupProperty =
        BindableProperty<DrawingToolBarPresenter, DrawingFlyout?>.Create(nameof(OverflowPopup), null,
            validateValue: static (presenter, value) => DrawingContentControl.CanAcceptSlot(presenter, value, presenter.OverflowPopup),
            propertyChanged: static (presenter, old, value) =>
            {
                if (old is not null) presenter.LogicalOnlyChildren.Remove(old);
                if (value is not null) presenter.LogicalOnlyChildren.Add(value);
            });
    /// <summary>Template-owned logical popup slot, excluded from strip layout.</summary>
    public DrawingFlyout? OverflowPopup { get => GetValue(OverflowPopupProperty); set => SetValue(OverflowPopupProperty, value); }
    public DrawingToolBarPresenter() : base(DrawingChildRelationship.Visual) => _presentation = new(this);
    public bool IsBorrowedChild(IDrawingElement child) => _presentation.IsBorrowedChild(child);
    public void PresentItems(IReadOnlyList<IDrawingElement> items)
    {
        _presentation.PresentItems(items);
        var current = items.All(item => ReferenceEquals(item.VisualParent, this))
            ? items : items.Where(item => ReferenceEquals(item.VisualParent, this)).ToArray();
        if (_inline.Count != current.Count || current.Where((item, index) => !ReferenceEquals(item, _inline[index])).Any())
            _inline = Array.AsReadOnly(current.ToArray());
    }
    public IDisposable Attach(IDrawingToolBarPresentationContext context)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingToolBarPresenter));
        if (_context is not null) throw new InvalidOperationException("Presenter is already attached.");
        _context = context;
        context.Changed += Changed;
        var lease = new Attachment(this, context);
        try
        {
            // Eager presentation before bounded measurement respects Always/Never.
            var visible = context.Items.Where(item => !item.IsDisposed && item.IsVisible).ToArray();
            var overflow = context.CanOverflow
                ? visible.Where(item => context.GetOverflowMode(item) == DrawingToolBarOverflowMode.Always).ToArray()
                : Array.Empty<IDrawingElement>();
            context.PublishPartition(context.Revision, visible.Except(overflow, DrawingElementIdentityComparer.Instance).ToArray(), overflow);
            if (!IsDisposed) InvalidateMeasure();
            return lease;
        }
        catch (Exception error)
        {
            var cleanup = new DrawingNotificationBatch();
            cleanup.Run(() => throw error); cleanup.Run(lease.Dispose); cleanup.ThrowIfAny(); throw;
        }
    }
    private sealed class Attachment(DrawingToolBarPresenter presenter, IDrawingToolBarPresentationContext context) : IDisposable
    {
        private DrawingToolBarPresenter? _presenter = presenter;
        public void Dispose()
        {
            var current = _presenter; _presenter = null;
            if (current is null) return;
            context.Changed -= current.Changed;
            if (!ReferenceEquals(current._context, context)) return;
            current._context = null;
            current.PresentItems(Array.Empty<IDrawingElement>());
        }
    }
    private void Changed(object? sender, EventArgs args)
    {
        if (!_partitioning && !IsDisposed && ReferenceEquals(sender, _context)) InvalidateMeasure();
    }
    private Size Fit(Size constraint)
    {
        var context = _context;
        if (context is not { IsActive: true } || IsDisposed) return Size.Zero;
        _partitioning = true;
        try
        {
            var revision = context.Revision;
            var spacing = context.Spacing;
            var horizontal = context.Orientation == Orientation.Horizontal;
            var available = horizontal ? constraint.Width : constraint.Height;
            var visible = context.Items.Where(item => !item.IsDisposed && item.IsVisible).ToArray();
            double total = 0, cross = 0; var count = 0;
            foreach (var item in visible)
            {
                item.Measure(horizontal ? double.PositiveInfinity : constraint.Width, horizontal ? constraint.Height : double.PositiveInfinity);
                if (!context.IsActive || IsDisposed || !ReferenceEquals(_context, context)) return Size.Zero;
                total += (count++ == 0 ? 0 : spacing) + Main(item, horizontal);
                cross = Math.Max(cross, horizontal ? item.DesiredSize.Height : item.DesiredSize.Width);
            }
            if (!DrawingRangeBase.Finite(total) || !DrawingRangeBase.Finite(cross))
                throw new InvalidOperationException("ToolBar requires finite desired sizes and total extent.");
            var needed = context.CanOverflow && (total > available ||
                visible.Any(item => context.GetOverflowMode(item) == DrawingToolBarOverflowMode.Always));
            var inline = new List<IDrawingElement>(visible.Length); var overflow = new List<IDrawingElement>();
            var extent = needed ? context.OverflowButtonExtent : 0;
            var budget = Math.Max(0, available - extent);
            var fixedItems = needed
                ? visible.Where(item => context.GetOverflowMode(item) == DrawingToolBarOverflowMode.Never).ToArray()
                : Array.Empty<IDrawingElement>();
            double used = fixedItems.Sum(item => Main(item, horizontal)) + fixedItems.Length * spacing;
            foreach (var item in visible)
            {
                var mode = context.GetOverflowMode(item);
                if (!needed || mode == DrawingToolBarOverflowMode.Never) inline.Add(item);
                else if (mode == DrawingToolBarOverflowMode.Auto && used + Main(item, horizontal) + spacing <= budget)
                { inline.Add(item); used += Main(item, horizontal) + spacing; }
                else overflow.Add(item);
            }
            if (!context.PublishPartition(revision, inline, overflow))
            { if (!IsDisposed && context.IsActive) InvalidateMeasure(); return Size.Zero; }
            if (overflow.Count == 0) extent = 0;
            if (context.OverflowButton is { IsDisposed: false, IsVisible: true } button) button.Measure(extent, extent);
            var desiredMain = _inline.Sum(item => Main(item, horizontal)) + Math.Max(0, _inline.Count - 1) * spacing +
                (extent > 0 ? extent + (_inline.Count > 0 ? spacing : 0) : 0);
            cross = Math.Max(cross, extent);
            return horizontal ? new Size(Math.Min(available, desiredMain), Math.Min(constraint.Height, cross)) :
                new Size(Math.Min(constraint.Width, cross), Math.Min(available, desiredMain));
        }
        finally { _partitioning = false; }
    }
    private static double Main(IDrawingElement item, bool horizontal) => horizontal ? item.DesiredSize.Width : item.DesiredSize.Height;
    protected override Size MeasureOverride(Size constraint) => Fit(constraint);
    protected override void ArrangeOverride(Size size)
    {
        Fit(size);
        var context = _context;
        if (context is not { IsActive: true } || IsDisposed) return;
        var horizontal = context.Orientation == Orientation.Horizontal;
        var spacing = context.Spacing;
        var available = horizontal ? size.Width : size.Height;
        var button = context.OverflowButton;
        var extent = button is { IsVisible: true, IsDisposed: false } ? Math.Min(available, context.OverflowButtonExtent) : 0;
        var limit = Math.Max(0, available - extent - (extent > 0 && _inline.Count > 0 ? spacing : 0));
        double offset = 0;
        foreach (var child in _inline)
        {
            if (!context.IsActive || IsDisposed || !ReferenceEquals(_context, context)) return;
            if (child.IsDisposed || !ReferenceEquals(child.VisualParent, this)) continue;
            var length = Math.Min(Main(child, horizontal), Math.Max(0, limit - offset));
            child.Arrange(horizontal ? new Rect(Math.Min(offset, limit), 0, length, size.Height) : new Rect(0, Math.Min(offset, limit), size.Width, length));
            offset += length + spacing;
        }
        if (extent > 0 && button is { IsDisposed: false } && context.IsActive && ReferenceEquals(_context, context))
            button.Arrange(horizontal ? new Rect(available - extent, 0, extent, size.Height) : new Rect(0, available - extent, size.Width, extent));
    }
    protected override void OnDispose()
    {
        var context = _context; _context = null;
        if (context is not null) context.Changed -= Changed;
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(_presentation.Dispose); _inline = Array.Empty<IDrawingElement>();
        cleanup.Run(base.OnDispose); cleanup.ThrowIfAny();
    }
}
