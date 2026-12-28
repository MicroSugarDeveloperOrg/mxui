using System.ComponentModel;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Template-independent realization, item layout and selection geometry. Owns generated containers only.</summary>
public class DrawingSegmentedPresenter : DrawingPanel, IDrawingSegmentedPresenter
{
    public static readonly BindableProperty<DrawingElement, bool> IsSelectionIndicatorProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached("IsSelectionIndicator", false,
            options: BindablePropertyOptions.AffectsParentArrange);
    public static bool GetIsSelectionIndicator(DrawingElement element) => element.GetValue(IsSelectionIndicatorProperty);
    public static void SetIsSelectionIndicator(DrawingElement element, bool value) => element.SetValue(IsSelectionIndicatorProperty, value);
    public IReadOnlyList<DrawingSegmentedItem> Containers => _containers.AsReadOnly();
    private readonly List<DrawingSegmentedItem> _containers = new();
    private IDrawingListBoxPresentationContext? _context;
    private IDrawingSegmented? Owner => _context?.Scope as IDrawingSegmented;
    private INotifyPropertyChanged? _notifications;
    private IDrawingDataTemplate? _template;
    private bool _synchronizing, _pending;
    public Rect? SelectedBounds { get; private set; }
    public event EventHandler? SelectedBoundsChanged;
    public double ViewportHeight => LayoutRect.Height;
    public IDisposable Attach(IDrawingListBoxPresentationContext context)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingSegmentedPresenter));
        Detach(); _context = context; _notifications = context.Scope as INotifyPropertyChanged;
        if (_notifications is not null) _notifications.PropertyChanged += OwnerChanged;
        try { Synchronize(); return new Attachment(this, context); }
        catch { Detach(); throw; }
    }
    private sealed class Attachment(DrawingSegmentedPresenter owner, IDrawingListBoxPresentationContext context) : IDisposable
    { public void Dispose() { if (ReferenceEquals(owner._context, context)) owner.Detach(); } }
    private void OwnerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(IDrawingSegmented.Orientation) or nameof(IDrawingSegmented.IsBlock) or nameof(IDrawingSegmented.Size) or nameof(IDrawingSegmented.IsRound))
        { SynchronizeContainers(); InvalidateMeasure(); }
    }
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
                var items = context.Items.Cast<object?>().ToArray();
                var template = context.ItemTemplate ?? DrawingListBox.DefaultItemTemplate;
                var same = ReferenceEquals(template, _template) && items.Length == _containers.Count;
                if (same) for (var i = 0; i < items.Length; i++) if (!ReferenceEquals(items[i], _containers[i].Item) && !Equals(items[i], _containers[i].Item)) { same = false; break; }
                if (!same)
                {
                    ClearContainers(); _template = template;
                    for (var i = 0; i < items.Length && ReferenceEquals(_context, context) && context.IsActive && !IsDisposed; i++)
                    {
                        var container = new DrawingSegmentedItem { ItemIndex = i };
                        try
                        {
                            // This presenter retires dynamic containers; avoid retaining every retired item in the owner's template registry.
                            DrawingTree.SetTemplateOwner(container, context.Scope as DrawingTemplatedControl);
                            container.SetContext(context); container.Activate(items[i], template);
                            if (IsDisposed || !ReferenceEquals(_context, context) || !context.IsActive)
                            { DrawingTree.SetTemplateOwner(container, null); container.Dispose(); break; }
                            _containers.Add(container); Children.Add(container);
                        }
                        catch { _containers.Remove(container); Children.Remove(container); DrawingTree.SetTemplateOwner(container, null); container.Dispose(); throw; }
                    }
                }
                SynchronizeContainers(); InvalidateMeasure();
                if (++passes > 16 && _pending) throw new InvalidOperationException("Segmented items did not settle.");
            } while (_pending && !IsDisposed);
        }
        finally { _synchronizing = false; }
    }
    public void SynchronizeContainers()
    {
        if (_context?.IsActive != true) return;
        foreach (var container in _containers.ToArray())
        {
            if (IsDisposed || _context?.IsActive != true || container.IsDisposed) break;
            container.SynchronizeSelection(_context.IsSelected(container.ItemIndex));
            container.IsEnabled = container.Item is not DrawingSegmentedOption { IsEnabled: false } && container.Item is not IDrawingElement { IsInputEnabled: false };
            container.Size = Owner?.Size ?? SegmentedSize.Medium; container.IsRound = Owner?.IsRound == true;
        }
        InvalidateArrange();
    }
    public void RefreshItems() { _template = null; Synchronize(); }
    public void ScrollIntoView(int index) { }
    public IDrawingSemanticSelectionItemElement? GetSemanticItem(int index) => index >= 0 && index < _containers.Count ? _containers[index] : null;
    protected override Size MeasureOverride(Size constraint)
    {
        var horizontal = Owner?.Orientation != Orientation.Vertical; double main = 0, cross = 0;
        foreach (var container in _containers)
        {
            container.Measure(horizontal ? double.PositiveInfinity : constraint.Width, horizontal ? constraint.Height : double.PositiveInfinity);
            main += horizontal ? container.DesiredSize.Width : container.DesiredSize.Height;
            cross = Math.Max(cross, horizontal ? container.DesiredSize.Height : container.DesiredSize.Width);
        }
        var width = horizontal ? Owner?.IsBlock == true && !double.IsInfinity(constraint.Width) ? constraint.Width : main : cross;
        return new Size(Math.Min(constraint.Width, width), Math.Min(constraint.Height, horizontal ? cross : main));
    }
    protected override void ArrangeOverride(Size size)
    {
        var horizontal = Owner?.Orientation != Orientation.Vertical;
        var equalWidth = horizontal && Owner?.IsBlock == true;
        var naturalWidth = horizontal && !equalWidth ? _containers.Sum(container => container.DesiredSize.Width) : 0d;
        var widthScale = naturalWidth > size.Width ? size.Width / naturalWidth : 1d;
        var offset = 0d;
        foreach (var container in _containers)
        {
            var extent = horizontal
                ? equalWidth ? size.Width / _containers.Count : container.DesiredSize.Width * widthScale
                : container.DesiredSize.Height;
            container.Arrange(horizontal ? new Rect(offset, 0, extent, size.Height) : new Rect(0, offset, size.Width, extent)); offset += extent;
        }
        Rect? bounds = _containers.FirstOrDefault(container => container.IsSelected)?.LayoutRect;
        foreach (var child in Children.OfType<DrawingElement>())
            if (GetIsSelectionIndicator(child)) DrawingFlowLayout.ArrangePhysical(child, bounds ?? new Rect(0, 0, 0, 0));
        if (Nullable.Equals(SelectedBounds, bounds)) return;
        SelectedBounds = bounds; SelectedBoundsChanged?.Invoke(this, EventArgs.Empty);
    }
    private void ClearContainers()
    {
        var retired = _containers.ToArray(); _containers.Clear();
        var cleanup = new DrawingNotificationBatch();
        foreach (var container in retired) { cleanup.Run(() => Children.Remove(container)); cleanup.Run(() => DrawingTree.SetTemplateOwner(container, null)); cleanup.Dispose(container); }
        cleanup.ThrowIfAny();
    }
    private void Detach()
    {
        if (_notifications is not null) _notifications.PropertyChanged -= OwnerChanged;
        _notifications = null; _context = null; _template = null;
        ClearContainers(); SelectedBounds = null; SelectedBoundsChanged?.Invoke(this, EventArgs.Empty);
    }
    protected override void OnDispose() { Detach(); SelectedBoundsChanged = null; base.OnDispose(); }
}
