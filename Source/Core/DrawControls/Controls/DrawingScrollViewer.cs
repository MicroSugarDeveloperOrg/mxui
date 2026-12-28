using MicroSugar.Mxui.Input;

using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// A drawing scroll host for borrowed content or one virtualizing items control. It clips the viewport,
/// handles unconsumed bubbled wheel input, and exposes effective scrolling state within the drawing tree.
/// </summary>
/// <remarks>Templated with the standard XAML ScrollViewer structure: <c>PART_ContentPresenter</c> (<see cref="DrawingScrollContentPresenter"/>)
/// is the viewport; <c>PART_VerticalScrollBar</c>/<c>PART_HorizontalScrollBar</c> are optional chrome. Without a theme the
/// built-in template overlays both scrollbars on the viewport.</remarks>
[MicroSugar.Mxui.Markup.ContentProperty(nameof(Content))]
[DrawingTemplatePart("PART_ContentPresenter", typeof(DrawingScrollContentPresenter), DrawingTemplatePartRequirement.Required)]
[DrawingTemplatePart("PART_VerticalScrollBar", typeof(DrawingScrollBar), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_HorizontalScrollBar", typeof(DrawingScrollBar), DrawingTemplatePartRequirement.Optional)]
public partial class DrawingScrollViewer : DrawingTemplatedControl, IDrawingContentScrollViewer, IDrawingContentRegionScrollViewer, IDrawingScrollBarHost, IDrawingScrollInteraction, IDrawingDragCaptureElement
{
    private static readonly DrawingTemplatePart[] Parts =
    [
        DrawingTemplatePart.Create<DrawingScrollContentPresenter>("PART_ContentPresenter", DrawingTemplatePartRequirement.Required),
        DrawingTemplatePart.Create<DrawingScrollBar>("PART_VerticalScrollBar"),
        DrawingTemplatePart.Create<DrawingScrollBar>("PART_HorizontalScrollBar"),
    ];
    public override IReadOnlyList<DrawingTemplatePart> TemplateParts => Parts;

    /// <summary>Built-in template used when no theme supplies one: the viewport fills the control and the
    /// scrollbars overlay its right and bottom edges (the auto-hide chrome of the previous fixed layout).</summary>
    public static DrawingControlTemplate DefaultTemplate { get; } = new(static _ =>
    {
        var grid = new DrawingGrid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star(1) }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star(1) }); grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(new DrawingScrollContentPresenter());
        grid.Children.Add(new DrawingScrollBar { Orientation = Orientation.Vertical });
        grid.Children.Add(new DrawingScrollBar());
        return grid;
    }, static context =>
    {
        var grid = (DrawingGrid)context.Root;
        var presenter = (DrawingElement)grid.Children[0]; var vertical = (DrawingElement)grid.Children[1]; var horizontal = (DrawingElement)grid.Children[2];
        context.RegisterName("PART_ContentPresenter", presenter);
        context.RegisterName("PART_VerticalScrollBar", vertical);
        context.RegisterName("PART_HorizontalScrollBar", horizontal);
        context.Set(presenter, DrawingGrid.RowSpanProperty, 2); context.Set(presenter, DrawingGrid.ColumnSpanProperty, 2);
        context.Set(vertical, DrawingGrid.ColumnProperty, 1);
        context.Set(horizontal, DrawingGrid.RowProperty, 1);
        foreach (var bar in new[] { vertical, horizontal })
        {
            context.Set(bar, IsVisibleProperty, false);
            context.Set(bar, MinWidthProperty, 0d); context.Set(bar, MinHeightProperty, 0d);
        }
        context.Set(vertical, HeightProperty, double.NaN); context.Bind(vertical, WidthProperty, ScrollBarThicknessProperty!);
        context.Set(horizontal, WidthProperty, double.NaN); context.Bind(horizontal, HeightProperty, ScrollBarThicknessProperty!);
    }, typeof(DrawingScrollViewer), Array.Empty<string>()); // Complete dependency set: hot reload of app assemblies never rebuilds it.

    public static readonly RoutedCommand ScrollWheelCommand = new("ScrollWheel", typeof(DrawingScrollViewer));
    public static readonly RoutedCommand MoveLeftCommand = new("MoveLeft", typeof(DrawingScrollViewer));
    public static readonly RoutedCommand MoveRightCommand = new("MoveRight", typeof(DrawingScrollViewer));
    public static readonly RoutedCommand MoveUpCommand = new("MoveUp", typeof(DrawingScrollViewer));
    public static readonly RoutedCommand MoveDownCommand = new("MoveDown", typeof(DrawingScrollViewer));
    public static readonly RoutedCommand PageDownCommand = new("PageDown", typeof(DrawingScrollViewer));
    public static readonly RoutedCommand PageUpCommand = new("PageUp", typeof(DrawingScrollViewer));
    public static readonly RoutedCommand MoveFirstCommand = new("MoveFirst", typeof(DrawingScrollViewer));
    public static readonly RoutedCommand MoveLastCommand = new("MoveLast", typeof(DrawingScrollViewer));

    static DrawingScrollViewer()
    {
        TemplateProperty.OverrideMetadata<DrawingScrollViewer, IDrawingTemplate?>(DefaultTemplate);
        ControlKeyMap.RegisterWithBindings<DrawingScrollViewer>(
            static (owner, input, target, action) => owner.ScrollKey(input, action),
            GestureModifiers.None,
            static () => new[] { new PointerBinding
            {
                Gesture = new PointerGesture(PointerGestureAction.Wheel, modifiers: null, devices: PointerGestureDevices.All),
                Command = ScrollWheelCommand
            } },
            (Key.Left, MoveLeftCommand),
            (Key.Right, MoveRightCommand),
            (Key.Up, MoveUpCommand),
            (Key.Down, MoveDownCommand),
            (Key.PageDown, PageDownCommand),
            (Key.PageUp, PageUpCommand),
            (Key.Home, MoveFirstCommand),
            (Key.End, MoveLastCommand));
        CommandManager.RegisterClassCommandBinding(typeof(DrawingScrollViewer),
            new CommandBinding(ScrollWheelCommand, static (_, e) =>
            {
                if (e.Pointer is not { } pointer) return;
                ((DrawingScrollViewer)e.Source).ScrollWheel(pointer);
                e.Handled = pointer.Handled;
            }));
    }


    private DrawingScrollContentPresenter? _presenter;
    /// <summary>The element whose bounds are the scrolling viewport: the template presenter, or the viewer before
    /// its template is applied.</summary>
    private DrawingElement Viewport => _presenter is { IsDisposed: false } presenter ? presenter : this;
    internal bool RequiresIntrinsicMeasure => _requiresIntrinsicMeasure;
    /// <summary>Whether the viewport (PART_ContentPresenter) stops content measure/arrange invalidations from
    /// reaching ancestors once it has a bounded size. Hosts that size to their content return false.</summary>
    protected internal virtual bool ContainsViewportInvalidation => true;
    // The viewer (not the presenter) is the containment boundary, so an explicit Measure/Arrange of the viewer
    // still reaches a dirty viewport, exactly as before templating.
    protected override bool ContainsChildMeasureInvalidation => ContainsViewportInvalidation && HasBoundedMeasureViewport && !_requiresIntrinsicMeasure;
    protected override bool ContainsChildArrangeInvalidation => ContainsViewportInvalidation && HasBoundedMeasureViewport;
    /// <summary>Viewport work runs in PART_ContentPresenter's layout; invalidate it (the request still bubbles here).</summary>
    private void InvalidateViewportMeasure() { if (_presenter is { IsDisposed: false } presenter) presenter.InvalidateMeasure(); else InvalidateMeasure(); }
    private void InvalidateViewportArrange() { if (_presenter is { IsDisposed: false } presenter) presenter.InvalidateArrange(); else InvalidateArrange(); }
    private DrawingVirtualizingItemsControl? _items;
    /// <summary>Items was assigned through Content (template child / XAML content).</summary>
    private bool _itemsAsContent;
    private IDrawingElement? _content;
    private Size _contentExtent;
    private double _horizontalOffset, _verticalOffset;
    private readonly IDisposable[] _touchHandlers;
    private int? _touch;
    private Point _touchStart, _touchLast;
    private bool _panning;
    public bool IsPointerDragging => _panning;
    private double _requestedOffset;
    private double _itemExtent = 20;
    private Func<int, double>? _itemExtentProvider;
    private IReadOnlyDictionary<int, double>? _sparseItemExtents;
    private int _overscan = 1;
    // Finite constraints (or explicit dimensions) define this host's desired size,
    // regardless of newly realized children's size. Keep their measurement local;
    // UpdateLayout still visits this dirty subtree and updates extent/clamping.
    // Auto-sized hosts and direct host property changes must still reach ancestors.
    // Auto tracks probe at infinity before their finite final pass. That final
    // constraint must not hide the content dependency from later invalidations.
    private bool _requiresIntrinsicMeasure;

    public DrawingScrollViewer()
    {
        ClipToBounds = true;
        ScrollChanged += (_, _) => SynchronizeScrollBars();
        _touchHandlers = new[]
        {
            DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerPressed, OnTouchPressed),
            DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerMoved, OnTouchMoved, handledEventsToo: true),
            DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerReleased, EndTouch, handledEventsToo: true),
            DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerCancelled, EndTouch, handledEventsToo: true)
        };
        LostFocus += (_, _) => { _touch = null; _panning = false; StopInertia(); };
        Unloaded += (_, _) => { CancelPendingViewport(); CancelViewportFocusReveal(); };
    }

    /// <summary>Ordinary borrowed content, mutually exclusive with Items. Its height is measured unbounded.</summary>
    /// <remarks>A <see cref="DrawingVirtualizingItemsControl"/> assigned here is presented through the virtualizing
    /// <see cref="Items"/> channel (and is then also returned by <see cref="Items"/>), so the standard template shape
    /// <c>&lt;ScrollViewer&gt;&lt;ItemsPresenter/&gt;&lt;/ScrollViewer&gt;</c> virtualizes, as in the standard structure.</remarks>
    public IDrawingElement? Content
    {
        get => _itemsAsContent ? _items : _content;
        set
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingScrollViewer));
            if (ReferenceEquals(Content, value)) return;
            if (value is DrawingVirtualizingItemsControl virtualizing)
            {
                if (_content is not null) Content = null;
                Items = virtualizing; _itemsAsContent = true;
                return;
            }
            if (_itemsAsContent) Items = null;
            using var update = DrawingUpdates.Begin(this);
            using var styles = DrawingStyles.BeginUpdate();
            CancelPendingViewport();
            StopInertia();
            if (value is not null && (_items is not null || value.IsDisposed || value.VisualParent is not null))
                throw new InvalidOperationException("Content must be detached and alive, and Items must be cleared first.");
            ValidateChild();
            if (_content is { } previous)
            { previous.Disposed -= ContentDisposed; Unhost(previous); LogicalOnlyChildren.Remove(previous); }
            _content = value;
            _contentExtent = default;
            _horizontalOffset = _verticalOffset = _requestedOffset = 0;
            if (value is not null) { LogicalOnlyChildren.Add(value); Host(value); value.Disposed += ContentDisposed; }
            InvalidateViewportMeasure();
            RaiseScrollChanged();
        }
    }

    private void ValidateChild()
    {
        IDrawingElement? child = _content ?? _items;
        // Collection disposal notifications can synchronously trigger hit-test/layout
        // before the content's later Disposed subscriber clears the borrowed slot.
        if (child?.IsDisposed == true) child = null;
        if (_presenter is not { IsDisposed: false } presenter) return; // Hosted when the template is applied.
        if (presenter.Children.Count(item => !item.IsDisposed) != (child is null ? 0 : 1) ||
            child is not null && !presenter.Children.Contains(child))
            throw new InvalidOperationException("The scroll viewer can have only its Content or Items child.");
    }

    /// <summary>Content and Items are presented by PART_ContentPresenter; before the template exists they wait.</summary>
    private void Host(IDrawingElement child)
    {
        // Content joins the visual tree immediately (as before templating): enclosing templates bind its
        // descendants and BringIntoView/focus may run before the first layout. The default template is built
        // once here; a theme or style template replaces it later only when one is actually set.
        if (_presenter is not { IsDisposed: false } && !IsDisposed) ApplyTemplate();
        if (_presenter is { IsDisposed: false } presenter && !presenter.Children.Contains(child)) presenter.Children.Add(child);
    }
    private void Unhost(IDrawingElement child)
    {
        if (_presenter is { IsDisposed: false } presenter && presenter.Children.Contains(child)) presenter.Children.Remove(child);
    }

    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _presenter = e.NameScope.Find<DrawingScrollContentPresenter>("PART_ContentPresenter");
        _presenter?.Attach(this, _content is { IsDisposed: false } ? _content : _items is { IsDisposed: false } ? _items : null);
        AttachScrollBars(e.NameScope.Find<DrawingScrollBar>("PART_VerticalScrollBar"), e.NameScope.Find<DrawingScrollBar>("PART_HorizontalScrollBar"));
        InvalidateViewportMeasure();
    }

    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        CancelPendingViewport();
        StopInertia();
        DetachScrollBars();
        _presenter?.Detach();
        _presenter = null;
        base.OnTemplateRemoving(e);
    }

    private void ContentDisposed(object? sender, EventArgs args)
    {
        if (!ReferenceEquals(sender, _content)) return;
        CancelPendingViewport();
        StopInertia();
        _content!.Disposed -= ContentDisposed;
        _content = null; _contentExtent = default;
        _horizontalOffset = _verticalOffset = _requestedOffset = 0;
        InvalidateViewportMeasure(); RaiseScrollChanged();
    }

    /// <summary>The child is borrowed; removing or disposing the host never disposes it.</summary>
    public DrawingVirtualizingItemsControl? Items
    {
        get => _items;
        set
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingScrollViewer));
            if (ReferenceEquals(_items, value)) return;
            _itemsAsContent = false;
            CancelPendingViewport();
            StopInertia();
            if (value is not null && _content is not null)
                throw new InvalidOperationException("Content must be cleared before setting Items.");
            if (value is not null && (value.IsDisposed || value.VisualParent is not null))
                throw new InvalidOperationException("The items control must be detached and alive.");
            ValidateChild();
            if (value is not null)
            {
                if (_itemExtentProvider is not null)
                    value.SetVariableViewport(_requestedOffset, ViewportHeight, _itemExtentProvider, _overscan);
                else if (_sparseItemExtents is not null)
                    value.SetSparseViewport(_requestedOffset, ViewportHeight, _itemExtent, _sparseItemExtents, _overscan);
                else
                    value.SetViewport(_requestedOffset, ViewportHeight, _itemExtent, _overscan);
            }
            if (_items is not null)
            {
                _items.ViewportChanged -= OnViewportChanged;
                _items.Disposed -= ItemsDisposed;
                Unhost(_items);
                LogicalOnlyChildren.Remove(_items);
            }
            _items = value;
            DrawingInputPolicyRevision.Invalidate();
            if (value is not null)
            {
                LogicalOnlyChildren.Add(value);
                Host(value);
                value.ViewportChanged += OnViewportChanged;
                value.Disposed += ItemsDisposed;
            }
            InvalidateViewportMeasure();
            SyncViewport();
            RaiseScrollChanged();
        }
    }

    // Vertical virtualized items use the item path (the list scrolls vertically only). A horizontal list and spatial
    // content use the two-dimensional viewport path.
    private DrawingVirtualizingItemsControl? VerticalItems => _items is { IsHorizontal: false } items ? items : null;
    private IDrawingSpatialViewport? Spatial => _content as IDrawingSpatialViewport ?? _items?.HorizontalViewport;
    private IDrawingElement? SpatialElement => _content is IDrawingSpatialViewport ? _content : _items is { IsHorizontal: true } items ? items : null;
    public double VerticalOffset => _independentScroll?.Offset.Y ?? VerticalItems?.VerticalOffset ?? _verticalOffset;
    public double HorizontalOffset => _independentScroll?.Offset.X ?? _horizontalOffset;
    public double ExtentHeight => VerticalItems?.TotalExtent ?? _contentExtent.Height;
    public double ExtentWidth => _contentExtent.Width;
    public double ViewportWidth => Viewport.LayoutRect.Width;
    public double ScrollableWidth => Math.Max(0, ExtentWidth - ViewportWidth);
    public double ViewportHeight => Viewport.LayoutRect.Height;
    public double ScrollableExtent => ScrollableHeight;
    public double ScrollableHeight => Math.Max(0, ExtentHeight - ViewportHeight);
    public event EventHandler? ScrollChanged;

    /// <summary>Fixed item height, or estimated height when SparseItemExtents is set.</summary>
    public double ItemExtent
    {
        get => _itemExtent;
        set
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0)
                throw new ArgumentOutOfRangeException(nameof(value));
            var previous = _itemExtent;
            _itemExtent = value;
            try { SyncViewport(); }
            catch { _itemExtent = previous; throw; }
        }
    }

    /// <summary>Optional index-based variable height source. RefreshViewport after its values change.</summary>
    public Func<int, double>? ItemExtentProvider
    {
        get => _itemExtentProvider;
        set
        {
            var previous = _itemExtentProvider;
            var previousSparse = _sparseItemExtents;
            _itemExtentProvider = value;
            if (value is not null) _sparseItemExtents = null;
            try { SyncViewport(); }
            catch { _itemExtentProvider = previous; _sparseItemExtents = previousSparse; throw; }
        }
    }

    /// <summary>Sparse measured heights; ItemExtent is used for all other items.</summary>
    public IReadOnlyDictionary<int, double>? SparseItemExtents
    {
        get => _sparseItemExtents;
        set
        {
            var previous = _sparseItemExtents;
            var previousProvider = _itemExtentProvider;
            _sparseItemExtents = value;
            if (value is not null) _itemExtentProvider = null;
            try { SyncViewport(); }
            catch { _sparseItemExtents = previous; _itemExtentProvider = previousProvider; throw; }
        }
    }

    public int Overscan
    {
        get => _overscan;
        set
        {
            if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
            var previous = _overscan;
            _overscan = value;
            try { SyncViewport(); }
            catch { _overscan = previous; throw; }
        }
    }

    public void ScrollTo(double verticalOffset)
    {
        if (double.IsNaN(verticalOffset) || double.IsInfinity(verticalOffset) || verticalOffset < 0)
            throw new ArgumentOutOfRangeException(nameof(verticalOffset));
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingScrollViewer));
        ScrollRequestVersion++;
        var previous = _requestedOffset;
        if (!_revealingFocus) CancelViewportFocusReveal();
        CancelPendingViewport();
        using var update = DrawingUpdates.Begin(this);
        if (!_advancingInertia) StopInertia();
        _requestedOffset = VerticalScrollBarVisibility == ScrollBarVisibility.Disabled ? 0 : verticalOffset;
        try { SyncViewport(); }
        catch { _requestedOffset = previous; throw; }
    }

    internal void RevealEstimatedListBoxItem(DrawingVirtualizingItemsControl items, int index)
    {
        for (var pass = 0; pass < 4 && !IsDisposed && !items.IsDisposed; pass++)
        {
            var bounds = items.GetItemBounds(index);
            var offset = VerticalOffset;
            var height = ViewportHeight;
            // Start an unmeasured or oversized target at the leading edge. A
            // provisional bottom alignment can leave it unrealized when the
            // preceding rows expand, notably during the first popup layout.
            var realized = index >= items.RealizationStart && index - items.RealizationStart < items.ItemContainers.Count;
            double target;
            if (bounds.Top < offset || !realized || bounds.Height > height) target = bounds.Top;
            else if (bounds.Bottom > offset + height) target = Math.Max(0, bounds.Bottom - height);
            else return;
            if (target == offset) return;
            ScrollTo(target);
            UpdateLayout();
        }
    }

    public void ScrollBy(double delta) => ScrollTo(Math.Max(0, VerticalOffset + delta));

    public void ScrollTo(double horizontalOffset, double verticalOffset)
    {
        if (double.IsNaN(horizontalOffset) || double.IsInfinity(horizontalOffset) || horizontalOffset < 0)
            throw new ArgumentOutOfRangeException(nameof(horizontalOffset));
        if (double.IsNaN(verticalOffset) || double.IsInfinity(verticalOffset) || verticalOffset < 0)
            throw new ArgumentOutOfRangeException(nameof(verticalOffset));
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingScrollViewer));
        if (VerticalItems is not null && horizontalOffset != 0)
            throw new InvalidOperationException("Vertical virtualized items expose vertical scrolling only.");
        var previousX = _horizontalOffset;
        _horizontalOffset = HorizontalScrollBarVisibility == ScrollBarVisibility.Disabled ? 0 : Math.Min(horizontalOffset, ScrollableWidth);
        ScrollTo(verticalOffset);
        if (previousX != _horizontalOffset) RaiseScrollChanged();
    }

    public void RefreshViewport()
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingScrollViewer));
        CancelPendingViewport();
        _items?.RefreshViewport();
        SyncViewport();
    }

    /// <inheritdoc cref="IDrawingContentScrollViewer.BringIntoView(Rect)" />
    public new void BringIntoView(Rect contentBounds)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingScrollViewer));
        ScrollViewport.ValidateBounds(contentBounds);
        var x = VerticalItems is not null ? 0 : ScrollViewport.VisibleOffset(
            HorizontalOffset, ViewportWidth, contentBounds.Left, contentBounds.Right);
        var y = ScrollViewport.VisibleOffset(VerticalOffset, ViewportHeight, contentBounds.Top, contentBounds.Bottom);
        ApplyRevealOffsets(x, y);
    }

    private void ApplyRevealOffsets(double x, double y)
    {
        if (x == HorizontalOffset && y == VerticalOffset) { FlushPendingViewport(); return; }
        using var update = DrawingUpdates.Begin(this);
        ScrollTo(Math.Max(0, x), Math.Max(0, y));
    }

    /// <inheritdoc cref="IDrawingContentScrollViewer.BringIntoView(IDrawingElement)" />
    public void BringIntoView(IDrawingElement element)
        => BringIntoView(element, element is null ? throw new ArgumentNullException(nameof(element)) : new Rect(0, 0, element.LayoutRect.Width, element.LayoutRect.Height));
    /// <inheritdoc cref="IDrawingContentRegionScrollViewer.BringIntoView(IDrawingElement, Rect)" />
    public void BringIntoView(IDrawingElement element, Rect localBounds)
    {
        ScrollViewport.ValidateBounds(localBounds);
        if (element is null) throw new ArgumentNullException(nameof(element));
        if (IsDisposed || element.IsDisposed) throw new ObjectDisposedException(nameof(IDrawingElement));
        if (GetScrollContentBounds(element, localBounds) is { } contentBounds) BringIntoView(contentBounds);
    }

    private Rect? GetScrollContentBounds(IDrawingElement element, Rect localBounds)
    {
        if (ReferenceEquals(element, this)) return null;
        var a = new Point(localBounds.Left, localBounds.Top); var b = new Point(localBounds.Right, localBounds.Top);
        var c = new Point(localBounds.Left, localBounds.Bottom); var d = new Point(localBounds.Right, localBounds.Bottom);
        var node = element;
        var viewportElement = Viewport;
        for (; node is not null && !ReferenceEquals(node, viewportElement); node = node.VisualParent)
        {
            if (ReferenceEquals(node, this)) return null; // Template chrome is viewport-local, not scroll content.
            var transform = DrawingPresentation.GetTransform(node);
            Point Convert(Point p)
            {
                var result = transform.TransformPoint(p);
                return new Point(result.X + node.LayoutRect.X, result.Y + node.LayoutRect.Y);
            }
            a = Convert(a); b = Convert(b); c = Convert(c); d = Convert(d);
        }
        if (node is null) throw new ArgumentException("The element must be a visual descendant of the viewer.", nameof(element));
        // Descendant rectangles describe the presented viewport, not a queued
        // input target. Using the target offset here can focus the wrong cell.
        var presentedX = Spatial is { } spatial ? spatial.Viewport.X : HorizontalOffset;
        var presentedY = Spatial is { } viewport ? viewport.Viewport.Y : VerticalOffset;
        var left = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X)) + presentedX;
        var top = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y)) + presentedY;
        var right = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X)) + presentedX;
        var bottom = Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y)) + presentedY;
        return new Rect(left, top, right - left, bottom - top);
    }

    private void ScrollWheel(PointerEventArgs args)
    {
        if (args.Handled || !IsInputEnabled) return;
        if (!DrawingScrollWheel.TryGetDeltas(args, out var horizontal, out var delta)) return;
        var previous = VerticalOffset;
        var previousX = HorizontalOffset;
        if (_items is { IsHorizontal: true })
        {
            // A horizontal list scrolls with either wheel axis: a plain wheel moves it sideways.
            var along = horizontal != 0 ? (DrawingFlowLayout.IsRightToLeft(this) ? horizontal : -horizontal) : -delta;
            if (TryWheelSnap(along, 0)) { args.Handled = true; return; }
            ScrollTo(Math.Max(0, previousX + along), VerticalOffset);
            if (HorizontalOffset != previousX || KeepsUnchainedInput(true, false)) args.Handled = true;
            return;
        }
        if (TryWheelSnap(_content is null ? 0 : DrawingFlowLayout.IsRightToLeft(this) ? horizontal : -horizontal, -delta)) { args.Handled = true; return; }
        if (_content is not null)
        {
            ScrollFromInput(Math.Max(0, previousX + (DrawingFlowLayout.IsRightToLeft(this) ? horizontal : -horizontal)), Math.Max(0, previous - delta));
        }
        else ScrollBy(-delta);
        if (VerticalOffset != previous || HorizontalOffset != previousX || KeepsUnchainedInput(horizontal != 0, delta != 0)) args.Handled = true;
    }

    private void ScrollKey(KeyEventArgs args, Key action)
    {
        if (args.Handled || !IsInputEnabled || args.IsComposing) return;
        if ((_content is not null || _items is { IsHorizontal: true }) &&
            HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled && ScrollableWidth > 0)
        {
            var hasVertical = VerticalScrollBarVisibility != ScrollBarVisibility.Disabled && ScrollableExtent > 0;
            var line = (DrawingFlowLayout.IsRightToLeft(this) ? -1 : 1) * SmallChange.Width;
            var across = action switch
            {
                Key.Left => HorizontalOffset - line,
                Key.Right => HorizontalOffset + line,
                Key.PageDown when !hasVertical => HorizontalOffset + ViewportWidth,
                Key.PageUp when !hasVertical => HorizontalOffset - ViewportWidth,
                Key.Home when !hasVertical => 0,
                Key.End when !hasVertical => ScrollableWidth,
                _ => double.NaN
            };
            if (!double.IsNaN(across))
            {
                across = Math.Max(0, Math.Min(ScrollableWidth, across));
                if (across != HorizontalOffset) { ScrollTo(across, VerticalOffset); args.Handled = true; }
                return;
            }

            if (hasVertical && action is Key.Up or Key.Down)
            {
                var lineOffset = (action == Key.Down ? 1 : -1) * SmallChange.Height;
                var vertical = Math.Max(0, Math.Min(ScrollableExtent, VerticalOffset + lineOffset));
                if (vertical != VerticalOffset) { ScrollTo(vertical); args.Handled = true; }
                return;
            }
        }
        var next = action switch
        {
            Key.PageDown => VerticalOffset + ViewportHeight, Key.PageUp => VerticalOffset - ViewportHeight,
            Key.Home => 0, Key.End => ScrollableExtent, _ => double.NaN
        };
        if (double.IsNaN(next)) return;
        var previous = VerticalOffset; ScrollTo(Math.Max(0, next));
        if (VerticalOffset != previous) args.Handled = true;
    }

    private void OnTouchPressed(object? sender, DrawingRoutedPointerEventArgs args)
    {
        if (args.Handled || !IsInputEnabled || _touch is not null || !DrawingInputRoutedEvents.IsContactPointer(args.Pointer.Device)) return;
        if (args.Pointer.Device == PointerDeviceType.Pen)
        {
            if (IsInertiaActive) StopInertia();
            return;
        }
        if (args.GetPosition(this) is not Point point) return;
        // Text selection and slider drags retain their gestures; ordinary content can pan from a button.
        for (var node = args.OriginalSource; node is not null && !ReferenceEquals(node, this); node = node.VisualParent)
            if (node is DrawingTextBox or IDrawingSlider or IDrawingThumb) return;
        _touch = args.Pointer.PointerId ?? 0; _touchStart = _touchLast = point; _panning = false;
        StopInertia(); _motionStamp = PointerTime(args.Pointer); _velocity = default; _gestureStart = new Point(HorizontalOffset, VerticalOffset);
    }

    private void OnTouchMoved(object? sender, DrawingRoutedPointerEventArgs args)
    {
        if (_touch != (args.Pointer.PointerId ?? 0) || args.GetPosition(this) is not Point point) return;
        if (args.Handled) { _touchLast = point; _motionStamp = PointerTime(args.Pointer); _velocity = default; return; }
        var dy = point.Y - _touchLast.Y; var dx = point.X - _touchLast.X;
        if (!_panning && Math.Abs(point.Y - _touchStart.Y) + Math.Abs(point.X - _touchStart.X) < DrawingScene.ContactPanThreshold) return;
        var previous = VerticalOffset; var previousX = HorizontalOffset;
        ScrollFromInput(VerticalItems is not null ? 0 : Math.Max(0, previousX + (DrawingFlowLayout.IsRightToLeft(this) ? dx : -dx)), Math.Max(0, previous - dy));
        _touchLast = point;
        var stamp = PointerTime(args.Pointer); var seconds = stamp - _motionStamp; _motionStamp = stamp;
        if (seconds > 0 && seconds < .2) _velocity = new((HorizontalOffset - previousX) / seconds, (VerticalOffset - previous) / seconds);
        if (previous == VerticalOffset && previousX == HorizontalOffset)
        { _velocity = default; if (KeepsUnchainedInput(dx != 0, dy != 0)) args.Handled = true; return; }
        if (!_panning)
        {
            _panning = true;
            args.OriginalSource?.OnPointerCancelled(new PointerEventArgs(PointerPhase.Cancelled, PointerDeviceType.Touch)
                { PointerId = args.Pointer.PointerId });
        }
        args.Handled = true;
    }

    private void EndTouch(object? sender, DrawingRoutedPointerEventArgs args)
    {
        FlushPendingViewport();
        if (_touch != (args.Pointer.PointerId ?? 0)) return;
        if (_panning) args.Handled = true;
        if (_panning && args.Pointer.Phase == PointerPhase.Released)
        {
            if (PointerTime(args.Pointer) - _motionStamp >= .15) _velocity = default;
            StartInertia();
        }
        else StopInertia();
        _touch = null; _panning = false;
    }

    private void OnViewportChanged(object? sender, EventArgs args)
    {
        if (_preparingIndependentScroll) return;
        if (sender is DrawingVirtualizingItemsControl { UsesListBoxExtentEstimation: true } rows)
            _requestedOffset = rows.ListBoxRequestedOffset;
        InvalidateVisual();
        RaiseScrollChanged();
    }

    private void ItemsDisposed(object? sender, EventArgs args)
    {
        var items = _items;
        if (items is null || !ReferenceEquals(sender, items)) return;
        StopInertia();
        items.ViewportChanged -= OnViewportChanged;
        items.Disposed -= ItemsDisposed;
        _items = null; _itemsAsContent = false;
        InvalidateViewportMeasure();
        RaiseScrollChanged();
    }

    private void SyncViewport(double? measuredHeight = null, bool revealTableEditor = false)
    {
        if (_independentScroll is not null && !_preparingIndependentScroll) return;
        ValidateChild();
        if (Spatial is { } spatial && SpatialElement is { } spatialElement && !IsDisposed)
        {
            var previousExtent = _contentExtent; var previousX = _horizontalOffset; var previousY = _verticalOffset;
            spatial.SetViewport(new Rect(_horizontalOffset, _requestedOffset, ViewportWidth, measuredHeight ?? ViewportHeight));
            _contentExtent = spatial.Extent;
            if (revealTableEditor && HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled && spatial is IDrawingTableScrollViewport table)
                _horizontalOffset = table.GetEditingColumnOffset(_horizontalOffset, ViewportWidth);
            _horizontalOffset = Math.Min(_horizontalOffset, ScrollableWidth);
            // A source/extent shrink retires the old request too. Otherwise the
            // next measure realizes the old out-of-range window before arrange
            // clamps it again, continuously recycling rows and invalidating layout.
            _verticalOffset = _requestedOffset = Math.Min(_requestedOffset, ScrollableExtent);
            spatial.SetViewport(new Rect(_horizontalOffset, _verticalOffset, ViewportWidth, measuredHeight ?? ViewportHeight));
            if (measuredHeight is null) spatialElement.Arrange(new Rect(0, 0, ViewportWidth, ViewportHeight));
            if (!previousExtent.Equals(_contentExtent) || previousX != _horizontalOffset || previousY != _verticalOffset) RaiseScrollChanged();
            return;
        }
        if (_content is not null && !IsDisposed)
        {
            var previous = _verticalOffset;
            var previousX = _horizontalOffset;
            _verticalOffset = Math.Min(_requestedOffset, Math.Max(0, ExtentHeight - (measuredHeight ?? ViewportHeight)));
            _horizontalOffset = Math.Min(_horizontalOffset, ScrollableWidth);
            if (measuredHeight is null)
                _content.Arrange(new Rect(-_horizontalOffset, -_verticalOffset,
                    Math.Max(ViewportWidth, ExtentWidth), Math.Max(ViewportHeight, ExtentHeight)));
            if (previousX != _horizontalOffset || previous != _verticalOffset) RaiseScrollChanged();
            return;
        }
        if (VerticalItems is null || _items is null || IsDisposed) return;
        // A vertical list never scrolls horizontally (e.g. after its panel switched from horizontal).
        if (_horizontalOffset != 0) { _horizontalOffset = 0; RaiseScrollChanged(); }
        var height = measuredHeight ?? ViewportHeight;
        if (_itemExtentProvider is not null)
            _items.SetVariableViewport(_requestedOffset, height, _itemExtentProvider, _overscan);
        else if (_sparseItemExtents is not null)
            _items.SetSparseViewport(_requestedOffset, height, _itemExtent, _sparseItemExtents, _overscan);
        else
            _items.SetViewport(_requestedOffset, height, _itemExtent, _overscan);
        if (measuredHeight is null) _items.Arrange(new Rect(0, 0, ViewportWidth, ViewportHeight));
    }

    protected override Size MeasureOverride(Size constraint)
    {
        // Under an unbounded parent, MaxHeight caps the natural height of ordinary content.
        // The owner clamps DesiredSize after measuring; the template sees the natural extent.
        if (IsMeasuringUnboundedHeight && !IsExplicitLayoutLength(Height) &&
            _content is not null and not IDrawingSpatialViewport)
            constraint = new Size(constraint.Width, double.PositiveInfinity);
        return base.MeasureOverride(constraint);
    }

    /// <summary>Measures the viewport (PART_ContentPresenter): the hosted content against the presenter's constraint.</summary>
    internal Size MeasureViewport(Size constraint)
    {
        _viewportLayoutDepth++;
        try { return MeasureViewportCore(constraint); }
        finally { _viewportLayoutDepth--; }
    }

    private Size MeasureViewportCore(Size constraint)
    {
        // The independent session owns its larger realization window until the
        // submitted-window handoff ends. Ordinary layout must not recycle it back
        // to the smaller shared viewport in the removal frame.
        if (_independentScroll is not null)
            return new Size(double.IsInfinity(constraint.Width) ? ViewportWidth : constraint.Width,
                double.IsInfinity(constraint.Height) ? ViewportHeight : constraint.Height);
        _requiresIntrinsicMeasure |= double.IsInfinity(constraint.Width) && !IsExplicitLayoutLength(Width) ||
            double.IsInfinity(constraint.Height) && !IsExplicitLayoutLength(Height);
        CancelPendingViewport();
        ValidateChild();
        if (_content is not null)
        {
            if (_content is IDrawingSpatialViewport spatial)
            {
                // A Stack measures its scrolling axis as infinity; the control's own explicit
                // dimensions/limits still define a viewport without a sample-level Measure hook.
                var width = Math.Min(constraint.Width, IsExplicitLayoutLength(Width) ? Width : IsExplicitLayoutLength(MaxWidth) ? MaxWidth : double.PositiveInfinity);
                var height = Math.Min(constraint.Height, IsExplicitLayoutLength(Height) ? Height : IsExplicitLayoutLength(MaxHeight) ? MaxHeight : double.PositiveInfinity);
                // An unbounded axis without an explicit size or limit (a window sizing to its content, a probe measure) keeps the
                // last arranged viewport on that axis, or realizes nothing before the first arrange - never the whole extent.
                if (double.IsInfinity(width)) width = ViewportWidth > 0 ? ViewportWidth : 0;
                if (double.IsInfinity(height)) height = ViewportHeight > 0 ? ViewportHeight : 0;
                // Table ancestors can measure with several provisional widths before
                // arranging the same viewport. Keep the arranged realization window
                // through those probes so columns are not mounted and retired in a loop.
                if (spatial is not IDrawingTableScrollViewport || ViewportWidth <= 0 || ViewportHeight <= 0)
                    spatial.SetViewport(new Rect(_horizontalOffset, _requestedOffset, width, height));
                _content.Measure(width, height); _contentExtent = spatial.Extent;
                return new Size(width, height);
            }
            // Ordinary content supplies its own extent on scrollable axes.
            // Hidden still permits programmatic scrolling; Disabled constrains layout.
            _content.Measure(
                HorizontalScrollBarVisibility == ScrollBarVisibility.Disabled ? constraint.Width : double.PositiveInfinity,
                VerticalScrollBarVisibility == ScrollBarVisibility.Disabled ? constraint.Height : double.PositiveInfinity);
            _contentExtent = _content.DesiredSize;
            return new Size(double.IsInfinity(constraint.Width) ? _contentExtent.Width : constraint.Width,
                double.IsInfinity(constraint.Height) ? _contentExtent.Height : constraint.Height);
        }
        if (_items is { IsHorizontal: true } horizontalItems && horizontalItems.HorizontalViewport is { } horizontal)
        {
            // Along the scroll direction the viewport needs a finite width; across it an unconstrained list takes the
            // height of its tallest realized item.
            var width = Math.Min(constraint.Width, IsExplicitLayoutLength(Width) ? Width : IsExplicitLayoutLength(MaxWidth) ? MaxWidth : double.PositiveInfinity);
            var height = Math.Min(constraint.Height, IsExplicitLayoutLength(Height) ? Height : IsExplicitLayoutLength(MaxHeight) ? MaxHeight : double.PositiveInfinity);
            if (double.IsInfinity(width)) throw new InvalidOperationException("A horizontal list needs a finite width or an explicit Width/MaxWidth.");
            horizontal.SetViewport(new Rect(_horizontalOffset, 0, width, double.IsInfinity(height) ? 0 : height));
            horizontalItems.Measure(width, height);
            if (double.IsInfinity(height))
            {
                height = horizontalItems.DesiredSize.Height;
                horizontal.SetViewport(new Rect(_horizontalOffset, 0, width, height));
            }
            _contentExtent = horizontal.Extent;
            return new Size(width, height);
        }
        var measuredHeight = IsExplicitLayoutLength(Height) ? Math.Min(Height, constraint.Height) : constraint.Height;
        if (!double.IsInfinity(measuredHeight)) SyncViewport(measuredHeight);
        else if (_items is { } rows && _itemExtentProvider is null && _sparseItemExtents is null &&
            rows.TryGetUnboundedVerticalStackExtent(_itemExtent, out var estimate))
            return MeasureUnboundedVerticalStack(constraint.Width, rows, estimate);

        _items?.Measure(constraint.Width, constraint.Height);
        return new Size(double.IsInfinity(constraint.Width) ? _items?.DesiredSize.Width ?? 0 : constraint.Width,
            double.IsInfinity(constraint.Height) ? _items?.DesiredSize.Height ?? 0 : constraint.Height);
    }

    // Enough for ordinary content in a size-to-content window. At the default
    // 32 DIP estimate the cap realizes roughly 63 rows plus normal overscan.
    private const double UnboundedVerticalStackLimit = 2000;
