using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>How a <see cref="DrawingSplitView"/> pane relates to its content.</summary>
public enum SplitViewDisplayMode { Overlay, Inline, CompactOverlay, CompactInline }
/// <summary>The edge a <see cref="DrawingSplitView"/> pane sits on.</summary>
public enum SplitViewPanePlacement { Left, Right, Top, Bottom }

/// <summary>Raised before a <see cref="DrawingSplitView"/> pane opens or closes; set <see cref="Cancel"/> to keep it as it is.</summary>
public sealed class SplitViewPaneChangingEventArgs : EventArgs { public bool Cancel { get; set; } }

/// <summary>
/// Standard XAML SplitView: a pane (<see cref="Pane"/>) beside or over the content. Inline modes push the content
/// aside, overlay modes draw the pane over it; compact modes keep <see cref="CompactPaneLength"/> visible while closed.
/// In overlay modes an open pane closes on Escape or a press outside it (light dismiss). The control is lookless: its
/// template places the content, the pane and an optional dismiss layer in a <see cref="DrawingSplitViewPanel"/>, which
/// does the layout from this control's state.
/// </summary>
[DrawingPseudoClasses("open", "closed", "overlay", "inline", "compactoverlay", "compactinline", "left", "right", "top", "bottom", "lightdismiss", "lightDismiss")]
public class DrawingSplitView : DrawingContentControl
{
    public static readonly BindableProperty<DrawingSplitView, object?> PaneProperty =
        BindableProperty<DrawingSplitView, object?>.Create(nameof(Pane), null, propertyChanged: static (s, old, value) => s.ChangePane(old, value), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingSplitView, IDrawingDataTemplate?> PaneTemplateProperty =
        BindableProperty<DrawingSplitView, IDrawingDataTemplate?>.Create(nameof(PaneTemplate), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingSplitView, bool> IsPaneOpenProperty =
        BindableProperty<DrawingSplitView, bool>.Create(nameof(IsPaneOpen), false, coerceValue: static (s, open) => s.CoercePaneOpen(open),
            propertyChanged: static (s, _, open) => s.PaneStateChanged(open),
            defaultBindingMode: BindingMode.TwoWay, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingSplitView, SplitViewDisplayMode> DisplayModeProperty =
        BindableProperty<DrawingSplitView, SplitViewDisplayMode>.Create(nameof(DisplayMode), SplitViewDisplayMode.Overlay, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingSplitView, SplitViewPanePlacement> PanePlacementProperty =
        BindableProperty<DrawingSplitView, SplitViewPanePlacement>.Create(nameof(PanePlacement), SplitViewPanePlacement.Left, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingSplitView, double> OpenPaneLengthProperty =
        BindableProperty<DrawingSplitView, double>.Create(nameof(OpenPaneLength), 320d, validateValue: static (_, v) => v >= 0 && !double.IsInfinity(v), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingSplitView, double> CompactPaneLengthProperty =
        BindableProperty<DrawingSplitView, double>.Create(nameof(CompactPaneLength), 48d, validateValue: static (_, v) => v >= 0 && !double.IsInfinity(v), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingSplitView, bool> UseLightDismissOverlayModeProperty =
        BindableProperty<DrawingSplitView, bool>.Create(nameof(UseLightDismissOverlayMode), false);
    public static readonly BindableProperty<DrawingSplitView, Brush?> PaneBackgroundProperty =
        BindableProperty<DrawingSplitView, Brush?>.Create(nameof(PaneBackground), null, options: BindablePropertyOptions.AffectsRender);

    /// <summary>The pane content (an element or data shown through <see cref="PaneTemplate"/>).</summary>
    public object? Pane { get => GetValue(PaneProperty); set => SetValue(PaneProperty, value); }
    public IDrawingDataTemplate? PaneTemplate { get => GetValue(PaneTemplateProperty); set => SetValue(PaneTemplateProperty, value); }
    public bool IsPaneOpen { get => GetValue(IsPaneOpenProperty); set => SetValue(IsPaneOpenProperty, value); }
    public SplitViewDisplayMode DisplayMode { get => GetValue(DisplayModeProperty); set => SetValue(DisplayModeProperty, value); }
    public SplitViewPanePlacement PanePlacement { get => GetValue(PanePlacementProperty); set => SetValue(PanePlacementProperty, value); }
    public double OpenPaneLength { get => GetValue(OpenPaneLengthProperty); set => SetValue(OpenPaneLengthProperty, value); }
    public double CompactPaneLength { get => GetValue(CompactPaneLengthProperty); set => SetValue(CompactPaneLengthProperty, value); }
    /// <summary>Whether the theme dims the content behind an open overlay pane (<c>:lightdismiss</c>). Light dismiss itself always applies in overlay modes.</summary>
    public bool UseLightDismissOverlayMode { get => GetValue(UseLightDismissOverlayModeProperty); set => SetValue(UseLightDismissOverlayModeProperty, value); }
    public Brush? PaneBackground { get => GetValue(PaneBackgroundProperty); set => SetValue(PaneBackgroundProperty, value); }

    private WeakReference<IDrawingElement>? _paneOpener;
    private bool _focusPaneWhenArranged;
    public static readonly RoutedCommand DismissPaneCommand = new("DismissPane", typeof(DrawingSplitView));
    static DrawingSplitView() => ControlKeyMap.Register<DrawingSplitView>(
        static (owner, key, source, action) => key.Handled = (!key.IsRepeat || ReferenceEquals(owner, source)) && owner.LightDismiss(),
        GestureModifiers.Primary | GestureModifiers.Alt | GestureModifiers.Shift,
        (Key.Escape, DismissPaneCommand));

    private void PaneStateChanged(bool open)
    {
        if (DrawingTree.GetVisualRoot(this) is DrawingScene scene &&
            TemplateNameScope?.Find<DrawingBorder>("PART_PaneRoot") is { } pane)
        {
            if (open && IsOverlay && DrawingFocus.IsFocusWithin(this) && scene.FocusedElement is { } opener &&
                !DrawingFocus.IsFocusWithin(pane))
            {
                _paneOpener = new(opener);
                _focusPaneWhenArranged = true;
            }
            else if (!open)
            {
                _focusPaneWhenArranged = false;
                if (DrawingFocus.IsFocusWithin(pane) && _paneOpener?.TryGetTarget(out var target) == true)
                    scene.RestoreLogicalFocus(target);
                _paneOpener = null;
            }
        }
        (open ? PaneOpened : PaneClosed)?.Invoke(this, EventArgs.Empty);
    }

    internal void FocusArrangedPane(IDrawingElement pane)
    {
        if (!_focusPaneWhenArranged || !IsLightDismissActive || pane.LayoutRect.IsEmpty) return;
        _focusPaneWhenArranged = false;
        if (DrawingTree.GetVisualRoot(this) is DrawingScene scene && _paneOpener?.TryGetTarget(out var opener) == true &&
            ReferenceEquals(scene.FocusedElement, opener))
            scene.FocusFirstIn(pane);
    }

    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
    {
        _focusPaneWhenArranged = false;
        _paneOpener = null;
        base.OnVisualRootChanged(e);
    }

    public event EventHandler<SplitViewPaneChangingEventArgs>? PaneOpening;
    public event EventHandler? PaneOpened;
    public event EventHandler<SplitViewPaneChangingEventArgs>? PaneClosing;
    public event EventHandler? PaneClosed;

    /// <summary>True for Overlay and CompactOverlay: the open pane is drawn over the content.</summary>
    public bool IsOverlay => DisplayMode is SplitViewDisplayMode.Overlay or SplitViewDisplayMode.CompactOverlay;
    /// <summary>True for CompactOverlay and CompactInline: the closed pane keeps <see cref="CompactPaneLength"/>.</summary>
    public bool IsCompact => DisplayMode is SplitViewDisplayMode.CompactOverlay or SplitViewDisplayMode.CompactInline;
    /// <summary>The pane's current extent along the placement axis.</summary>
    public double CurrentPaneLength => IsPaneOpen ? OpenPaneLength : IsCompact ? CompactPaneLength : 0;
    /// <summary>The extent the content gives up to the pane (the overlay part of an open pane does not count).</summary>
    public double ContentInset => IsOverlay ? (IsCompact ? CompactPaneLength : 0) : CurrentPaneLength;
    /// <summary>True while an open overlay pane can be light-dismissed.</summary>
    public bool IsLightDismissActive => IsPaneOpen && IsOverlay;

    /// <summary>Opening/Closing run before the change; a canceled change keeps the current value.</summary>
    private bool CoercePaneOpen(bool open)
    {
        if (open == IsPaneOpen) return open;
        var args = new SplitViewPaneChangingEventArgs();
        (open ? PaneOpening : PaneClosing)?.Invoke(this, args);
        return args.Cancel ? !open : open;
    }

    private void ChangePane(object? old, object? value)
    {
        if (old is IDrawingElement before) { before.Disposed -= PaneDisposed; LogicalOnlyChildren.Remove(before); }
        if (value is IDrawingElement after) { LogicalOnlyChildren.Add(after); after.Disposed += PaneDisposed; }
    }
    private void PaneDisposed(object? sender, EventArgs e) { if (ReferenceEquals(Pane, sender)) Pane = null; }

    /// <summary>Closes an open overlay pane (light dismiss). Returns whether it closed.</summary>
    public bool LightDismiss()
    {
        if (!IsLightDismissActive) return false;
        IsPaneOpen = false;
        return !IsPaneOpen;
    }

    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        yield return IsPaneOpen ? "open" : "closed";
        yield return DisplayMode switch
        {
            SplitViewDisplayMode.Inline => "inline", SplitViewDisplayMode.CompactOverlay => "compactoverlay",
            SplitViewDisplayMode.CompactInline => "compactinline", _ => "overlay",
        };
        yield return PanePlacement switch { SplitViewPanePlacement.Right => "right", SplitViewPanePlacement.Top => "top", SplitViewPanePlacement.Bottom => "bottom", _ => "left" };
        if (UseLightDismissOverlayMode && IsLightDismissActive) { yield return "lightdismiss"; yield return "lightDismiss"; } // standard spelling too
    }
    protected override bool IsPseudoClassSource(BindableProperty property) =>
        property == IsPaneOpenProperty || property == DisplayModeProperty || property == PanePlacementProperty ||
        property == UseLightDismissOverlayModeProperty || base.IsPseudoClassSource(property);

    protected override void OnDispose() { if (Pane is IDrawingElement pane) pane.Disposed -= PaneDisposed; base.OnDispose(); }
}

/// <summary>The part a child plays in a <see cref="DrawingSplitViewPanel"/>.</summary>
public enum SplitViewPanelRole { Content, Pane, DismissLayer }

/// <summary>
/// Layout for a <see cref="DrawingSplitView"/> template: children marked with <see cref="RoleProperty"/> are placed from
/// the templated split view's state. Content fills the area after <see cref="DrawingSplitView.ContentInset"/>; the pane
/// takes <see cref="DrawingSplitView.CurrentPaneLength"/> at the placement edge (drawn last, over the content); a dismiss
/// layer covers the content only while light dismiss is active and closes the pane when pressed.
/// </summary>
public class DrawingSplitViewPanel : DrawingPanel
{
    public static readonly BindableProperty<DrawingElement, SplitViewPanelRole> RoleProperty =
        BindableProperty<DrawingElement, SplitViewPanelRole>.CreateAttached("Role", SplitViewPanelRole.Content,
            propertyChanged: static (child, _, _) => child.VisualParent?.InvalidateMeasure());
    public static SplitViewPanelRole GetRole(DrawingElement element) => element.GetValue(RoleProperty);
    public static void SetRole(DrawingElement element, SplitViewPanelRole value) => element.SetValue(RoleProperty, value);

    private static SplitViewPanelRole Role(IDrawingElement child) => child is DrawingElement element ? GetRole(element) : SplitViewPanelRole.Content;
    private DrawingSplitView? Owner => DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingSplitView;
    private DrawingSplitView? _observed;

    private void Observe()
    {
        var owner = Owner;
        if (ReferenceEquals(owner, _observed)) return;
        if (_observed is not null) _observed.PropertyChanged -= OwnerChanged;
        _observed = owner;
        if (owner is not null) owner.PropertyChanged += OwnerChanged;
    }
    private void OwnerChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DrawingSplitView.IsPaneOpen) or nameof(DrawingSplitView.DisplayMode) or nameof(DrawingSplitView.PanePlacement)
            or nameof(DrawingSplitView.OpenPaneLength) or nameof(DrawingSplitView.CompactPaneLength) or null) InvalidateMeasure();
    }

    private (bool Horizontal, bool Far, double Pane, double Inset, bool Dismiss) State()
    {
        Observe();
        if (Owner is not { } owner) return (true, false, 0, 0, false);
        var placement = owner.PanePlacement;
        var horizontal = placement is SplitViewPanePlacement.Left or SplitViewPanePlacement.Right;
        var far = placement is SplitViewPanePlacement.Right or SplitViewPanePlacement.Bottom;
        if (horizontal && DrawingFlowLayout.IsRightToLeft(owner)) far = !far;
        return (horizontal, far, owner.CurrentPaneLength, owner.ContentInset, owner.IsLightDismissActive);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        var state = State(); double width = 0, height = 0;
        foreach (var child in Children.ToArray())
        {
            if (IsDisposed) break;
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, this)) continue;
            var role = Role(child);
            if (role == SplitViewPanelRole.Pane)
            {
                if (state.Horizontal) child.Measure(state.Pane, constraint.Height); else child.Measure(constraint.Width, state.Pane);
                if (state.Horizontal) { width = Math.Max(width, state.Pane); height = Math.Max(height, child.DesiredSize.Height); }
                else { height = Math.Max(height, state.Pane); width = Math.Max(width, child.DesiredSize.Width); }
                continue;
            }
            var w = state.Horizontal ? Math.Max(0, constraint.Width - state.Inset) : constraint.Width;
            var h = state.Horizontal ? constraint.Height : Math.Max(0, constraint.Height - state.Inset);
            child.Measure(w, h);
            if (role == SplitViewPanelRole.Content)
            {
                if (state.Horizontal) { width = Math.Max(width, child.DesiredSize.Width + state.Inset); height = Math.Max(height, child.DesiredSize.Height); }
                else { height = Math.Max(height, child.DesiredSize.Height + state.Inset); width = Math.Max(width, child.DesiredSize.Width); }
            }
        }
        return new Size(width, height);
    }

    protected override void ArrangeOverride(Size size)
    {
        var state = State();
        Rect Band(double length) => state.Horizontal
            ? new Rect(state.Far ? size.Width - length : 0, 0, length, size.Height)
            : new Rect(0, state.Far ? size.Height - length : 0, size.Width, length);
        var content = state.Horizontal
            ? new Rect(state.Far ? 0 : state.Inset, 0, Math.Max(0, size.Width - state.Inset), size.Height)
            : new Rect(0, state.Far ? 0 : state.Inset, size.Width, Math.Max(0, size.Height - state.Inset));
        foreach (var child in Children.ToArray())
        {
            if (IsDisposed) break;
            if (child.IsDisposed || !ReferenceEquals(child.VisualParent, this)) continue;
            switch (Role(child))
            {
                case SplitViewPanelRole.Pane:
                    child.Arrange(Band(state.Pane));
                    _observed?.FocusArrangedPane(child);
                    break;
                case SplitViewPanelRole.DismissLayer:
                    child.Arrange(state.Dismiss ? new Rect(0, 0, size.Width, size.Height) : new Rect(0, 0, 0, 0));
                    if (child is DrawingElement layer) { layer.IsHitTestVisible = state.Dismiss; Hook(layer); }
                    break;
                default: child.Arrange(content); break;
            }
        }
    }

    private readonly HashSet<DrawingElement> _hooked = new();
    private void Hook(DrawingElement layer)
    {
        if (!_hooked.Add(layer)) return;
        layer.PointerPressed += (_, e) => { if (_observed?.LightDismiss() == true && e is not null) e.Handled = true; };
    }

    protected override void OnDispose()
    {
        if (_observed is not null) _observed.PropertyChanged -= OwnerChanged;
        _observed = null; base.OnDispose();
    }
}
