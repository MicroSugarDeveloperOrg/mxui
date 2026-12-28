using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

[Flags]
public enum ToolTipTrigger { None = 0, Hover = 1, Focus = 2, Click = 4, ContextMenu = 8 }
public enum ToolTipPlacement { Top, TopLeft, TopRight, Bottom, BottomLeft, BottomRight, Left, LeftTop, LeftBottom, Right, RightTop, RightBottom }

/// <summary>Non-interactive anchored content; functionality does not depend on a theme library.</summary>
[DrawingPseudoClasses("open")]
public partial class DrawingToolTip : DrawingFlyout, IDrawingAnchoredPopupPlacement
{
    protected override IEnumerable<string> GetStyleStates()
    { foreach (var state in base.GetStyleStates()) yield return state; if (IsOpen) yield return "open"; } // ToolTip :open
    protected override bool IsPseudoClassSource(MicroSugar.Mxui.Data.BindableProperty property) => property == IsOpenProperty || base.IsPseudoClassSource(property);
    static DrawingToolTip()
    {
        PlacementProperty.OverrideMetadata<DrawingToolTip, PopupPlacement>(PopupPlacement.Top);
        IsHitTestVisibleProperty.OverrideMetadata<DrawingToolTip, bool>(false);
        IsLightDismissEnabledProperty.OverrideMetadata<DrawingToolTip, bool>(false);
    }
    public static readonly BindableProperty<DrawingElement, object?> TipProperty = BindableProperty<DrawingElement, object?>.CreateAttached("Tip", null);
    public static object? GetTip(DrawingElement e) => e.GetValue(TipProperty);
    public static void SetTip(DrawingElement e, object? value) => e.SetValue(TipProperty, value);
    public static readonly BindableProperty<DrawingElement, int> ShowDelayProperty = BindableProperty<DrawingElement, int>.CreateAttached("ShowDelay", 100, validateValue: static (_, v) => v >= 0);
    public static int GetShowDelay(DrawingElement e) => e.GetValue(ShowDelayProperty);
    public static void SetShowDelay(DrawingElement e, int value) => e.SetValue(ShowDelayProperty, value);
    /// <summary>Milliseconds after a tooltip closes during which moving to another element shows its tooltip without
    /// waiting for ShowDelay (standard ToolTip.BetweenShowDelay, default 100; 0 always waits).</summary>
    public static readonly BindableProperty<DrawingElement, int> BetweenShowDelayProperty = BindableProperty<DrawingElement, int>.CreateAttached("BetweenShowDelay", 100, validateValue: static (_, v) => v >= 0);
    public static int GetBetweenShowDelay(DrawingElement e) => e.GetValue(BetweenShowDelayProperty);
    public static void SetBetweenShowDelay(DrawingElement e, int value) => e.SetValue(BetweenShowDelayProperty, value);
    /// <summary>Standard ToolTip.ServiceEnabled (inherited): false suppresses the tips of this element and its descendants.</summary>
    public static readonly BindableProperty<DrawingElement, bool> ServiceEnabledProperty = BindableProperty<DrawingElement, bool>.CreateAttached("ServiceEnabled", true, inherits: true);
    public static bool GetServiceEnabled(DrawingElement e) => e.GetValue(ServiceEnabledProperty);
    public static void SetServiceEnabled(DrawingElement e, bool value) => e.SetValue(ServiceEnabledProperty, value);
    /// <summary>Standard ToolTip.ShowOnDisabled (inherited): show tips while the element (or an ancestor) is disabled.</summary>
    public static readonly BindableProperty<DrawingElement, bool> ShowOnDisabledProperty = BindableProperty<DrawingElement, bool>.CreateAttached("ShowOnDisabled", false, inherits: true);
    public static bool GetShowOnDisabled(DrawingElement e) => e.GetValue(ShowOnDisabledProperty);
    public static void SetShowOnDisabled(DrawingElement e, bool value) => e.SetValue(ShowOnDisabledProperty, value);
    public static readonly BindableProperty<DrawingElement, int> HideDelayProperty = BindableProperty<DrawingElement, int>.CreateAttached("HideDelay", 100, validateValue: static (_, v) => v >= 0);
    public static int GetHideDelay(DrawingElement e) => e.GetValue(HideDelayProperty);
    public static void SetHideDelay(DrawingElement e, int value) => e.SetValue(HideDelayProperty, value);
    public static readonly BindableProperty<DrawingElement, ToolTipTrigger> TriggerProperty = BindableProperty<DrawingElement, ToolTipTrigger>.CreateAttached("Trigger", ToolTipTrigger.Hover,
        validateValue: static (_, v) => ((int)v & ~15) == 0);
    public static ToolTipTrigger GetTrigger(DrawingElement e) => e.GetValue(TriggerProperty);
    public static void SetTrigger(DrawingElement e, ToolTipTrigger value) => e.SetValue(TriggerProperty, value);
    /// <summary>Null maps the inherited Placement to centered Tooltip placement.</summary>
    // Attached (standard ToolTip.Placement): on a tooltip it is its own placement; on an element it places that element's tooltip.
    public static readonly BindableProperty<DrawingElement, ToolTipPlacement?> TipPlacementProperty = BindableProperty<DrawingElement, ToolTipPlacement?>.CreateAttached(typeof(DrawingToolTip), nameof(TipPlacement), null,
        validateValue: static (_, v) => v is null || (v >= ToolTipPlacement.Top && v <= ToolTipPlacement.RightBottom), options: BindablePropertyOptions.AffectsArrange);
    public ToolTipPlacement? TipPlacement { get => GetValue(TipPlacementProperty); set => SetValue(TipPlacementProperty, value); }
    public static readonly BindableProperty<DrawingToolTip, double> PlacementGapProperty = BindableProperty<DrawingToolTip, double>.Create(nameof(PlacementGap), 4d,
        validateValue: static (_, v) => DrawingRangeBase.Finite(v) && v >= 0, options: BindablePropertyOptions.AffectsArrange);
    public double PlacementGap { get => GetValue(PlacementGapProperty); set => SetValue(PlacementGapProperty, value); }
    public static readonly BindableProperty<DrawingToolTip, bool> PointAtCenterProperty = BindableProperty<DrawingToolTip, bool>.Create(nameof(PointAtCenter), false, options: BindablePropertyOptions.AffectsArrange);
    public bool PointAtCenter { get => GetValue(PointAtCenterProperty); set => SetValue(PointAtCenterProperty, value); }
    private static readonly BindablePropertyKey<DrawingToolTip, ToolTipPlacement> ActualPlacementKey = BindableProperty<DrawingToolTip, ToolTipPlacement>.CreateReadOnly(nameof(ActualPlacement), ToolTipPlacement.Top, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingToolTip, ToolTipPlacement> ActualPlacementProperty = ActualPlacementKey.BindableProperty;
    public ToolTipPlacement ActualPlacement { get => GetValue(ActualPlacementProperty); private set => SetValue(ActualPlacementKey, value); }
    /// <summary>Anchor point in popup-local coordinates, usable by third-party arrows and motion.</summary>
    private static readonly BindablePropertyKey<DrawingToolTip, Point> AnchorPointKey = BindableProperty<DrawingToolTip, Point>.CreateReadOnly(nameof(AnchorPoint), Point.Zero, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingToolTip, Point> AnchorPointProperty = AnchorPointKey.BindableProperty;
    public Point AnchorPoint { get => GetValue(AnchorPointProperty); private set => SetValue(AnchorPointKey, value); }
    internal static bool HasContent(object? value) => value is not null && (value is not string text || text.Length != 0);
    protected override bool CanPresent => HasContent(Content) || ContentTemplate is not null;
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == ContentProperty || property == ContentTemplateProperty) RefreshPopupPresentation();
    }
    Rect IDrawingAnchoredPopupPlacement.PlaceAtAnchor(Rect a, Size viewport, Size desired, bool rtl)
    {
        // A target-local anchor point (Placement="Pointer", a chart's hit point) replaces the target bounds: the arrow
        // points at it. Without this the tip sat over the whole target.
        if (PlacementAnchor is { } point) a = new Rect(a.Left + point.X, a.Top + point.Y, 0, 0);
        var p = TipPlacement ?? Placement switch { PopupPlacement.Bottom => ToolTipPlacement.Bottom, PopupPlacement.Left => ToolTipPlacement.Left, PopupPlacement.Right => ToolTipPlacement.Right, _ => ToolTipPlacement.Top };
        var bounds = DrawingPopupAnchorLayout.Place(a, viewport, desired, rtl, p, PlacementGap, PointAtCenter, HorizontalOffset, VerticalOffset, out var actual, out var anchor);
        ActualPlacement = actual; AnchorPoint = anchor; return bounds;
    }
    private static double Clamp(double v, double min, double max) => Math.Max(min, Math.Min(v, Math.Max(min, max)));
}