#if DEBUG
    private bool _reportedUnboundedVerticalStackLimit;
#endif

    private Size MeasureUnboundedVerticalStack(double width, DrawingVirtualizingItemsControl rows, double estimate)
    {
        var height = Math.Min(estimate, UnboundedVerticalStackLimit);
        SyncViewport(height);
        rows.Measure(width, height);
        var fitted = Math.Min(rows.TotalExtent, UnboundedVerticalStackLimit);
        if (height != fitted)
        {
            SyncViewport(fitted);
            rows.Measure(width, fitted);
        }

#if DEBUG
        if (rows.TotalExtent > UnboundedVerticalStackLimit && !_reportedUnboundedVerticalStackLimit)
        {
            _reportedUnboundedVerticalStackLimit = true;
            System.Diagnostics.Debug.WriteLine("An unconstrained virtualizing list exceeded 2000 DIP. Give it a Height or MaxHeight to select a different viewport.");
        }
#endif
        return new Size(double.IsPositiveInfinity(width) ? rows.DesiredSize.Width : width, fitted);
    }

    private Size _focusViewport;
    private bool _revealingFocus;
    /// <summary>Arranges the viewport (PART_ContentPresenter): offsets, virtualization window and scrollbar values.</summary>
    internal void ArrangeViewport(Size size)
    {
        _viewportLayoutDepth++;
        try { ArrangeViewportCore(size); }
        finally { _viewportLayoutDepth--; }
        PublishMetrics();
    }

    private void ArrangeViewportCore(Size size)
    {
        var widthChanged = size.Width != _focusViewport.Width;
        var reveal = _focusViewport.Width <= 0 || _focusViewport.Height <= 0 || size.Width < _focusViewport.Width || size.Height < _focusViewport.Height;
        _focusViewport = size;
        CancelPendingViewport(); SyncViewport(revealTableEditor: widthChanged); SynchronizeScrollBars();
        if (!reveal || _revealingFocus) return;
        var focus = VisualRoot is DrawingScene nativeScene ? nativeScene.ViewportFocus :
            VisualRoot is IDrawingScene { IsFocused: true } root ? root.FocusedElement : null;
        if (focus is not null && DrawingInputOwnership.IsWithin(focus, this))
        {
            if (VisualRoot is DrawingScene scene) RequestViewportFocusReveal(scene, focus);
            RevealViewportFocus(focus);
        }
    }

    protected override void OnDispose()
    {
        CancelPendingViewport();
        CancelViewportFocusReveal();
        StopInertia();
        DetachScrollBars();
        foreach (var handler in _touchHandlers) handler.Dispose();
        _touch = null;
        if (_content is not null) _content.Disposed -= ContentDisposed;
        _content = null;
        if (_items is not null)
        {
            _items.ViewportChanged -= OnViewportChanged;
            _items.Disposed -= ItemsDisposed;
        }
        _items = null;
        base.OnDispose();
    }
}
