using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Standard inheritable text settings (TextElement.Foreground and the attached TextBlock.TextWrapping, TextTrimming,
/// TextAlignment, MaxLines, LineHeight, LineSpacing and BaselineOffset). Set on any element, they flow to every
/// descendant text block that has no value of its own: a text block's local, binding, style and template values win,
/// while its control-theme and default values yield to an ancestor's setting (so a theme's text colour does not hide
/// an inherited Foreground). Null (the default) leaves text blocks unchanged.
/// BaselineOffset places an element shown inline in text (InlineUIContainer): its baseline is that distance from its
/// top; 0 keeps the element's bottom on the baseline.
/// </summary>
public static class DrawingTextElement
{
    private static BindableProperty<DrawingElement, T?> Ambient<T>(string name, BindablePropertyOptions options, Func<DrawingElement, T?, bool>? validate = null) where T : struct
        => BindableProperty<DrawingElement, T?>.CreateAttached(typeof(DrawingTextElement), name, null, validateValue: validate, inherits: true, options: options);

    public static readonly BindableProperty<DrawingElement, Brush?> ForegroundProperty =
        BindableProperty<DrawingElement, Brush?>.CreateAttached(typeof(DrawingTextElement), "Foreground", null, inherits: true, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingElement, TextLayoutWrapping?> TextWrappingProperty = Ambient<TextLayoutWrapping>("TextWrapping", BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingElement, TextLayoutTrimming?> TextTrimmingProperty = Ambient<TextLayoutTrimming>("TextTrimming", BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingElement, TextLayoutAlignment?> TextAlignmentProperty = Ambient<TextLayoutAlignment>("TextAlignment", BindablePropertyOptions.AffectsArrange);
    public static readonly BindableProperty<DrawingElement, int?> MaxLinesProperty =
        Ambient<int>("MaxLines", BindablePropertyOptions.AffectsMeasure, static (_, v) => v is null or > 0);
    public static readonly BindableProperty<DrawingElement, double?> LineHeightProperty =
        Ambient<double>("LineHeight", BindablePropertyOptions.AffectsMeasure, static (_, v) => v is null || v > 0 && DrawingRangeBase.Finite(v.Value));
    public static readonly BindableProperty<DrawingElement, double?> LineSpacingProperty =
        Ambient<double>("LineSpacing", BindablePropertyOptions.AffectsMeasure, static (_, v) => v is null || DrawingRangeBase.Finite(v.Value));
    public static readonly BindableProperty<DrawingElement, double> BaselineOffsetProperty =
        BindableProperty<DrawingElement, double>.CreateAttached(typeof(DrawingTextElement), "BaselineOffset", 0d,
            validateValue: static (_, v) => DrawingRangeBase.Finite(v), inherits: true, options: BindablePropertyOptions.AffectsMeasure);

    // Forward to the existing inheritable properties. Attached and ordinary markup
    // must use the same value slot, binding and precedence.
    public static double GetFontSize(DrawingElement e) => e.FontSize;
    public static void SetFontSize(DrawingElement e, double value) => e.FontSize = value;
    public static FontFamily GetFontFamily(DrawingElement e) => e.FontFamily;
    public static void SetFontFamily(DrawingElement e, FontFamily value) => e.FontFamily = value;
    public static FontWeight GetFontWeight(DrawingElement e) => e.FontWeight;
    public static void SetFontWeight(DrawingElement e, FontWeight value) => e.FontWeight = value;
    public static FontStyle GetFontStyle(DrawingElement e) => e.FontStyle;
    public static void SetFontStyle(DrawingElement e, FontStyle value) => e.FontStyle = value;

    public static Brush? GetForeground(DrawingElement e) => e.GetValue(ForegroundProperty);
    public static void SetForeground(DrawingElement e, Brush? value) => e.SetValue(ForegroundProperty, value);
    public static TextLayoutWrapping? GetTextWrapping(DrawingElement e) => e.GetValue(TextWrappingProperty);
    public static void SetTextWrapping(DrawingElement e, TextLayoutWrapping? value) => e.SetValue(TextWrappingProperty, value);
    public static TextLayoutTrimming? GetTextTrimming(DrawingElement e) => e.GetValue(TextTrimmingProperty);
    public static void SetTextTrimming(DrawingElement e, TextLayoutTrimming? value) => e.SetValue(TextTrimmingProperty, value);
    public static TextLayoutAlignment? GetTextAlignment(DrawingElement e) => e.GetValue(TextAlignmentProperty);
    public static void SetTextAlignment(DrawingElement e, TextLayoutAlignment? value) => e.SetValue(TextAlignmentProperty, value);
    public static int? GetMaxLines(DrawingElement e) => e.GetValue(MaxLinesProperty);
    public static void SetMaxLines(DrawingElement e, int? value) => e.SetValue(MaxLinesProperty, value);
    public static double? GetLineHeight(DrawingElement e) => e.GetValue(LineHeightProperty);
    public static void SetLineHeight(DrawingElement e, double? value) => e.SetValue(LineHeightProperty, value);
    public static double? GetLineSpacing(DrawingElement e) => e.GetValue(LineSpacingProperty);
    public static void SetLineSpacing(DrawingElement e, double? value) => e.SetValue(LineSpacingProperty, value);
    public static double GetBaselineOffset(DrawingElement e) => e.GetValue(BaselineOffsetProperty);
    public static void SetBaselineOffset(DrawingElement e, double value) => e.SetValue(BaselineOffsetProperty, value);

    /// <summary>A text block's own value unless it only comes from its control theme or default and an ancestor set
    /// the inherited text setting.</summary>
    internal static T Resolve<T>(DrawingElement text, BindableProperty own, T value, BindableProperty<DrawingElement, T?> ambient) where T : struct
        => text.GetValueSource(own) is ValueSource.Default or ValueSource.Theme && text.GetValue(ambient) is { } inherited ? inherited : value;
    internal static T? Resolve<T>(DrawingElement text, BindableProperty own, T? value, BindableProperty<DrawingElement, T?> ambient) where T : struct
        => text.GetValueSource(own) is ValueSource.Default or ValueSource.Theme && text.GetValue(ambient) is { } inherited ? inherited : value;
    internal static Brush? ResolveForeground(DrawingElement text, BindableProperty own, Brush? value)
        => text.GetValueSource(own) is ValueSource.Default or ValueSource.Theme && text.GetValue(ForegroundProperty) is { } inherited ? inherited : value;
}

public partial class DrawingTextBlock
{
    // Values the layout and every presenter (canvas and Wasm DOM) use: the block's own unless only themed/default and an
    // ancestor set the inherited DrawingTextElement setting.
    internal Brush? EffectiveForeground => DrawingTextElement.ResolveForeground(this, ForegroundProperty, Foreground);
    internal TextLayoutWrapping EffectiveWrapping => DrawingTextElement.Resolve(this, WrappingProperty, Wrapping, DrawingTextElement.TextWrappingProperty);
    internal TextLayoutTrimming EffectiveTrimming => DrawingTextElement.Resolve(this, TrimmingProperty, Trimming, DrawingTextElement.TextTrimmingProperty);
    internal TextLayoutAlignment EffectiveTextAlignment => DrawingTextElement.Resolve(this, TextAlignmentProperty, TextAlignment, DrawingTextElement.TextAlignmentProperty);
    internal int? EffectiveMaxLines => DrawingTextElement.Resolve(this, MaxLinesProperty, MaxLines, DrawingTextElement.MaxLinesProperty);
    internal double? EffectiveLineHeight => DrawingTextElement.Resolve(this, LineHeightProperty, LineHeight, DrawingTextElement.LineHeightProperty);
    internal double EffectiveLineSpacing => DrawingTextElement.Resolve(this, LineSpacingProperty, LineSpacing, DrawingTextElement.LineSpacingProperty);
}
