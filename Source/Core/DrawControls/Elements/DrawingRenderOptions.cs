using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Standard RenderOptions for drawing elements: inherited quality hints for an element and its descendants. Unset (null)
/// keeps each consumer's own setting.
/// </summary>
public static class DrawingRenderOptions
{
    /// <summary>Standard RenderOptions.BitmapInterpolationMode: image sampling for descendant image views without a
    /// Sampling of their own (None = Nearest, Low/Medium = Linear, HighQuality = the backend's best smoothing).</summary>
    public static readonly BindableProperty<DrawingElement, ImageSampling?> BitmapInterpolationModeProperty =
        BindableProperty<DrawingElement, ImageSampling?>.CreateAttached(typeof(DrawingRenderOptions), "BitmapInterpolationMode", null,
            validateValue: static (_, value) => value is null or ImageSampling.Linear or ImageSampling.Nearest or ImageSampling.HighQuality,
            inherits: true, options: BindablePropertyOptions.AffectsRender);
    public static ImageSampling? GetBitmapInterpolationMode(DrawingElement element) => element.GetValue(BitmapInterpolationModeProperty);
    public static void SetBitmapInterpolationMode(DrawingElement element, ImageSampling? value) => element.SetValue(BitmapInterpolationModeProperty, value);

    /// <summary>Standard RenderOptions.EdgeMode: Aliased draws the shapes of this element and its descendants without edge
    /// antialiasing on backends with the capability; text is unaffected.</summary>
    public static readonly BindableProperty<DrawingElement, EdgeMode> EdgeModeProperty =
        BindableProperty<DrawingElement, EdgeMode>.CreateAttached(typeof(DrawingRenderOptions), "EdgeMode", EdgeMode.Unspecified,
            validateValue: static (_, value) => value is >= EdgeMode.Unspecified and <= EdgeMode.Aliased,
            inherits: true, options: BindablePropertyOptions.AffectsRender);
    public static EdgeMode GetEdgeMode(DrawingElement element) => element.GetValue(EdgeModeProperty);
    public static void SetEdgeMode(DrawingElement element, EdgeMode value) => element.SetValue(EdgeModeProperty, value);

    /// <summary>Standard TextOptions.TextRenderingMode (inherited).</summary>
    public static readonly BindableProperty<DrawingElement, TextRenderingMode> TextRenderingModeProperty =
        BindableProperty<DrawingElement, TextRenderingMode>.CreateAttached(typeof(DrawingRenderOptions), "TextRenderingMode", TextRenderingMode.Unspecified,
            validateValue: static (_, value) => value is >= TextRenderingMode.Unspecified and <= TextRenderingMode.Alias,
            inherits: true, options: BindablePropertyOptions.AffectsRender);
    public static TextRenderingMode GetTextRenderingMode(DrawingElement element) => element.GetValue(TextRenderingModeProperty);
    public static void SetTextRenderingMode(DrawingElement element, TextRenderingMode value) => element.SetValue(TextRenderingModeProperty, value);

    /// <summary>Standard TextOptions.TextHintingMode (inherited).</summary>
    public static readonly BindableProperty<DrawingElement, TextHintingMode> TextHintingModeProperty =
        BindableProperty<DrawingElement, TextHintingMode>.CreateAttached(typeof(DrawingRenderOptions), "TextHintingMode", TextHintingMode.Unspecified,
            validateValue: static (_, value) => value is >= TextHintingMode.Unspecified and <= TextHintingMode.Strong,
            inherits: true, options: BindablePropertyOptions.AffectsRender);
    public static TextHintingMode GetTextHintingMode(DrawingElement element) => element.GetValue(TextHintingModeProperty);
    public static void SetTextHintingMode(DrawingElement element, TextHintingMode value) => element.SetValue(TextHintingModeProperty, value);

    /// <summary>Standard TextOptions.BaselinePixelAlignment (inherited).</summary>
    public static readonly BindableProperty<DrawingElement, BaselinePixelAlignment> BaselinePixelAlignmentProperty =
        BindableProperty<DrawingElement, BaselinePixelAlignment>.CreateAttached(typeof(DrawingRenderOptions), "BaselinePixelAlignment", BaselinePixelAlignment.Unspecified,
            validateValue: static (_, value) => value is >= BaselinePixelAlignment.Unspecified and <= BaselinePixelAlignment.Unaligned,
            inherits: true, options: BindablePropertyOptions.AffectsRender);
    public static BaselinePixelAlignment GetBaselinePixelAlignment(DrawingElement element) => element.GetValue(BaselinePixelAlignmentProperty);
    public static void SetBaselinePixelAlignment(DrawingElement element, BaselinePixelAlignment value) => element.SetValue(BaselinePixelAlignmentProperty, value);

    internal static DrawingTextOptions TextOptions(DrawingElement element) => new(element.GetValue(TextRenderingModeProperty),
        element.GetValue(TextHintingModeProperty), element.GetValue(BaselinePixelAlignmentProperty));
}
