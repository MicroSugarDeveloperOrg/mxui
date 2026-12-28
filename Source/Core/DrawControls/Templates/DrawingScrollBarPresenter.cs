using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Opt-in template presentation for a scrollbar. It publishes states on this generated visual only;
/// theme selectors own opacity, thickness, arrow visibility and transitions. Removing the template
/// removes all subscriptions without changing the scrollbar or its content.
/// </summary>
[DrawingPseudoClasses("expanded", "hidden", "indicator")]
public class DrawingScrollBarPresenter : DrawingScrollBarLayout
{
    public static readonly BindableProperty<DrawingScrollBarPresenter, bool> AutoHideProperty =
        BindableProperty<DrawingScrollBarPresenter, bool>.Create(nameof(AutoHide), false,
            propertyChanged: static (presenter, _, _) => presenter.Refresh());
    public bool AutoHide { get => GetValue(AutoHideProperty); set => SetValue(AutoHideProperty, value); }

    /// <summary>An optional explicit viewport for custom templates. Otherwise use the nearest
    /// scrolling ancestor or the enclosing template owner, never a concrete content-control type.</summary>
    public static readonly BindableProperty<DrawingScrollBarPresenter, IDrawingElement?> ViewportProperty =
        BindableProperty<DrawingScrollBarPresenter, IDrawingElement?>.Create(nameof(Viewport), null,
            propertyChanged: static (presenter, _, _) => presenter.Connect());
    public IDrawingElement? Viewport { get => GetValue(ViewportProperty); set => SetValue(ViewportProperty, value); }

    private static readonly BindablePropertyKey<DrawingScrollBarPresenter, DrawingScrollBarDisplayMode> DisplayModeKey =
        BindableProperty<DrawingScrollBarPresenter, DrawingScrollBarDisplayMode>.CreateReadOnly(nameof(DisplayMode), DrawingScrollBarDisplayMode.Hidden);
    public static readonly BindableProperty<DrawingScrollBarPresenter, DrawingScrollBarDisplayMode> DisplayModeProperty = DisplayModeKey.BindableProperty;
    public DrawingScrollBarDisplayMode DisplayMode => GetValue(DisplayModeProperty);

