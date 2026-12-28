using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Example external visual-only host; neither default ToolBar presenter is its base class.</summary>
public class RenderSampleBorrowedStack : DrawingStack, IDrawingBorrowedItemsPresenter
{
    private readonly DrawingBorrowedItemsPresentation _presentation;
    public RenderSampleBorrowedStack() : base(DrawingChildRelationship.Visual) => _presentation = new(this);
    public bool IsBorrowedChild(IDrawingElement child) => _presentation.IsBorrowedChild(child);
    public void PresentItems(IReadOnlyList<IDrawingElement> items) => _presentation.PresentItems(items);
    protected override void OnDispose()
    {
        try { _presentation.Dispose(); }
        finally { base.OnDispose(); }
    }
}

/// <summary>Alternate allocation policy: at most two Auto commands inline, subject to space.
/// The owner still validates membership and Never/Always policies and runs navigation/commands.</summary>
public sealed class RenderSampleToolBarPresenter : RenderSampleBorrowedStack, IDrawingToolBarPresenter
{
    private IDrawingToolBarPresentationContext? _context;
    private bool _measuring;
    public static readonly BindableProperty<RenderSampleToolBarPresenter, DrawingFlyout?> OverflowPopupProperty =
        BindableProperty<RenderSampleToolBarPresenter, DrawingFlyout?>.Create(nameof(OverflowPopup), null,
            propertyChanged: static (part, old, value) =>
            {
                if (old is not null) part.LogicalOnlyChildren.Remove(old);
                if (value is not null) part.LogicalOnlyChildren.Add(value);
            });
    public DrawingFlyout? OverflowPopup { get => GetValue(OverflowPopupProperty); set => SetValue(OverflowPopupProperty, value); }
    public IDisposable Attach(IDrawingToolBarPresentationContext context)
    {
        if (_context is not null) throw new InvalidOperationException("Presenter is already attached.");
        _context = context; context.Changed += Changed;
        return new Subscription(this, context);
    }
    private void Changed(object? sender, EventArgs args)
    { if (!_measuring && !IsDisposed) InvalidateMeasure(); }
    private sealed class Subscription(RenderSampleToolBarPresenter part, IDrawingToolBarPresentationContext context) : IDisposable
    {
        private RenderSampleToolBarPresenter? _part = part;
        public void Dispose()
        {
            var current = _part; _part = null; if (current is null) return;
            context.Changed -= current.Changed;
            if (ReferenceEquals(current._context, context)) current._context = null;
        }
    }
    protected override Size MeasureOverride(Size constraint)
    {
        var context = _context;
        if (context is not { IsActive: true }) return Size.Zero;
        _measuring = true;
        try
        {
            var revision = context.Revision;
            // These are this implementation's own layout settings, not writes by the owner.
            Orientation = context.Orientation; Spacing = context.Spacing;
            var horizontal = Orientation == Orientation.Horizontal;
            var visible = context.Items.Where(item => !item.IsDisposed && item.IsVisible).ToArray();
            foreach (var item in visible)
                item.Measure(horizontal ? double.PositiveInfinity : constraint.Width, horizontal ? constraint.Height : double.PositiveInfinity);
            double Main(IDrawingElement item) => horizontal ? item.DesiredSize.Width : item.DesiredSize.Height;
            var budget = Math.Max(0, (horizontal ? constraint.Width : constraint.Height) - context.OverflowButtonExtent);
            var used = visible.Where(item => context.GetOverflowMode(item) == DrawingToolBarOverflowMode.Never)
                .Sum(item => Main(item) + Spacing);
            var inline = new List<IDrawingElement>(); var overflow = new List<IDrawingElement>(); var autoCount = 0;
            foreach (var item in visible)
            {
                var mode = context.GetOverflowMode(item);
                if (!context.CanOverflow || mode == DrawingToolBarOverflowMode.Never) inline.Add(item);
                else if (mode == DrawingToolBarOverflowMode.Auto && autoCount < 2 && used + Main(item) + Spacing <= budget)
                { inline.Add(item); used += Main(item) + Spacing; autoCount++; }
                else overflow.Add(item);
            }
            if (!context.PublishPartition(revision, inline, overflow)) return Size.Zero;
            return base.MeasureOverride(constraint);
        }
        finally { _measuring = false; }
    }
    protected override void OnDispose()
    {
        var context = _context; _context = null;
        if (context is not null) context.Changed -= Changed;
        base.OnDispose();
    }
}
