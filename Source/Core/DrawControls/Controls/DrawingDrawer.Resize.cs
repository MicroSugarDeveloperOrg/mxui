using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>User resizing along the drawer's inner edge (Ursa <c>Drawer.CanResize</c>, WPF <c>GridSplitter</c> input).</summary>
[DrawingTemplatePart("PART_ResizeThumb", typeof(DrawingDrawerResizeThumb), DrawingTemplatePartRequirement.Optional)]
public partial class DrawingDrawer
{
    public static readonly BindableProperty<DrawingDrawer, bool> CanResizeProperty =
        BindableProperty<DrawingDrawer, bool>.Create(nameof(CanResize), false, propertyChanged: static (drawer, _, _) => drawer.UpdateResizeThumb());
    public static readonly BindableProperty<DrawingDrawer, double> MinExtentProperty =
        BindableProperty<DrawingDrawer, double>.Create(nameof(MinExtent), 0d,
            validateValue: static (_, value) => value >= 0 && !double.IsPositiveInfinity(value), propertyChanged: static (drawer, _, _) => drawer.OnResizeLimitsChanged());
    public static readonly BindableProperty<DrawingDrawer, double> MaxExtentProperty =
        BindableProperty<DrawingDrawer, double>.Create(nameof(MaxExtent), double.PositiveInfinity,
            validateValue: static (_, value) => value > 0, propertyChanged: static (drawer, _, _) => drawer.OnResizeLimitsChanged());
    public static readonly BindableProperty<DrawingDrawer, double> ResizeKeyboardIncrementProperty =
        BindableProperty<DrawingDrawer, double>.Create(nameof(ResizeKeyboardIncrement), 10d, validateValue: static (_, value) => value > 0 && !double.IsInfinity(value));

    /// <summary>Show the resize handle of the template's <c>PART_ResizeThumb</c>. Off by default; the drawer looks unchanged.</summary>
    public bool CanResize { get => GetValue(CanResizeProperty); set => SetValue(CanResizeProperty, value); }
    /// <summary>Smallest <see cref="Extent"/> the user can resize to.</summary>
    public double MinExtent { get => GetValue(MinExtentProperty); set => SetValue(MinExtentProperty, value); }
    /// <summary>Largest <see cref="Extent"/> the user can resize to; the viewport limits it further.</summary>
    public double MaxExtent { get => GetValue(MaxExtentProperty); set => SetValue(MaxExtentProperty, value); }
    /// <summary>Arrow-key step of the resize handle (WPF <c>GridSplitter.KeyboardIncrement</c>).</summary>
    public double ResizeKeyboardIncrement { get => GetValue(ResizeKeyboardIncrementProperty); set => SetValue(ResizeKeyboardIncrementProperty, value); }

    private DrawingDrawerResizeThumb? _resizeThumb;
    private double _viewportExtent = double.PositiveInfinity;
    private (double Extent, double Origin, double Moved)? _resize;

    internal bool IsHorizontal => Edge is DrawerEdge.Left or DrawerEdge.Right;
    /// <summary>The user resize range: <see cref="MinExtent"/> to the smaller of <see cref="MaxExtent"/> and the viewport.</summary>
    internal (double Minimum, double Maximum) ResizeLimits
    {
        get
        {
            var maximum = Math.Min(MaxExtent, _viewportExtent);
            var minimum = Math.Max(Math.Min(MinExtent, maximum), 1);
            return (minimum, Math.Max(minimum, maximum));
        }
    }
    internal double ResizeTo(double extent)
    {
        var (minimum, maximum) = ResizeLimits;
        var next = Math.Max(minimum, Math.Min(maximum, extent));
        if (DrawingRangeBase.Finite(next) && next > 0 && next != Extent) Extent = next;
        return Extent;
    }
    // Growing toward the viewport's far side: Right and Bottom drawers grow as the pointer moves left/up.
    private double Grow(double delta) => Edge is DrawerEdge.Right or DrawerEdge.Bottom ? -delta : delta;
    private double LayoutOrigin => IsHorizontal ? LayoutRect.X : LayoutRect.Y;

