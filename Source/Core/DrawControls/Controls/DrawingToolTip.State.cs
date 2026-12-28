using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard attached ToolTip.IsOpen / ShouldUseOverlayLayer / CustomPopupPlacementCallback on the element that owns
// the tooltip. TipIsOpen is two-way: setting it opens (and keeps open, like a click-latched tip) or closes the
// element's tooltip through its scene's tooltip service, and the service writes it back whenever it opens or closes
// that element's tooltip for any reason. TipShouldUseOverlayLayer presents the tip in the scene instead of a native
// popup surface; TipCustomPopupPlacementCallback places it. Both apply when the tip opens.
public partial class DrawingToolTip
{
    public static readonly BindableProperty<DrawingElement, bool> TipIsOpenProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached(typeof(DrawingToolTip), "TipIsOpen", false,
            propertyChanged: static (element, _, open) => TipIsOpenChanged(element, open));
    public static bool GetTipIsOpen(DrawingElement e) => e.GetValue(TipIsOpenProperty);
    public static void SetTipIsOpen(DrawingElement e, bool value) => e.SetValue(TipIsOpenProperty, value);

    public static readonly BindableProperty<DrawingElement, bool> TipShouldUseOverlayLayerProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached(typeof(DrawingToolTip), "TipShouldUseOverlayLayer", false);
    public static bool GetTipShouldUseOverlayLayer(DrawingElement e) => e.GetValue(TipShouldUseOverlayLayerProperty);
    public static void SetTipShouldUseOverlayLayer(DrawingElement e, bool value) => e.SetValue(TipShouldUseOverlayLayerProperty, value);

    public static readonly BindableProperty<DrawingElement, CustomPopupPlacementCallback?> TipCustomPopupPlacementCallbackProperty =
        BindableProperty<DrawingElement, CustomPopupPlacementCallback?>.CreateAttached(typeof(DrawingToolTip), "TipCustomPopupPlacementCallback", null);
    public static CustomPopupPlacementCallback? GetTipCustomPopupPlacementCallback(DrawingElement e) => e.GetValue(TipCustomPopupPlacementCallbackProperty);
    public static void SetTipCustomPopupPlacementCallback(DrawingElement e, CustomPopupPlacementCallback? value) => e.SetValue(TipCustomPopupPlacementCallbackProperty, value);

    [ThreadStatic] private static DrawingElement? s_publishing;
    private static void TipIsOpenChanged(DrawingElement element, bool open)
    {
        if (ReferenceEquals(s_publishing, element)) return;
        if (DrawingAdornerLayer.SceneOf(element) is not { } scene) return;
        if (open) scene.OpenToolTip(element); else scene.CloseToolTip(element);
    }
    /// <summary>Reflects the service's state on the element without re-entering it.</summary>
    internal static void PublishTipIsOpen(DrawingElement element, bool open)
    {
        if (element.IsDisposed || element.GetValue(TipIsOpenProperty) == open) return;
        var previous = s_publishing; s_publishing = element;
        try { element.SetValue(TipIsOpenProperty, open); }
        finally { s_publishing = previous; }
    }
}
