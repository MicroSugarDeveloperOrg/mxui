using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Shared typed subscriptions for the single/multiple selection templates.</summary>
internal static class AntDesignSelectMetrics
{
    internal static readonly BindableProperty<DrawingElement, double> Height = BindableProperty<DrawingElement, double>.Create("SelectHeightMetric", 32d, options: BindablePropertyOptions.AffectsMeasure);
    internal static readonly BindableProperty<DrawingElement, double> Font = BindableProperty<DrawingElement, double>.Create("SelectFontMetric", 14d, options: BindablePropertyOptions.AffectsMeasure);
    internal static readonly BindableProperty<DrawingElement, CornerRadius> Radius = BindableProperty<DrawingElement, CornerRadius>.Create("SelectRadiusMetric", new CornerRadius(6));
    internal static readonly BindableProperty<DrawingElement, Thickness> Padding = BindableProperty<DrawingElement, Thickness>.Create("SelectPaddingMetric", new Thickness(11, 0), options: BindablePropertyOptions.AffectsMeasure);
    internal static readonly BindableProperty<DrawingElement, Thickness> MultiplePadding = BindableProperty<DrawingElement, Thickness>.Create("MultiSelectPaddingMetric", new Thickness(4, 3), options: BindablePropertyOptions.AffectsMeasure);
    internal static readonly BindableProperty<DrawingElement, double> Gap = BindableProperty<DrawingElement, double>.Create("SelectGapMetric", 4d);
    internal static bool Contains(BindableProperty property) => property == Height || property == Font || property == Radius || property == Padding || property == MultiplePadding || property == Gap;
    internal static void Attach(DrawingElement part)
    {
        part.SetDynamicResource(Height, AntDesignComponentTokens.SelectHeight.Name); part.SetDynamicResource(Font, AntDesignComponentTokens.SelectFontSize.Name);
        part.SetDynamicResource(Radius, AntDesignComponentTokens.SelectRadius.Name); part.SetDynamicResource(Padding, AntDesignComponentTokens.SelectPadding.Name);
        part.SetDynamicResource(MultiplePadding, AntDesignComponentTokens.MultiSelectPadding.Name); part.SetDynamicResource(Gap, AntDesignComponentTokens.SelectGap.Name);
    }
    internal static double SizeScale(InputSize size) => size == InputSize.Small ? .75 : size == InputSize.Large ? 1.25 : 1;
    internal static double FontSize(DrawingElement part, InputSize size) => part.GetValue(Font) * (size == InputSize.Large ? 16d / 14 : 1);
    internal static CornerRadius Corners(DrawingElement part, InputSize size, InputVariant variant)
    {
        var radius = part.GetValue(Radius); var scale = variant == InputVariant.Underlined ? 0 : size == InputSize.Small ? 2d / 3 : size == InputSize.Large ? 4d / 3 : 1;
        return radius.Scale(scale);
    }
    internal static Thickness Insets(DrawingElement part, InputSize size)
    { var padding = part.GetValue(Padding); var scale = size == InputSize.Small ? 7d / 11 : 1; return new(padding.Left * scale, padding.Top, padding.Right * scale, padding.Bottom); }
}
