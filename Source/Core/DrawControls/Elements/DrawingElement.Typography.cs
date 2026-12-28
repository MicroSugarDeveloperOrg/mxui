using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingElement
{
    /// <summary>Inherited font family request for drawing descendants.</summary>
    public static readonly BindableProperty<DrawingElement, FontFamily> FontFamilyProperty =
        BindableProperty<DrawingElement, FontFamily>.Create(nameof(FontFamily),
            global::MicroSugar.Mxui.Typography.FontFamily.Application,
            validateValue: static (_, value) => value is not null,
            inherits: true, options: BindablePropertyOptions.AffectsMeasure | BindablePropertyOptions.AffectsRender);

    public static readonly BindableProperty<DrawingElement, double> FontSizeProperty =
        BindableProperty<DrawingElement, double>.Create(nameof(FontSize), 14d,
            validateValue: static (_, value) => value > 0 && !double.IsInfinity(value) && !double.IsNaN(value),
            inherits: true, options: BindablePropertyOptions.AffectsMeasure | BindablePropertyOptions.AffectsRender);

    public static readonly BindableProperty<DrawingElement, FontWeight> FontWeightProperty =
        BindableProperty<DrawingElement, FontWeight>.Create(nameof(FontWeight), FontWeight.Normal,
            validateValue: static (_, value) => value.IsValid(),
            inherits: true, options: BindablePropertyOptions.AffectsMeasure | BindablePropertyOptions.AffectsRender);

    public static readonly BindableProperty<DrawingElement, FontStyle> FontStyleProperty =
        BindableProperty<DrawingElement, FontStyle>.Create(nameof(FontStyle), FontStyle.Normal,
            validateValue: static (_, value) => value is FontStyle.Normal or FontStyle.Italic,
            inherits: true, options: BindablePropertyOptions.AffectsMeasure | BindablePropertyOptions.AffectsRender);

    /// <summary>Inherited width class request; platforms without a matching face keep the normal width.</summary>
    public static readonly BindableProperty<DrawingElement, FontStretch> FontStretchProperty =
        BindableProperty<DrawingElement, FontStretch>.Create(nameof(FontStretch), FontStretch.Normal,
            validateValue: static (_, value) => value is >= FontStretch.UltraCondensed and <= FontStretch.UltraExpanded,
            inherits: true, options: BindablePropertyOptions.AffectsMeasure | BindablePropertyOptions.AffectsRender);

    /// <summary>Inherited extra space after each text element, in logical pixels; negative values tighten.</summary>
    public static readonly BindableProperty<DrawingElement, double> LetterSpacingProperty =
        BindableProperty<DrawingElement, double>.Create(nameof(LetterSpacing), 0d,
            validateValue: static (_, value) => !double.IsInfinity(value) && !double.IsNaN(value),
            inherits: true, options: BindablePropertyOptions.AffectsMeasure | BindablePropertyOptions.AffectsRender);

    /// <summary>Inherited OpenType feature settings, written in XAML as "liga=0, smcp".</summary>
    public static readonly BindableProperty<DrawingElement, FontFeatureCollection> FontFeaturesProperty =
        BindableProperty<DrawingElement, FontFeatureCollection>.Create(nameof(FontFeatures), FontFeatureCollection.Empty,
            validateValue: static (_, value) => value is not null,
            inherits: true, options: BindablePropertyOptions.AffectsMeasure | BindablePropertyOptions.AffectsRender);

    public FontFamily FontFamily { get => GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }
    public double FontSize { get => GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    public FontWeight FontWeight { get => GetValue(FontWeightProperty); set => SetValue(FontWeightProperty, value); }
    public FontStyle FontStyle { get => GetValue(FontStyleProperty); set => SetValue(FontStyleProperty, value); }
    public FontStretch FontStretch { get => GetValue(FontStretchProperty); set => SetValue(FontStretchProperty, value); }
    public double LetterSpacing { get => GetValue(LetterSpacingProperty); set => SetValue(LetterSpacingProperty, value); }
    public FontFeatureCollection FontFeatures { get => GetValue(FontFeaturesProperty); set => SetValue(FontFeaturesProperty, value); }

    public FontDescriptor EffectiveFont => FontDescriptor.ForFamily(FontFamily, FontSize * SystemTextScale, FontWeight, FontStyle)
        .WithTypography(FontStretch, LetterSpacing * SystemTextScale, FontFeatures);
}
