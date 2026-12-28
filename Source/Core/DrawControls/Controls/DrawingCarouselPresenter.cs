using System.ComponentModel;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Theme-independent slide realization and cyclic viewport geometry. Generated slides are owned here.</summary>
public class DrawingCarouselPresenter : DrawingPanel, IDrawingCarouselPresenter
{
    private readonly List<DrawingCarouselSlide> _slides = new();
    private object?[] _items = Array.Empty<object?>();
    private IDrawingDataTemplate? _template;
    private IDrawingListBoxPresentationContext? _context;
    private INotifyPropertyChanged? _notifications;
    private int _selected = -1, _arranged = -1;
    private bool _synchronizing, _pending, _changed;
    private DrawingCarousel? Owner => _context?.Scope as DrawingCarousel;
    public IReadOnlyList<DrawingCarouselSlide> Slides => _slides.AsReadOnly();
    public IDrawingElement? CurrentSlide => _selected >= 0 && _selected < _slides.Count ? _slides[_selected] : null;
    public int SelectionDelta { get; private set; }
    public event EventHandler? PresentationChanged;
    public double ViewportHeight => LayoutRect.Height;
    public DrawingCarouselPresenter() : base(DrawingChildRelationship.Visual) { }
    public IDisposable Attach(IDrawingListBoxPresentationContext context)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingCarouselPresenter));
        Detach(); _context = context; _notifications = context.Scope as INotifyPropertyChanged;
        if (_notifications is not null) _notifications.PropertyChanged += OwnerChanged;
        try { Synchronize(); return new Lease(this, context); } catch { Detach(); throw; }
    }
    private sealed class Lease(DrawingCarouselPresenter owner, IDrawingListBoxPresentationContext context) : IDisposable
    { public void Dispose() { if (ReferenceEquals(owner._context, context)) owner.Detach(); } }
    private void OwnerChanged(object? sender, PropertyChangedEventArgs e)
    { if (e.PropertyName is nameof(IDrawingCarousel.AdaptiveHeight) or nameof(IDrawingCarousel.Orientation) or nameof(IDrawingCarousel.IsInfinite) or nameof(DrawingCarousel.ViewportFraction)) { InvalidateMeasure(); _changed = true; } }
    public void Synchronize()
    {
        if (IsDisposed || _context?.IsActive != true) return;
        if (_synchronizing) { _pending = true; return; }
        _synchronizing = true;
        try
        {
            var passes = 0;
            do
            {
                _pending = false;
                var context = _context; if (context?.IsActive != true) break;
                var items = context.Items.Cast<object?>().ToArray(); var template = context.ItemTemplate ?? DrawingListBox.DefaultItemTemplate;
                var same = ReferenceEquals(template, _template) && items.Length == _items.Length;
                if (same) for (var i = 0; i < items.Length; i++) if (!ReferenceEquals(items[i], _items[i]) && !(items[i]?.GetType().IsValueType == true && Equals(items[i], _items[i]))) { same = false; break; }
                if (!same)
                {
                    ClearSlides(); _items = items; _template = template;
                    for (var i = 0; i < items.Length && context.IsActive && ReferenceEquals(context, _context) && !IsDisposed; i++)
                    {
                        var slide = new DrawingCarouselSlide(items[i], template);
                        try
                        {
                            DrawingTree.SetTemplateOwner(slide, context.Scope as DrawingTemplatedControl);
                            _slides.Add(slide); Children.Add(slide);
                        }
                        catch { _slides.Remove(slide); Children.Remove(slide); slide.Dispose(); throw; }
                    }
                    _arranged = -1; _changed = true;
                }
                SynchronizeContainers(); InvalidateMeasure();
                if (++passes > 16 && _pending) throw new InvalidOperationException("Carousel items did not settle.");
            } while (_pending && !IsDisposed);
        }
        finally { _synchronizing = false; }
    }
    public void SynchronizeContainers()
    {
        if (_context?.IsActive != true) return;
        var selected = -1;
        for (var i = 0; i < _slides.Count; i++)
        {
            var active = _context.IsSelected(i); if (active) selected = i;
            // Inactive slides keep their generated state, but never accept input or accessibility actions.
            if (!active && _slides[i].IsCurrent && DrawingFocus.IsFocusWithin(_slides[i])) _context.Scope.Focus();
            _slides[i].IsHitTestVisible = active; _slides[i].IsCurrent = active;
        }
        if (_selected != selected)
        {
            SelectionDelta = _selected < 0 ? 0 : selected - _selected;
            if (Owner?.NavigationStep is -1 or 1) SelectionDelta = Owner.NavigationStep;
            else if (Owner?.IsInfinite == true && _slides.Count > 2)
            {
                if (SelectionDelta > _slides.Count / 2) SelectionDelta -= _slides.Count;
                if (SelectionDelta < -_slides.Count / 2) SelectionDelta += _slides.Count;
            }
            _selected = selected; _changed = true; InvalidateMeasure();
        }
    }
    public void RefreshItems() { _template = null; Synchronize(); }
    public void ScrollIntoView(int index) { }
    public IDrawingSemanticSelectionItemElement? GetSemanticItem(int index) => null;
    protected override Size MeasureOverride(Size constraint)
    {
        double width = 0, height = 0;
        var fraction = Owner?.ViewportFraction ?? 1; var vertical = Owner?.Orientation == Orientation.Vertical;
        var slideWidth = vertical ? constraint.Width : constraint.Width * fraction; var slideHeight = vertical ? constraint.Height * fraction : constraint.Height;
        for (var i = 0; i < _slides.Count; i++)
        {
            var slide = _slides[i]; slide.Measure(slideWidth, slideHeight);
            width = Math.Max(width, slide.DesiredSize.Width);
            if (Owner?.AdaptiveHeight != true || i == _selected) height = Math.Max(height, slide.DesiredSize.Height);
        }
        // Slides measured at the fraction; the viewport itself spans the whole main extent.
        if (vertical) height /= fraction; else width /= fraction;
        return new Size(Math.Min(constraint.Width, width), Math.Min(constraint.Height, height));
    }
    protected override void ArrangeOverride(Size size)
    {
        var fraction = Owner?.ViewportFraction ?? 1; var vertical = Owner?.Orientation == Orientation.Vertical;
        // Each slide spans the fraction; the current one is centered so its neighbours peek in at the edges.
        var extent = (vertical ? size.Height : size.Width) * fraction; var lead = ((vertical ? size.Height : size.Width) - extent) / 2;
        for (var i = 0; i < _slides.Count; i++)
        {
            var offset = i - _selected;
            if (Owner?.IsInfinite == true && _slides.Count > 1)
            {
                if (offset > _slides.Count / 2) offset -= _slides.Count;
                if (offset < -_slides.Count / 2) offset += _slides.Count;
                if (_slides.Count == 2 && offset != 0) offset = -Math.Sign(SelectionDelta == 0 ? 1 : SelectionDelta);
            }
            _slides[i].Arrange(vertical ? new Rect(0, lead + offset * extent, size.Width, extent) : new Rect(lead + offset * extent, 0, extent, size.Height));
        }
        if (!_changed && _arranged == _selected) return;
        _changed = false; _arranged = _selected; PresentationChanged?.Invoke(this, EventArgs.Empty);
    }
    private void ClearSlides()
    {
        var slides = _slides.ToArray(); _slides.Clear(); _items = Array.Empty<object?>(); _selected = -1;
        var cleanup = new DrawingNotificationBatch();
        foreach (var slide in slides) { cleanup.Run(() => Children.Remove(slide)); cleanup.Run(() => DrawingTree.SetTemplateOwner(slide, null)); cleanup.Dispose(slide); }
        cleanup.ThrowIfAny();
    }
    private void Detach()
    {
        if (_notifications is not null) _notifications.PropertyChanged -= OwnerChanged;
        _notifications = null; _context = null; _template = null; _arranged = -1; ClearSlides();
    }
    protected override void OnDispose() { Detach(); PresentationChanged = null; base.OnDispose(); }
}

public sealed class DrawingCarouselSlide : DrawingItemContainer
{
    internal DrawingCarouselSlide(object? item, IDrawingDataTemplate template) : base(item, template) { }
    public bool IsCurrent { get; internal set; }
    public override bool IsInputEnabled => IsCurrent && base.IsInputEnabled;
}
