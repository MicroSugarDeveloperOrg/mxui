using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Static, theme-owned editor metric subscriptions shared by numeric and date/time chrome.</summary>
internal static class AntDesignEditorMetrics
{
    internal static readonly BindableProperty<DrawingElement, double> Height = BindableProperty<DrawingElement, double>.Create("EditorHeightMetric", 32d, options: BindablePropertyOptions.AffectsMeasure);
    internal static readonly BindableProperty<DrawingElement, double> Font = BindableProperty<DrawingElement, double>.Create("EditorFontMetric", 14d, options: BindablePropertyOptions.AffectsMeasure);
    internal static readonly BindableProperty<DrawingElement, CornerRadius> Radius = BindableProperty<DrawingElement, CornerRadius>.Create("EditorRadiusMetric", new CornerRadius(6));
    internal static readonly BindableProperty<DrawingElement, Thickness> Padding = BindableProperty<DrawingElement, Thickness>.Create("EditorPaddingMetric", new Thickness(11, 4), options: BindablePropertyOptions.AffectsMeasure);
    internal static readonly BindableProperty<DrawingElement, TimeSpan> Duration = BindableProperty<DrawingElement, TimeSpan>.Create("EditorDurationMetric", TimeSpan.FromMilliseconds(200));
    internal static void Attach(DrawingElement part, bool number)
    {
        part.SetDynamicResource(Height, (number ? AntDesignComponentTokens.InputNumberHeight : AntDesignComponentTokens.PickerHeight).Name);
        part.SetDynamicResource(Font, (number ? AntDesignComponentTokens.InputNumberFontSize : AntDesignComponentTokens.PickerFontSize).Name);
        part.SetDynamicResource(Radius, (number ? AntDesignComponentTokens.InputNumberRadius : AntDesignComponentTokens.PickerRadius).Name);
        part.SetDynamicResource(Padding, (number ? AntDesignComponentTokens.InputNumberPadding : AntDesignComponentTokens.PickerPadding).Name);
        if (number) part.SetDynamicResource(Duration, AntDesignComponentTokens.InputNumberMotionDuration.Name);
    }
    internal static double Scale(InputSize size) => size == InputSize.Small ? .75 : size == InputSize.Large ? 1.25 : 1;
    internal static double FontSize(DrawingElement part, InputSize size) => part.GetValue(Font) * (size == InputSize.Large ? 16d/14 : 1);
    internal static CornerRadius Corners(DrawingElement part, InputSize size, InputVariant variant) => part.GetValue(Radius).Scale(variant == InputVariant.Underlined ? 0 : size == InputSize.Small ? 2d/3 : size == InputSize.Large ? 4d/3 : 1);
}
