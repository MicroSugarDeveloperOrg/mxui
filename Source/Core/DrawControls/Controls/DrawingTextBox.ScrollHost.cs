using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Optional PART_ScrollViewer (standard XAML TextBox template shape). The editor keeps its own layout and scroll
/// offsets; the viewer hosts PART_TextPresenter as a spatial viewport, so its scroll bars, visibility policy,
/// auto-hide, wheel and touch panning drive the same offsets, and caret reveal / selection auto-scroll are pushed
/// back to the viewer. Without the part the editor scrolls internally exactly as before.
/// </summary>
public partial class DrawingTextBox : IDrawingTextBoxScrollSource
{
    private DrawingScrollViewer? _scrollHost;
    private DrawingTextBoxPresenter? _hostedPresenter;
    private readonly List<IDisposable> _hostInput = new();
    private IDisposable? _hostSyncWork;
    private Size _reportedExtent;
    private bool _pushingHostOffset;
    private Point? _touchPressOffset;

    /// <summary>The template's scroll viewer when the template hosts the text presenter in one; otherwise null.</summary>
    public DrawingScrollViewer? ScrollViewer => IsScrollHosted ? _scrollHost : null;
    private bool IsScrollHosted => _scrollHost is { IsDisposed: false } && _hostedPresenter is { IsDisposed: false };

    Size IDrawingTextBoxScrollSource.ScrollExtent => new(_visualTextWidth + 2, IsMultiline ? _visualTextHeight : Math.Min(_visualTextHeight, ContentHeight));

    void IDrawingTextBoxScrollSource.SetScrollOffset(double horizontal, double vertical)
    {
        var targetY = IsMultiline ? vertical : 0;
        if (_pushingHostOffset || IsDisposed || (_scroll == horizontal && _scrollY == targetY)) return;
        _scroll = horizontal; _scrollY = targetY;
        _ensureCaretVisible = false;
        InvalidateVisual();
    }

    /// <summary>The scroll viewer's vertical bounds in this control's coordinates while hosted.</summary>
    internal (double Top, double Bottom)? HostedScrollHostVerticalBounds()
    {
        if (!IsScrollHosted) return null;
        double y = 0;
        IDrawingElement? node = _scrollHost;
        for (; node is not null && !ReferenceEquals(node, this); node = node.VisualParent) y += node.LayoutRect.Y;
        if (node is null) return null;
        var top = Math.Max(0, y);
        var bottom = Math.Min(LayoutRect.Height, y + _scrollHost!.LayoutRect.Height);
        return (top, Math.Max(top, bottom));
    }

    /// <summary>The presenter's area in this control's coordinates while hosted (the visible text viewport).</summary>
    private Thickness? HostedContentInset()
    {
        if (!IsScrollHosted) return null;
        double x = 0, y = 0;
        IDrawingElement? node = _hostedPresenter;
        for (; node is not null && !ReferenceEquals(node, this); node = node.VisualParent) { x += node.LayoutRect.X; y += node.LayoutRect.Y; }
        if (node is null) return null;
        var size = _hostedPresenter!.LayoutRect;
        return new Thickness(x, y, Math.Max(0, LayoutRect.Width - x - size.Width), Math.Max(0, LayoutRect.Height - y - size.Height));
    }

