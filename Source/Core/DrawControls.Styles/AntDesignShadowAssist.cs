using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Null retains the template's lightweight shadow; Empty explicitly removes it.</summary>
internal static class AntDesignShadowAssist
{
    internal static readonly BindableProperty<DrawingElement, DrawingBoxShadowCollection?> OverrideProperty =
        BindableProperty<DrawingElement, DrawingBoxShadowCollection?>.Create("ShadowOverride", null,
            propertyChanged: static (part, _, shadow) =>
            {
                Apply(part, shadow);
            });
    internal static void Apply(DrawingElement part, DrawingBoxShadowCollection? shadow)
    {
        if (part is DrawingBorder border)
        {
            if (shadow is null || border is AntDesignOverlayBorder { ShadowEnabled: false }) border.ClearValueFromProvider(DrawingBorder.BoxShadowProperty, OverrideProperty);
            else border.SetValueFromProvider(DrawingBorder.BoxShadowProperty, shadow, BindableValuePriority.Theme, OverrideProperty);
        }
        part.InvalidateArrange(); part.InvalidateVisual();
    }
    internal static DrawingBoxShadowCollection? GetOverride(DrawingElement element) => element.GetValue(OverrideProperty);
}