    private DrawingScrollBar? _bar;
    private IDrawingElement? _viewport;
    private DrawingRepeatButton? _decrease, _increase;
    private readonly List<IDisposable> _input = new();
    private bool _hovered, _viewportHovered, _keyboard, _unloaded, _refreshing;
    private DrawingScrollBarDisplayMode? _pendingMode, _delayElapsed;
    private TimeSpan _pendingRemaining;
    private IDisposable? _delayFrames;
    private bool AdvanceDelay(TimeSpan delta)
    {
        if (IsDisposed || _pendingMode is not { } mode) { CancelDelay(); return false; }
        _pendingRemaining -= delta;
        if (_pendingRemaining > TimeSpan.Zero) return true;
        CancelDelay(); _delayElapsed = mode; Refresh(); return false;
    }
    private void CancelDelay() { _pendingMode = null; var frames = _delayFrames; _delayFrames = null; frames?.Dispose(); }
    public DrawingScrollBarPresenter()
    {
        Loaded += (_, _) => { _unloaded = false; Connect(); };
        Unloaded += (_, _) => { _unloaded = true; Disconnect(); Refresh(); };
    }
    protected override bool DrawOwnBackground => true;
    public override void OnAncestryChanged() { base.OnAncestryChanged(); Connect(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
    { base.OnVisualRootChanged(e); Connect(); }
    protected override void OnEffectiveInputStateChanged() { base.OnEffectiveInputStateChanged(); Refresh(); }

    private IDrawingElement FindViewport(DrawingScrollBar bar)
    {
        if (Viewport is { IsDisposed: false } explicitViewport) return explicitViewport;
        var templateOwner = DrawingTree.GetTemplateOwner(bar);
        for (var parent = bar.VisualParent; parent is not null; parent = parent.VisualParent)
            if (parent is IDrawingContentScrollViewer || ReferenceEquals(parent, templateOwner)) return parent;
        return bar; // A standalone scrollbar can reveal itself; never guess adjacent content.
    }
    private void Connect()
    {
        if (IsDisposed) return;
        var bar = !_unloaded && VisualRoot is IDrawingRoot ? DrawingTree.GetTemplateOwner(this) as DrawingScrollBar : null;
        var viewport = bar is not null ? FindViewport(bar) : null;
        if (ReferenceEquals(bar, _bar) && ReferenceEquals(viewport, _viewport)) { Refresh(); return; }
        Disconnect(); _bar = bar; _viewport = viewport;
        if (bar is not null && viewport is not null)
        {
            _input.AddRange(DrawingScrollBarHover.Listen(bar, (over, mouse) =>
            { _hovered = over; if (mouse) _keyboard = false; Refresh(); }));
            if (!ReferenceEquals(viewport, bar) && viewport is DrawingElement element)
                _input.AddRange(DrawingScrollBarHover.Listen(element, (over, mouse) =>
                { _viewportHovered = over; if (mouse) _keyboard = false; Refresh(); }));
            _input.Add(DrawingTree.AddHandler(bar, DrawingInputRoutedEvents.KeyDown,
                (_, _) => { _keyboard = HasFocus; Refresh(); }, handledEventsToo: true));
            foreach (var routed in new[] { DrawingInputRoutedEvents.PointerPressed,
                DrawingInputRoutedEvents.PointerReleased, DrawingInputRoutedEvents.PointerCancelled })
                _input.Add(DrawingTree.AddHandler(bar, routed,
                    (_, args) => { if (args.Pointer.Device == PointerDeviceType.Mouse) _keyboard = false; Refresh(); }, handledEventsToo: true));
            bar.StyleChanged += OwnerStateChanged;
            bar.PropertyChanged += OwnerPropertyChanged;
            bar.GotFocus += FocusChanged; bar.LostFocus += FocusChanged;
            if (viewport is DrawingElement host && !ReferenceEquals(host, bar)) host.PropertyChanged += OwnerPropertyChanged;
            var scope = DrawingTree.GetNameScope(this);
            _decrease = scope?.Find<DrawingRepeatButton>("PART_DecreaseButton");
            _increase = scope?.Find<DrawingRepeatButton>("PART_IncreaseButton");
            if (_decrease is not null) { _decrease.GotFocus += FocusChanged; _decrease.LostFocus += FocusChanged; }
            if (_increase is not null) { _increase.GotFocus += FocusChanged; _increase.LostFocus += FocusChanged; }
        }
        Refresh();
    }
    private bool HasFocus => _bar?.IsFocused == true || _decrease?.IsFocused == true || _increase?.IsFocused == true;
    private void FocusChanged(object? sender, EventArgs e)
    { _keyboard = HasFocus && VisualRoot is IDrawingScene { FocusVisible: true }; Refresh(); }
    private void OwnerStateChanged(object? sender, EventArgs e) => Refresh();
    private void OwnerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(IsVisible) or nameof(IsEnabled)) Refresh();
    }
    private void Refresh()
    {
        if (IsDisposed || _refreshing) return;
        _refreshing = true;
        try
        {
            var scene = VisualRoot as IDrawingPointerPresence;
            var available = !_unloaded && _bar is { IsDisposed: false, IsVisible: true } &&
                _viewport is { IsDisposed: false, IsVisible: true } && VisualRoot is not null;
            if (scene is not null && available)
            { _hovered = scene.IsMouseOver(_bar!); _viewportHovered = scene.IsMouseOver(_viewport!); }
            if (!available) _hovered = _viewportHovered = _keyboard = false;
            var mode = !available ? DrawingScrollBarDisplayMode.Hidden : !AutoHide ? DrawingScrollBarDisplayMode.Expanded :
                !_bar!.IsInputEnabled || !_viewport!.IsInputEnabled ? DrawingScrollBarDisplayMode.Hidden : _hovered || _bar.IsDragging ||
                _keyboard && HasFocus || _decrease?.IsPressed == true || _increase?.IsPressed == true ? DrawingScrollBarDisplayMode.Expanded :
                _viewportHovered ? DrawingScrollBarDisplayMode.Indicator : DrawingScrollBarDisplayMode.Hidden;
            if (mode == DisplayMode) { CancelDelay(); _bar?.SetExpanded(mode == DrawingScrollBarDisplayMode.Expanded); }
            else
            {
                // ShowDelay / HideDelay: wait on the frame clock before expanding or collapsing an expanded bar.
                var delay = _bar is null || _delayElapsed == mode ? TimeSpan.Zero : mode == DrawingScrollBarDisplayMode.Expanded ? _bar.ShowDelay :
                    DisplayMode == DrawingScrollBarDisplayMode.Expanded ? _bar.HideDelay : TimeSpan.Zero;
                if (delay > TimeSpan.Zero && available && VisualRoot is IDrawingFrameClock clock)
                {
                    if (_pendingMode != mode) { _pendingMode = mode; _pendingRemaining = delay; }
                    _delayFrames ??= clock.SubscribeFrames(this, AdvanceDelay, CancelDelay);
                }
                else { CancelDelay(); SetValue(DisplayModeKey, mode); InvalidateVisual(); _bar?.SetExpanded(mode == DrawingScrollBarDisplayMode.Expanded); }
            }
            _delayElapsed = null;
        }
        finally { _refreshing = false; }
    }
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        yield return DisplayMode switch { DrawingScrollBarDisplayMode.Expanded => "expanded",
            DrawingScrollBarDisplayMode.Indicator => "indicator", _ => "hidden" };
    }
    private void Disconnect()
    {
        foreach (var subscription in _input) subscription.Dispose(); _input.Clear();
        if (_bar is { } bar)
        {
            bar.StyleChanged -= OwnerStateChanged; bar.PropertyChanged -= OwnerPropertyChanged;
            bar.GotFocus -= FocusChanged; bar.LostFocus -= FocusChanged;
        }
        if (_viewport is DrawingElement host && !ReferenceEquals(host, _bar)) host.PropertyChanged -= OwnerPropertyChanged;
        if (_decrease is not null) { _decrease.GotFocus -= FocusChanged; _decrease.LostFocus -= FocusChanged; }
        if (_increase is not null) { _increase.GotFocus -= FocusChanged; _increase.LostFocus -= FocusChanged; }
        _bar = null; _viewport = null; _decrease = _increase = null;
        _hovered = _viewportHovered = _keyboard = false;
    }
    protected override void OnDispose() { CancelDelay(); Disconnect(); base.OnDispose(); }
}
