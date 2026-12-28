using MicroSugar.Mxui.Input;
using System.Collections.Specialized;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Template part that owns generated header buttons, never the tab data or page content.</summary>
public class DrawingTabStripPresenter : DrawingStack, IDrawingTabStripPresenter
{
    public static readonly RoutedCommand ScrollWheelCommand = new("ScrollWheel", typeof(DrawingTabStripPresenter));
    static DrawingTabStripPresenter()
    {
        InputDefaults.Register(typeof(DrawingTabStripPresenter), static () => new[] { new PointerBinding
        {
            Gesture = new PointerGesture(PointerGestureAction.Wheel, modifiers: null, devices: PointerGestureDevices.All),
            Command = ScrollWheelCommand
        } });
        CommandManager.RegisterClassCommandBinding(typeof(DrawingTabStripPresenter), new CommandBinding(ScrollWheelCommand,
            static (_, e) =>
            {
                e.Handled = false;
                if (e.Pointer is not { } pointer) return;
                ((DrawingTabStripPresenter)e.Source).Wheel(pointer);
                e.Handled = pointer.Handled;
            }));
    }

    private IDrawingTabPresentationContext? _owner;
    private readonly List<DrawingTabHeader> _headers = new();
    private double _extent;
    public double ScrollOffset { get; private set; }
    public DrawingTabStripPresenter()
    {
        ClipToBounds = true;
    }

    private void Wheel(PointerEventArgs args)
    {
        if (args.Handled) return;
        var old = ScrollOffset;
        var dx = args.DeltaX ?? 0;
        ScrollBy(-(dx != 0 ? dx : args.DeltaY ?? 0));
        if (old != ScrollOffset) args.Handled = true;
    }