    private void OnResizeLimitsChanged() { if (!IsDisposed && _resize is null) _resizeThumb?.InvalidateSemanticState(); }

    private void AttachResizeThumb(DrawingTemplateAppliedEventArgs e)
    {
        _resizeThumb = e.NameScope.Find<DrawingDrawerResizeThumb>("PART_ResizeThumb");
        if (_resizeThumb is not { } thumb) return;
        thumb.Owner = this;
        thumb.DragStarted += ResizeStarted; thumb.DragDelta += ResizeDelta; thumb.DragCompleted += ResizeCompleted;
        UpdateResizeThumb();
    }
    private void DetachResizeThumb()
    {
        if (_resizeThumb is not { } thumb) return;
        thumb.CancelDrag();
        thumb.DragStarted -= ResizeStarted; thumb.DragDelta -= ResizeDelta; thumb.DragCompleted -= ResizeCompleted;
        thumb.Owner = null; _resizeThumb = null;
    }
    private void UpdateResizeThumb()
    {
        if (_resizeThumb is not { } thumb) return;
        if (!CanResize) thumb.CancelDrag();
        thumb.IsVisible = CanResize;
        thumb.HorizontalAlignment = Edge switch { DrawerEdge.Right => HorizontalAlignment.Left, DrawerEdge.Left => HorizontalAlignment.Right, _ => HorizontalAlignment.Stretch };
        thumb.VerticalAlignment = Edge switch { DrawerEdge.Bottom => VerticalAlignment.Top, DrawerEdge.Top => VerticalAlignment.Bottom, _ => VerticalAlignment.Stretch };
        thumb.Width = IsHorizontal ? DrawingDrawerResizeThumb.HitExtent : double.NaN;
        thumb.Height = IsHorizontal ? double.NaN : DrawingDrawerResizeThumb.HitExtent;
        thumb.Cursor = IsHorizontal ? CursorShape.SizeLeftRight : CursorShape.SizeUpDown;
        thumb.PlaceLine(Edge);
    }

    private void ResizeStarted(object? sender, DragStartedEventArgs e) => _resize = (Extent, LayoutOrigin, 0);
    private void ResizeDelta(object? sender, DragDeltaEventArgs e)
    {
        if (_resize is not { } resize) return;
        // Thumb deltas are in the drawer's own coordinates. A Right or Bottom drawer moves its origin while it
        // grows, so add the origin's movement to recover the pointer's movement in the viewport.
        var moved = resize.Moved + (IsHorizontal ? e.HorizontalChange : e.VerticalChange);
        _resize = resize with { Moved = moved };
        ResizeTo(resize.Extent + Grow(moved + LayoutOrigin - resize.Origin));
    }
    private void ResizeCompleted(object? sender, DragCompletedEventArgs e)
    {
        if (_resize is not { } resize) return;
        _resize = null;
        // Escape restores the extent before the drag; a lost capture keeps the current size (WPF GridSplitter).
        if (e.Canceled && _resizeThumb?.CancelledByEscape == true) ResizeTo(resize.Extent);
        _resizeThumb?.InvalidateSemanticState();
    }
    internal void ResizeByKeyboard(double step)
    {
        if (!CanResize || _resize is not null) return;
        ResizeTo(Extent + step);
    }
}

