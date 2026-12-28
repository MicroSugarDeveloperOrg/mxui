using System.Collections.Specialized;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

internal sealed class RenderSamplePresenterLease(Action retire) : IDisposable
{
    private Action? _retire = retire;
    public void Dispose() { var action = _retire; _retire = null; action?.Invoke(); }
}

/// <summary>Independent viewport, reusing only the public row-generation helper and ordinary scrolling.</summary>
public class RenderSampleListPresenter : DrawingScrollViewer, IDrawingListBoxPresenter
{
    private IDrawingListBoxPresentationContext? _context;
    public IDisposable Attach(IDrawingListBoxPresentationContext context)
    {
        if (_context is not null) throw new InvalidOperationException("Already attached.");
        _context = context;
        DrawingListBoxItems? rows = null;
        var lease = new RenderSamplePresenterLease(() =>
        { _context = null; rows = null; if (!IsDisposed) Items = null; });
        try
        {
            rows = new DrawingListBoxItems(context) { ContainerRecycleLimit = 32 };
            context.OwnGeneratedElement(rows); ItemExtent = context.ItemExtent; rows.Synchronize(); Items = rows;
            return lease;
        }
        catch { lease.Dispose(); throw; }
    }
    public void Synchronize()
    { if (!IsDisposed && _context is { IsActive: true } context && Items is DrawingListBoxItems rows) { ItemExtent = context.ItemExtent; rows.Synchronize(); } }
    public void SynchronizeContainers() { if (!IsDisposed && Items is DrawingListBoxItems rows) rows.SynchronizeSelection(); }
    public void RefreshItems() { if (!IsDisposed) { Items?.RefreshItems(); RefreshViewport(); } }
    public void ScrollIntoView(int index)
    {
        if (IsDisposed || _context is not { IsActive: true } || Items is not { } rows) return;
        var bounds = rows.GetItemBounds(index);
        if (bounds.Top < VerticalOffset) ScrollTo(bounds.Top);
        else if (bounds.Bottom > VerticalOffset + ViewportHeight) ScrollTo(Math.Max(0, bounds.Bottom - ViewportHeight));
    }
    public IDrawingSemanticSelectionItemElement? GetSemanticItem(int index)
    {
        if (IsDisposed || _context is not { IsActive: true }) return null;
        ScrollIntoView(index); UpdateLayout();
        return Items?.ItemContainers.OfType<IDrawingSemanticSelectionItemElement>().FirstOrDefault(row => row.SemanticItemIndex == index);
    }
    protected override Size MeasureOverride(Size constraint) => base.MeasureOverride(new Size(constraint.Width,
        _context is { IsActive: true, Height: > 0 } context ? Math.Min(constraint.Height, context.Height) : constraint.Height));
    protected override void OnDispose() { _context = null; base.OnDispose(); }
}

/// <summary>Independent borrowed menu host; menu nodes still handle commands and navigation.</summary>
public class RenderSampleMenuPresenter : DrawingStack, IDrawingMenuPresenter
{
    private readonly DrawingBorrowedItemsPresentation _items;
    private IDrawingMenuPresentationContext? _context;
    public RenderSampleMenuPresenter() : base(DrawingChildRelationship.Visual) => _items = new(this);
    public bool IsBorrowedChild(IDrawingElement child) => _items.IsBorrowedChild(child);
    public void PresentItems(IReadOnlyList<IDrawingElement> items) => _items.PresentItems(items);
    public void EnsureVisible(IDrawingElement item) { } // This compact example has no clipped overflow viewport.
    private void Changed(object? sender, EventArgs args)
    { if (!IsDisposed && _context is { IsActive: true } context) PresentItems(context.Items); }
    public IDisposable Attach(IDrawingMenuPresentationContext context)
    {
        if (_context is not null) throw new InvalidOperationException("Already attached.");
        _context = context;
        var lease = new RenderSamplePresenterLease(() => { _context = null; context.Changed -= Changed; PresentItems(Array.Empty<IDrawingElement>()); });
        try { context.Changed += Changed; Orientation = context.Orientation; Changed(context, EventArgs.Empty); return lease; }
        catch { lease.Dispose(); throw; }
    }
    protected override void OnDispose()
    { var context = _context; _context = null; if (context is not null) context.Changed -= Changed; try { _items.Dispose(); } finally { base.OnDispose(); } }
}