    public void ScrollBy(double delta)
    {
        if (!DrawingRangeBase.Finite(delta)) throw new ArgumentOutOfRangeException(nameof(delta));
        SetScrollOffset(ScrollOffset + delta);
    }
    private void SetScrollOffset(double value)
    {
        value = Math.Max(0, Math.Min(value, Math.Max(0, _extent - (Orientation == Orientation.Horizontal ? LayoutRect.Width : LayoutRect.Height))));
        if (value == ScrollOffset) return;
        ScrollOffset = value; InvalidateArrange();
    }
    protected override Size MeasureOverride(Size constraint)
    {
        var size = base.MeasureOverride(constraint);
        _extent = _headers.Sum(h => Orientation == Orientation.Horizontal ? h.DesiredSize.Width : h.DesiredSize.Height) + Math.Max(0, _headers.Count - 1) * Spacing;
        return size;
    }
    protected override void ArrangeOverride(Size size)
    {
        base.ArrangeOverride(size); SetScrollOffset(ScrollOffset);
        if (_owner?.SelectedIndex is int selected && selected >= 0 && selected < _headers.Count)
        {
            var bounds = DrawingFlowLayout.ConvertSlot(this, _headers[selected].LayoutRect);
            var horizontal = Orientation == Orientation.Horizontal;
            var start = horizontal ? bounds.Left : bounds.Top; var end = horizontal ? bounds.Right : bounds.Bottom;
            var viewport = horizontal ? size.Width : size.Height;
            // Only a selection change requests reveal; ordinary wheel scrolling may hide the selection.
            if (_revealSelection) SetScrollOffset(start < ScrollOffset ? start : end > ScrollOffset + viewport ? end - viewport : ScrollOffset);
        }
        _revealSelection = false;
        foreach (var header in _headers)
        {
            var bounds = DrawingFlowLayout.ConvertSlot(this, header.LayoutRect);
            header.Arrange(bounds.Offset(Orientation == Orientation.Horizontal ? -ScrollOffset : 0, Orientation == Orientation.Vertical ? -ScrollOffset : 0));
        }
    }
    private bool _revealSelection;
    private DrawingTabHeader? _selectedHeader;
    private int _selectedIndex = -1;
    private bool _refreshingHeaders, _headersPending;
    private bool _sourceChangePending;
    private List<DrawingTabHeader?>? _occurrences;
    private readonly List<DrawingTabHeader> _removedOccurrences = new();
    public void RecordSourceChange(NotifyCollectionChangedEventArgs change)
    {
        _sourceChangePending = true;
        if (_refreshingHeaders)
        {
            // User template/lifecycle callbacks may change the source while a partial
            // header tree is being committed. Reconcile its settled identity next pass.
            _occurrences = null; _removedOccurrences.Clear(); _headersPending = true; return;
        }
        var slots = _occurrences ??= _headers.Cast<DrawingTabHeader?>().ToList();
        var oldCount = change.OldItems?.Count ?? 0;
        var newCount = change.NewItems?.Count ?? 0;
        var old = change.OldStartingIndex; var next = change.NewStartingIndex;
        switch (change.Action)
        {
            case NotifyCollectionChangedAction.Add when next >= 0 && next <= slots.Count:
                for (var i = 0; i < newCount; i++)
                {
                    var reused = _removedOccurrences.FindIndex(header => HeaderItemComparer.Instance.Equals(header.SourceItem ?? NullItem, change.NewItems![i] ?? NullItem));
                    slots.Insert(next + i, reused >= 0 ? _removedOccurrences[reused] : null);
                    if (reused >= 0) _removedOccurrences.RemoveAt(reused);
                }
                break;
            case NotifyCollectionChangedAction.Remove when old >= 0 && old + oldCount <= slots.Count:
                _removedOccurrences.AddRange(slots.GetRange(old, oldCount).OfType<DrawingTabHeader>());
                slots.RemoveRange(old, oldCount); break;
            case NotifyCollectionChangedAction.Replace when old >= 0 && old == next && old + oldCount <= slots.Count:
                slots.RemoveRange(old, oldCount); slots.InsertRange(old, Enumerable.Repeat<DrawingTabHeader?>(null, newCount)); break;
            case NotifyCollectionChangedAction.Move when oldCount == newCount && old >= 0 && next >= 0 && old + oldCount <= slots.Count && next + oldCount <= slots.Count:
                var moved = slots.GetRange(old, oldCount); slots.RemoveRange(old, oldCount); slots.InsertRange(next, moved); break;
            default: _occurrences = null; _removedOccurrences.Clear(); break; // Reset has no reliable occurrence mapping.
        }
    }
    public IDisposable Attach(IDrawingTabPresentationContext owner)
    {
        if (owner is null) throw new ArgumentNullException(nameof(owner));
        if (IsDisposed || !owner.IsActive) throw new ObjectDisposedException(nameof(DrawingTabStripPresenter));
        if (_owner is not null) throw new InvalidOperationException("Presenter is already attached.");
        _owner = owner; var lease = new Attachment(this, owner);
        try { RefreshHeaders(); return lease; }
        catch (Exception error)
        { var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => throw error); cleanup.Run(lease.Dispose); cleanup.ThrowIfAny(); throw; }
    }
    private sealed class Attachment(DrawingTabStripPresenter presenter, IDrawingTabPresentationContext context) : IDisposable
    {
        private DrawingTabStripPresenter? _presenter = presenter;
        public void Dispose()
        { var current = _presenter; _presenter = null; if (current is not null && ReferenceEquals(current._owner, context)) current.Detach(); }
    }
    public int HitTestItem(Point position) => _headers.FindIndex(header => header.LayoutRect.Contains(position.X, position.Y));
    public IDrawingSemanticSelectionItemElement? GetSemanticItem(int index) =>
        !_sourceChangePending && _owner is { IsActive: true } && index >= 0 && index < _headers.Count ? _headers[index] : null;
    internal void Detach()
    {
        var old = _headers.ToArray(); _headers.Clear(); _owner = null;
        _selectedHeader = null; _selectedIndex = -1;
        _occurrences = null;
        _removedOccurrences.Clear();
        _sourceChangePending = false;
        var cleanup = new DrawingNotificationBatch();
        foreach (var header in old) cleanup.Run(header.Dispose);
        cleanup.Run(Children.Clear); cleanup.ThrowIfAny();
    }
    public void SynchronizeLayout()
    { if (_owner is not null) Orientation = _owner.TabStripPlacement is Dock.Left or Dock.Right ? Orientation.Vertical : Orientation.Horizontal; }
    public void SynchronizeCloseButtons()
    {
        if (_owner is not { } owner) return;
        using var update = DrawingUpdates.Begin(this);
        foreach (var header in _headers.ToArray())
            if (!header.IsDisposed && header.IsCloseButtonVisible != owner.IsTabCloseEnabled) header.IsCloseButtonVisible = owner.IsTabCloseEnabled;
    }
    public void RefreshPresentation(object? item = null)
    {
        if (_owner is not { } owner) return;
        using var update = DrawingUpdates.Begin(this);
        foreach (var header in _headers.ToArray())
        {
            if (header.IsDisposed || item is not null && !ReferenceEquals(header.SourceItem, item)) continue;
            UpdateHeader(header, owner);
            header.RefreshPresentation();
        }
    }
    private static void UpdateHeader(DrawingTabHeader header, IDrawingTabPresentationContext owner)
    {
        var projected = owner.SelectionOwner is IDrawingSemanticVirtualSelection source && source.TryGetSemanticVirtualItem(header.ItemIndex, out var item)
            ? item : (DrawingSemanticVirtualItem?)null;
        var enabled = projected?.IsEnabled ?? (header.SourceItem is not DrawingTabItem tab || tab.IsEnabled);
        var name = projected?.Name;
        if (string.IsNullOrEmpty(name)) name = (header.SourceItem is DrawingTabItem named ? named.Header : header.SourceItem) as string;
        if (header.IsCloseButtonVisible != owner.IsTabCloseEnabled) header.IsCloseButtonVisible = owner.IsTabCloseEnabled;
        if (header.IsEnabled != enabled) header.IsEnabled = enabled;
        var visible = header.SourceItem is not DrawingTabItem { IsVisible: false };
        if (header.IsVisible != visible) header.IsVisible = visible;
        if (header.AutomationName != name) header.AutomationName = name;
    }
    public void SynchronizeSelection()
    {
        if (_owner is null || _sourceChangePending) return;
        var selected = _owner.SelectedIndex;
        for (var i = 0; i < _headers.Count; i++)
        {
            if (_headers[i].IsChecked != (i == selected)) _headers[i].IsChecked = i == selected;
        }
        var header = selected >= 0 && selected < _headers.Count ? _headers[selected] : null;
        if (_selectedIndex == selected && ReferenceEquals(_selectedHeader, header)) return;
        _selectedIndex = selected; _selectedHeader = header;
        _revealSelection = true; InvalidateArrange();
    }
    public void RefreshHeaders()
    {
        if (IsDisposed || _owner is not { IsActive: true }) return;
        if (_refreshingHeaders) { _headersPending = true; return; }
        _refreshingHeaders = true;
        try
        {
            var passes = 0;
            do
            {
                _headersPending = false;
                RefreshHeadersCore();
                if (++passes > 16 && _headersPending) throw new InvalidOperationException("Tab headers did not settle after 16 updates.");
            } while (_headersPending && !IsDisposed);
        }
        finally { _refreshingHeaders = false; }
    }
    private void RefreshHeadersCore()
    {
        var owner = _owner;
        if (owner is not { IsActive: true } || IsDisposed) return;
        using var update = DrawingUpdates.Begin(this);
        var focused = _headers.FirstOrDefault(header => DrawingFocus.IsFocusWithin(header));
        SynchronizeLayout();
        var items = owner.Items.Cast<object?>().ToArray();
        var slots = _occurrences; _occurrences = null;
        _removedOccurrences.Clear();
        if (slots?.Count != items.Length) slots = null;
        Dictionary<object, Queue<DrawingTabHeader>>? available = null;
        if (slots is null)
        {
            available = new(HeaderItemComparer.Instance);
            foreach (var old in _headers)
            {
                var key = old.SourceItem ?? NullItem;
                if (!available.TryGetValue(key, out var occurrences)) available.Add(key, occurrences = new());
                occurrences.Enqueue(old);
            }
        }
        var next = new List<DrawingTabHeader>(items.Length);
        var created = new List<DrawingTabHeader>();
        try
        {
            for (var i = 0; i < items.Length; i++)
            {
                DrawingTabHeader header;
                if (slots is not null && slots[i] is { } mapped && HeaderItemComparer.Instance.Equals(mapped.SourceItem ?? NullItem, items[i] ?? NullItem))
                    header = mapped;
                else if (available is not null && available.TryGetValue(items[i] ?? NullItem, out var occurrences) && occurrences.Count > 0)
                    header = occurrences.Dequeue();
                else
                {
                    header = new DrawingTabHeader(owner, items[i]);
                    created.Add(header);
                    header.Click += (_, _) =>
                    { if (!!owner.IsActive && ReferenceEquals(header.VisualParent, this)) owner.Select(header.ItemIndex); };
                    header.KeyDown += (_, e) =>
                    {
                        if (e.Handled || e.IsComposing || !owner.IsActive || !ReferenceEquals(header.VisualParent, this)) return;
                        owner.HandleKey(e);
                        var focusSelection = e.Handled;
                        if (focusSelection && owner.SelectedIndex >= 0 && owner.SelectedIndex < _headers.Count) _headers[owner.SelectedIndex].Focus();
                    };
                }
                header.ItemIndex = i;
                UpdateHeader(header, owner);
                if (IsDisposed || !owner.IsActive || !ReferenceEquals(_owner, owner)) return;
                next.Add(header);
            }
            var retained = new HashSet<DrawingTabHeader>(next);
            foreach (var old in _headers.ToArray())
                if (!retained.Contains(old))
                {
                    _headers.Remove(old);
                    var cleanup = new DrawingNotificationBatch();
                    cleanup.Run(old.Dispose); cleanup.Run(() => Children.Remove(old)); cleanup.ThrowIfAny();
                    if (IsDisposed || !owner.IsActive || !ReferenceEquals(_owner, owner)) return;
                }
            for (var i = 0; i < next.Count; i++)
            {
                var header = next[i];
                if (header.VisualParent is null) Children.Insert(i, header);
                else if (!ReferenceEquals(Children[i], header)) DrawingTree.MoveVisual(header, Children, i);
                if (IsDisposed || !owner.IsActive || !ReferenceEquals(_owner, owner)) return;
            }
            _headers.Clear(); _headers.AddRange(next);
            if (!_headersPending) _sourceChangePending = false;
            SynchronizeSelection();
            if (focused is not null && !retained.Contains(focused) && owner.SelectedIndex >= 0 && owner.SelectedIndex < _headers.Count)
                _headers[owner.SelectedIndex].Focus();
        }
        finally
        {
            foreach (var header in created)
                if (header.VisualParent is null && !header.IsDisposed) header.Dispose();
        }
    }
    private static readonly object NullItem = new();
    private sealed class HeaderItemComparer : IEqualityComparer<object>
    {
        internal static readonly HeaderItemComparer Instance = new();
        public new bool Equals(object? left, object? right) => ReferenceEquals(left, right) ||
            left is not null && right is not null && left.GetType().IsValueType && left.Equals(right);
        public int GetHashCode(object value) => value.GetType().IsValueType ? value.GetHashCode() : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value);
    }
    protected override void OnDispose() { var cleanup = new DrawingNotificationBatch(); cleanup.Run(Detach); cleanup.Run(base.OnDispose); cleanup.ThrowIfAny(); }
}