/// <summary>The drawer's resize handle: drag, arrow keys and assistive range values change <see cref="DrawingDrawer.Extent"/>.</summary>
public class DrawingDrawerResizeThumb : DrawingThumb, IDrawingSemanticRangeElement
{
    internal const double HitExtent = 8;
    internal DrawingDrawer? Owner { get; set; }
    internal bool CancelledByEscape { get; private set; }

    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.Slider;
    public string? SemanticName => DrawingControlText.Get(this, "Drawer.Resize");
    public bool IsSemanticEnabled => IsInputEnabled && Owner is { CanResize: true };
    public bool InvokeSemantic() => Focus();
    public DrawingSemanticRangeState SemanticRangeState
    {
        get
        {
            if (Owner is not { } drawer) return new(0, 100, 0, 0, 0, true, HasValue: false);
            var (minimum, maximum) = drawer.ResizeLimits;
            var step = drawer.ResizeKeyboardIncrement;
            return new(minimum, maximum, Math.Max(minimum, Math.Min(maximum, drawer.Extent)), step, step * 10, !IsSemanticEnabled);
        }
    }
    public bool SetSemanticRangeValue(double value)
    {
        if (!DrawingRangeBase.Finite(value) || IsDragging || Owner is not { CanResize: true } drawer || !IsInputEnabled) return false;
        drawer.ResizeTo(value);
        InvalidateSemanticState();
        return true;
    }
    internal void InvalidateSemanticState() { if (VisualRoot is DrawingScene scene) scene.InvalidateSemanticSnapshot(); }
    private DrawingElement? _line;
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _line = e.NameScope.Find<DrawingElement>("PART_Line");
        if (Owner is { } drawer) PlaceLine(drawer.Edge);
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e) { _line = null; base.OnTemplateRemoving(e); }
    /// <summary>The optional <c>PART_Line</c> marks the drawer's edge inside the wider hit strip.</summary>
    internal void PlaceLine(DrawerEdge edge)
    {
        if (_line is not { } line) return;
        var horizontal = edge is DrawerEdge.Left or DrawerEdge.Right;
        line.HorizontalAlignment = edge switch { DrawerEdge.Right => HorizontalAlignment.Left, DrawerEdge.Left => HorizontalAlignment.Right, _ => HorizontalAlignment.Stretch };
        line.VerticalAlignment = edge switch { DrawerEdge.Bottom => VerticalAlignment.Top, DrawerEdge.Top => VerticalAlignment.Bottom, _ => VerticalAlignment.Stretch };
        line.Width = horizontal ? LineExtent : double.NaN;
        line.Height = horizontal ? double.NaN : LineExtent;
    }
    internal const double LineExtent = 2;

    public static readonly RoutedCommand ResizeLeftCommand = new("ResizeLeft", typeof(DrawingDrawerResizeThumb));
    public static readonly RoutedCommand ResizeRightCommand = new("ResizeRight", typeof(DrawingDrawerResizeThumb));
    public static readonly RoutedCommand ResizeUpCommand = new("ResizeUp", typeof(DrawingDrawerResizeThumb));
    public static readonly RoutedCommand ResizeDownCommand = new("ResizeDown", typeof(DrawingDrawerResizeThumb));
    public static readonly RoutedCommand CancelResizeCommand = new("CancelResize", typeof(DrawingDrawerResizeThumb));
    static DrawingDrawerResizeThumb() => ControlKeyMap.Register<DrawingDrawerResizeThumb>(
        static (owner, key, source, action) => owner.HandleKey(key, action),
        GestureModifiers.Primary | GestureModifiers.Alt | GestureModifiers.Shift,
        (Key.Left, ResizeLeftCommand), (Key.Right, ResizeRightCommand),
        (Key.Up, ResizeUpCommand), (Key.Down, ResizeDownCommand), (Key.Escape, CancelResizeCommand));

    private void HandleKey(KeyEventArgs e, Key action)
    {
        if (Owner is { } drawer && !e.Handled)
        {
            if (action == Key.Escape && IsDragging)
            {
                CancelledByEscape = true;
                try { CancelDrag(); } finally { CancelledByEscape = false; }
                e.Handled = true; return;
            }
            var increment = drawer.ResizeKeyboardIncrement;
            // Arrow keys move the handle; the drawer grows toward the viewport's far side.
            var step = (drawer.Edge, action) switch
            {
                (DrawerEdge.Right, Key.Left) or (DrawerEdge.Left, Key.Right) or (DrawerEdge.Bottom, Key.Up) or (DrawerEdge.Top, Key.Down) => increment,
                (DrawerEdge.Right, Key.Right) or (DrawerEdge.Left, Key.Left) or (DrawerEdge.Bottom, Key.Down) or (DrawerEdge.Top, Key.Up) => -increment,
                _ => 0d,
            };
            if (step != 0 && drawer.CanResize && !IsDragging)
            {
                drawer.ResizeByKeyboard(step);
                InvalidateSemanticState();
                e.Handled = true; return;
            }
        }
    }
}