    private void AttachScrollHost(DrawingTemplateAppliedEventArgs args)
    {
        var viewer = args.NameScope.Find<DrawingScrollViewer>("PART_ScrollViewer");
        if (viewer is null) return;
        if (viewer.Content is not DrawingTextBoxPresenter presenter || !ReferenceEquals(DrawingTree.GetTemplateOwner(presenter), this))
            throw new InvalidOperationException("PART_ScrollViewer must have PART_TextPresenter (a DrawingTextBoxPresenter from the same template) as its direct Content.");
        _scrollHost = viewer; _hostedPresenter = presenter; _reportedExtent = default;
        presenter.ScrollSource = this;
        // The visitor stops at the viewer (a templated control), so the hosted presenter is attached here.
        var context = new TextPresentationContext(this);
        var session = DrawingPresenterAttachment.Attach(this, presenter, context.Dispose, () => presenter.Attach(context));
        if (context.IsActive) _paintSessions.Add(session); else session.Dispose();
        _hostInput.Add(DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerPressed, (_, e) => ForwardHostPointer(e, PointerPhase.Pressed), handledEventsToo: true));
        _hostInput.Add(DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerMoved, (_, e) => ForwardHostPointer(e, PointerPhase.Moved), handledEventsToo: true));
        _hostInput.Add(DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerReleased, (_, e) => ForwardHostPointer(e, PointerPhase.Released), handledEventsToo: true));
        _hostInput.Add(DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerCancelled, (_, e) => ForwardHostPointer(e, PointerPhase.Cancelled), handledEventsToo: true));
        InvalidateVisual();
    }

    private void DetachScrollHost()
    {
        _hostSyncWork?.Dispose(); _hostSyncWork = null;
        foreach (var handler in _hostInput) handler.Dispose();
        _hostInput.Clear();
        if (_hostedPresenter is { } presenter && ReferenceEquals(presenter.ScrollSource, this)) presenter.ScrollSource = null;
        _scrollHost = null; _hostedPresenter = null; _touchPressOffset = null;
    }

    /// <summary>Text-area presses on the viewer are the editor's own input (selection, caret); its scroll bars are not.</summary>
    private void ForwardHostPointer(DrawingRoutedPointerEventArgs args, PointerPhase phase)
    {
        if (!IsScrollHosted || _scrollHost is not { } viewer || args.OriginalSource is not { } source || ReferenceEquals(source, this) ||
            !DrawingInputOwnership.BelongsTo(source, viewer) ||
            viewer.VerticalScrollBar is { } vertical && DrawingInputOwnership.BelongsTo(source, vertical) ||
            viewer.HorizontalScrollBar is { } horizontal && DrawingInputOwnership.BelongsTo(source, horizontal)) return;
        var pointer = args.Pointer;
        if (pointer.Device != PointerDeviceType.Mouse)
        {
            // Touch and pen drags pan the viewer; a tap places the caret, a pan cancels the press.
            var offset = new Point(viewer.HorizontalOffset, viewer.VerticalOffset);
            if (phase == PointerPhase.Pressed) _touchPressOffset = offset;
            else if (phase == PointerPhase.Moved && !_selectionHandleDrag) return;
            else if (phase == PointerPhase.Released && _touchPressOffset is { } start && !start.Equals(offset)) phase = PointerPhase.Cancelled;
            if (phase is PointerPhase.Released or PointerPhase.Cancelled) _touchPressOffset = null;
        }
        var local = args.GetPosition(this);
        var forwarded = new PointerEventArgs(phase, pointer.Device)
        {
            X = local?.X, Y = local?.Y, Button = pointer.Button, Modifiers = pointer.Modifiers, PointerId = pointer.PointerId,
            Timestamp = pointer.Timestamp, Pressure = pointer.Pressure, ContactWidth = pointer.ContactWidth, ContactHeight = pointer.ContactHeight,
            TiltX = pointer.TiltX, TiltY = pointer.TiltY, Twist = pointer.Twist, NativeEvent = pointer.NativeEvent, ReleaseNativeCapture = pointer.ReleaseNativeCapture,
        };
        switch (phase)
        {
            case PointerPhase.Pressed: OnPointerPressed(forwarded); break;
            case PointerPhase.Moved: OnPointerMoved(forwarded); break;
            case PointerPhase.Released: OnPointerReleased(forwarded); break;
            default: OnPointerCancelled(forwarded); break;
        }
    }

    /// <summary>After drawing: report a changed extent and offsets the editor chose (caret reveal, selection auto-scroll).</summary>
    private void SynchronizeScrollHostAfterDraw()
    {
        if (!IsScrollHosted || _hostSyncWork is not null) return;
        var extent = ((IDrawingTextBoxScrollSource)this).ScrollExtent;
        if (extent == _reportedExtent && _scrollHost!.HorizontalOffset == _scroll && _scrollHost.VerticalOffset == _scrollY) return;
        // Never change layout inside a render pass: defer to before the next frame. Without a renderer (no frame
        // can be scheduled) there is no render pass to protect, so the viewer is updated directly.
        _hostSyncWork = (VisualRoot as IDrawingFrameScheduler)?.ScheduleBeforeRender(PushToScrollHost, () => _hostSyncWork = null);
        if (_hostSyncWork is null) PushToScrollHost();
    }

    private void PushToScrollHost()
    {
        _hostSyncWork = null;
        if (!IsScrollHosted || IsDisposed) return;
        var extent = ((IDrawingTextBoxScrollSource)this).ScrollExtent;
        if (extent != _reportedExtent) { _reportedExtent = extent; _hostedPresenter!.InvalidateMeasure(); _scrollHost!.UpdateLayout(); }
        _pushingHostOffset = true;
        try { _scrollHost!.ScrollTo(_scroll, _scrollY); }
        finally { _pushingHostOffset = false; }
    }
}