/// <summary>A generated tab header. The theme defines its appearance; the owning selector defines activation.</summary>
[DrawingPseudoClasses("selected")]
[DrawingTemplatePart("PART_CloseButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
public partial class DrawingTabHeader : DrawingToggleButton, IDrawingDragCaptureElement, IDrawingTabStop
{
    /// <summary>:selected mirrors :checked, matching the standard XAML TabItem state name.</summary>
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        if (IsChecked == true) yield return "selected";
    }
    bool IDrawingTabStop.IsTabStop => IsTabStop && (_owner is null || _owner.SelectedIndex == ItemIndex);
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingTabHeader);
    private readonly IDrawingTabPresentationContext? _owner;
    private readonly object? _item;
    internal object? SourceItem => _item;
    internal int ItemIndex { get; set; } = -1;
    public static readonly MicroSugar.Mxui.Data.BindableProperty<DrawingTabHeader, bool> IsCloseButtonVisibleProperty =
        MicroSugar.Mxui.Data.BindableProperty<DrawingTabHeader, bool>.Create(nameof(IsCloseButtonVisible), false);
    public bool IsCloseButtonVisible { get => GetValue(IsCloseButtonVisibleProperty); set => SetValue(IsCloseButtonVisibleProperty, value); }
    private DrawingButton? _close;
    private int? _pointer;
    private Point _start;
    public bool IsPointerDragging { get; private set; }
    static DrawingTabHeader() => DrawingControlDrag.Register<DrawingTabHeader>(PointerGestureDevices.Mouse);

    private DrawingControlDrag? _dragGesture;
    public DrawingTabHeader()
    {
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerPressed, (_, args) =>
        {
            if (_owner?.IsTabReorderEnabled != true || _pointer is not null ||
                !DrawingInputOwnership.BelongsTo(args.OriginalSource, this) || VisualParent is null || args.GetPosition(VisualParent) is not Point p ||
                (_dragGesture = DrawingControlDrag.Begin(this, args.Pointer)) is null) return;
            _pointer = args.Pointer.PointerId ?? 0; _start = p;
        });
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerMoved, (_, args) =>
        {
            if (_pointer != (args.Pointer.PointerId ?? 0) || VisualParent is null || args.GetPosition(VisualParent) is not Point p) return;
            if (Math.Abs(p.X - _start.X) + Math.Abs(p.Y - _start.Y) >= 8) { IsPointerDragging = true; CancelInteraction(); }
        });
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerReleased, (_, args) =>
        {
            if (_pointer != (args.Pointer.PointerId ?? 0) || _dragGesture?.End(args.Pointer) != true) return;
            var dragging = IsPointerDragging; _pointer = null;
            try
            {
                if (dragging && _owner is { IsActive: true } owner && VisualParent is IDrawingTabStripPresenter strip && args.GetPosition(strip) is Point p)
                {
                    var target = strip.HitTestItem(p);
                    if (target >= 0) owner.MoveTab(ItemIndex, target);
                }
            }
            finally { IsPointerDragging = false; }
        }, handledEventsToo: true);
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerCancelled, (_, _) => { _pointer = null; IsPointerDragging = false; }, handledEventsToo: true);
        Unloaded += (_, _) => { _pointer = null; IsPointerDragging = false; };
        Interactions.Changed += (_, _) => { _pointer = null; IsPointerDragging = false; };
    }
    internal DrawingTabHeader(IDrawingTabPresentationContext owner, object? item) : this()
    {
        _owner = owner; _item = item; AutomationName = (item is DrawingTabItem tab ? tab.Header : item) as string;
        if (item is DrawingTabItem tabItem) AttachItemIcon(tabItem);
    }
    private bool IsCloseSource(IDrawingElement? source)
    { for (var node = source; node is not null && !ReferenceEquals(node, this); node = node.VisualParent) if (ReferenceEquals(node, _close)) return true; return false; }
    private void CloseClicked(object? sender, ClickEventArgs e) { if (_owner is { IsActive: true } owner && VisualParent is IDrawingTabStripPresenter) owner.CloseTab(ItemIndex); }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    { base.OnApplyTemplate(e); _close = e.NameScope.Find<DrawingButton>("PART_CloseButton"); if (_close is not null) _close.Click += CloseClicked; }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    { if (_close is not null) _close.Click -= CloseClicked; _close = null; _pointer = null; IsPointerDragging = false; base.OnTemplateRemoving(e); }
    internal override object? PresentationContent => _owner is null ? base.PresentationContent :
        _item is DrawingTabItem tab && (tab.HeaderTemplate is not null || _owner.HeaderTemplate is not null || _owner.ItemTemplate is null) ? tab.Header : _item;
    internal override IDrawingDataTemplate? PresentationTemplate => _owner is null ? base.PresentationTemplate :
        _item is DrawingTabItem tab ? tab.HeaderTemplate ?? _owner.HeaderTemplate ?? _owner.ItemTemplate : _owner.HeaderTemplate ?? _owner.ItemTemplate;
    internal override bool IsPresentationBorrowedData => _owner is not null && (_item is not DrawingTabItem tab ||
        tab.HeaderTemplate is null && _owner.HeaderTemplate is null && _owner.ItemTemplate is not null);
    protected override void Toggle() { } // Selection is committed by the owning TabControl, not a transient toggle.
}
