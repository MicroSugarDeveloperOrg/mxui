using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard attached ToolTip placement settings on the element that owns the tooltip (ToolTip.Placement /
// HorizontalOffset / VerticalOffset). The tooltip service applies them to the tooltip it opens for that element, at
// template priority, so values set on an explicit DrawingToolTip itself still win.
public partial class DrawingToolTip
{
    public static readonly BindableProperty<DrawingElement, double> TipHorizontalOffsetProperty =
        BindableProperty<DrawingElement, double>.CreateAttached(typeof(DrawingToolTip), "TipHorizontalOffset", 0d, validateValue: static (_, v) => DrawingRangeBase.Finite(v));
    public static readonly BindableProperty<DrawingElement, double> TipVerticalOffsetProperty =
        BindableProperty<DrawingElement, double>.CreateAttached(typeof(DrawingToolTip), "TipVerticalOffset", 0d, validateValue: static (_, v) => DrawingRangeBase.Finite(v));
    public static ToolTipPlacement? GetTipPlacement(DrawingElement e) => e.GetValue(TipPlacementProperty);
    public static void SetTipPlacement(DrawingElement e, ToolTipPlacement? value) => e.SetValue(TipPlacementProperty, value);
    public static double GetTipHorizontalOffset(DrawingElement e) => e.GetValue(TipHorizontalOffsetProperty);
    public static void SetTipHorizontalOffset(DrawingElement e, double value) => e.SetValue(TipHorizontalOffsetProperty, value);
    public static double GetTipVerticalOffset(DrawingElement e) => e.GetValue(TipVerticalOffsetProperty);
    public static void SetTipVerticalOffset(DrawingElement e, double value) => e.SetValue(TipVerticalOffsetProperty, value);

    private static readonly object s_targetSettings = new();
    /// <summary>Applies the target element's attached placement settings to this tooltip (template priority).</summary>
    internal void ApplyTargetSettings(DrawingElement target)
    {
        Apply(TipPlacementProperty, TipPlacementProperty);
        Apply(TipHorizontalOffsetProperty, HorizontalOffsetProperty);
        Apply(TipVerticalOffsetProperty, VerticalOffsetProperty);
        Apply(TipCustomPopupPlacementCallbackProperty, CustomPopupPlacementCallbackProperty);
        if (!ReferenceEquals(target, this) && target.GetValue(TipShouldUseOverlayLayerProperty))
            SetValueFromProvider(PresentationModeProperty, DrawingPopupPresentationMode.Scene, BindableValuePriority.Template, s_targetSettings);
        else ClearValueFromProvider(PresentationModeProperty, s_targetSettings);
        void Apply(BindableProperty source, BindableProperty destination)
        {
            if (ReferenceEquals(target, this) || target.GetValueSource(source) == ValueSource.Default) ClearValueFromProvider(destination, s_targetSettings);
            else SetValueFromProvider(destination, target.GetValue(source), BindableValuePriority.Template, s_targetSettings);
        }
    }
}