/// <summary>Small independent tab strip for string headers. Deliberately rebuilds only this small demonstration.</summary>
public class RenderSampleTabPresenter : DrawingStack, IDrawingTabStripPresenter
{
    private IDrawingTabPresentationContext? _context;
    public double ScrollOffset => 0;
    public void ScrollBy(double delta) { } // No clipped strip in this compact example.
    public void RecordSourceChange(NotifyCollectionChangedEventArgs change) { }
    public void SynchronizeLayout() => Orientation = _context?.TabStripPlacement is Dock.Left or Dock.Right ? Orientation.Vertical : Orientation.Horizontal;
    public void SynchronizeCloseButtons() => RefreshHeaders();
    public void RefreshPresentation(object? item = null) => RefreshHeaders();
    public void SynchronizeSelection()
    { foreach (var header in Children.OfType<Header>()) header.IsChecked = header.Index == _context?.SelectedIndex; }
    public int HitTestItem(Point position) => Children.ToList().FindIndex(child => child.LayoutRect.Contains(position.X, position.Y));
    public IDrawingSemanticSelectionItemElement? GetSemanticItem(int index) => Children.OfType<Header>().FirstOrDefault(header => header.Index == index);
    public IDisposable Attach(IDrawingTabPresentationContext context)
    {
        if (_context is not null) throw new InvalidOperationException("Already attached.");
        _context = context; var lease = new RenderSamplePresenterLease(() => { _context = null; ClearHeaders(); });
        try { RefreshHeaders(); return lease; } catch { lease.Dispose(); throw; }
    }
    private void ClearHeaders() { Children.Clear(); }
    public void RefreshHeaders()
    {
        if (IsDisposed || _context is not { IsActive: true } context) return;
        ClearHeaders(); SynchronizeLayout();
        var index = 0;
        foreach (var item in context.Items)
        {
            var header = new Header(context, index++) { Content = item?.ToString(), Height = 36 };
            header.Click += (_, _) => { if (context.IsActive && ReferenceEquals(header.VisualParent, this)) context.Select(header.Index); };
            header.KeyDown += (_, args) => { if (context.IsActive && !args.Handled) context.HandleKey(args); };
            Children.Add(header);
            if (!context.IsActive || IsDisposed) { return; }
        }
        SynchronizeSelection();
    }
    private sealed class Header(IDrawingTabPresentationContext context, int index) : DrawingToggleButton, IDrawingSemanticSelectionItemElement
    {
        internal int Index => index;
        public override DrawingSemanticRole SemanticRole => DrawingSemanticRole.TabItem;
        public IDrawingSemanticSelectionElement? SemanticSelectionOwner => context.SelectionOwner;
        public int SemanticItemIndex => index;
        public bool SemanticIsSelected => context.IsActive && context.SelectedIndex == index;
        public bool SelectSemantic(bool selected, bool addToSelection = false) => context.SelectSemanticIndex(index, selected, addToSelection);
        public override bool InvokeSemantic() => SelectSemantic(true);
        protected override void Toggle() { }
    }
    protected override void OnDispose() { _context = null; base.OnDispose(); }
}

/// <summary>Independent compact seven-day calendar: alternate presentation, same date selection authority.</summary>
public class RenderSampleCalendarPresenter : DrawingWrapPanel, IDrawingCalendarPresenter
{
    private IDrawingCalendarPresentationContext? _context;
    public IDisposable Attach(IDrawingCalendarPresentationContext context)
    {
        if (_context is not null) throw new InvalidOperationException("Already attached.");
        _context = context; var lease = new RenderSamplePresenterLease(() => { _context = null; ClearDays(); });
        try { Refresh(); return lease; } catch { lease.Dispose(); throw; }
    }
    private void ClearDays() { Children.Clear(); }
    public void Refresh()
    {
        if (IsDisposed || _context is not { IsActive: true } context) return;
        ClearDays();
        var month = new DateTime(context.DisplayDate.Year, context.DisplayDate.Month, 1);
        for (var i = 0; i < 7; i++)
        {
            var date = month.AddDays(i);
            var day = new DrawingToggleButton { Content = date.ToString("ddd dd", context.Culture), Width = 100,
                Height = 36, IsEnabled = context.CanSelect(date), IsChecked = context.IsDateSelected(date) };
            day.Click += (_, _) => { if (context.IsActive && ReferenceEquals(day.VisualParent, this)) context.SelectDateGesture(date, false); };
            day.KeyDown += (_, args) => { if (context.IsActive && !args.Handled) context.HandleKey(args); };
            Children.Add(day);
            if (!context.IsActive || IsDisposed) { return; }
        }
    }
    protected override void OnDispose() { _context = null; base.OnDispose(); }
}

/// <summary>Independent text painter, not an editor; state/IME/selection stay on DrawingTextBox.</summary>
public class RenderSampleTextPresenter : DrawingElement, IDrawingTextBoxPresenter
{
    private IDrawingTextBoxPresentationContext? _context;
    public RenderSampleTextPresenter() => IsHitTestVisible = false;
    public IDisposable Attach(IDrawingTextBoxPresentationContext context)
    {
        if (_context is not null) throw new InvalidOperationException("Already attached.");
        _context = context; return new RenderSamplePresenterLease(() => _context = null);
    }
    protected override void OnDraw(IDrawingContext drawing) => _context?.Present(this, drawing, frame =>
    {
        DrawingTextBoxPainting.Paint(drawing, frame);
        // A presentation-only accent; it neither edits Text nor replaces the measured layout.
        drawing.DrawLine(new Point(frame.Clip.Left, frame.Clip.Bottom - 1), new Point(frame.Clip.Right, frame.Clip.Bottom - 1),
            MicroSugar.Mxui.Media.Color.FromArgb(255, 22, 119, 255));
    });
    protected override void OnDispose() { _context = null; base.OnDispose(); }
}
