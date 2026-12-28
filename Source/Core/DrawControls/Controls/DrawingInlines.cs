using System.Collections.ObjectModel;
using System.Collections.Specialized;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Standard XAML text inline (Run, Span, Bold, Italic, Underline, LineBreak). Inlines are bindable, non-visual
/// declarations: a <see cref="DrawingTextBlock"/> flattens its <see cref="DrawingTextBlock.Inlines"/> into its rich
/// text and rebuilds it when any inline changes. Unset formatting inherits from the enclosing span or the text block.
/// </summary>
public abstract class DrawingInline : BindableObject
{
    public static readonly BindableProperty<DrawingInline, string?> FontFamilyProperty = BindableProperty<DrawingInline, string?>.Create(nameof(FontFamily), null);
    public static readonly BindableProperty<DrawingInline, double?> FontSizeProperty =
        BindableProperty<DrawingInline, double?>.Create(nameof(FontSize), null, validateValue: static (_, v) => v is null || v > 0 && !double.IsInfinity(v.Value));
    public static readonly BindableProperty<DrawingInline, FontWeight?> FontWeightProperty = BindableProperty<DrawingInline, FontWeight?>.Create(nameof(FontWeight), null);
    public static readonly BindableProperty<DrawingInline, FontStyle?> FontStyleProperty = BindableProperty<DrawingInline, FontStyle?>.Create(nameof(FontStyle), null);
    public static readonly BindableProperty<DrawingInline, FontStretch?> FontStretchProperty = BindableProperty<DrawingInline, FontStretch?>.Create(nameof(FontStretch), null,
        validateValue: static (_, v) => v is null or (>= Typography.FontStretch.UltraCondensed and <= Typography.FontStretch.UltraExpanded));
    public static readonly BindableProperty<DrawingInline, double?> LetterSpacingProperty =
        BindableProperty<DrawingInline, double?>.Create(nameof(LetterSpacing), null, validateValue: static (_, v) => v is null || !double.IsInfinity(v.Value) && !double.IsNaN(v.Value));
    public static readonly BindableProperty<DrawingInline, FontFeatureCollection?> FontFeaturesProperty = BindableProperty<DrawingInline, FontFeatureCollection?>.Create(nameof(FontFeatures), null);
    public static readonly BindableProperty<DrawingInline, Brush?> ForegroundProperty = BindableProperty<DrawingInline, Brush?>.Create(nameof(Foreground), null);
    /// <summary>Standard TextElement.Background on inlines: a highlight behind the text; null inherits the enclosing span's.</summary>
    public static readonly BindableProperty<DrawingInline, Brush?> BackgroundProperty = BindableProperty<DrawingInline, Brush?>.Create(nameof(Background), null);
    public Brush? Background { get => GetValue(BackgroundProperty); set => SetValue(BackgroundProperty, value); }
    public static readonly BindableProperty<DrawingInline, TextDecorationKind?> TextDecorationsProperty =
        BindableProperty<DrawingInline, TextDecorationKind?>.Create(nameof(TextDecorations), null);
    public string? FontFamily { get => GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }
    public double? FontSize { get => GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    public FontWeight? FontWeight { get => GetValue(FontWeightProperty); set => SetValue(FontWeightProperty, value); }
    public FontStyle? FontStyle { get => GetValue(FontStyleProperty); set => SetValue(FontStyleProperty, value); }
    public FontStretch? FontStretch { get => GetValue(FontStretchProperty); set => SetValue(FontStretchProperty, value); }
    /// <summary>Extra space after each text element in logical pixels; null inherits.</summary>
    public double? LetterSpacing { get => GetValue(LetterSpacingProperty); set => SetValue(LetterSpacingProperty, value); }
    public FontFeatureCollection? FontFeatures { get => GetValue(FontFeaturesProperty); set => SetValue(FontFeaturesProperty, value); }
    /// <summary>Text color; solid colors apply to the text (other brushes fall back to the inherited color).</summary>
    public Brush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public TextDecorationKind? TextDecorations { get => GetValue(TextDecorationsProperty); set => SetValue(TextDecorationsProperty, value); }
    public static readonly BindableProperty<DrawingInline, BaselineAlignment?> BaselineAlignmentProperty =
        BindableProperty<DrawingInline, BaselineAlignment?>.Create(nameof(BaselineAlignment), null,
            validateValue: static (_, value) => value is null || (uint)value.Value <= (uint)Rendering.BaselineAlignment.Superscript);
    /// <summary>Standard Inline.BaselineAlignment (e.g. Superscript, Subscript); null inherits the enclosing span's
    /// alignment, Baseline at the text block.</summary>
    public BaselineAlignment? BaselineAlignment { get => GetValue(BaselineAlignmentProperty); set => SetValue(BaselineAlignmentProperty, value); }

    /// <summary>Raised when this inline or a nested inline changes.</summary>
    internal event EventHandler? Changed;
    internal void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    { base.OnBindablePropertyValueChanged(property, oldValue, newValue); RaiseChanged(); }

    /// <summary>Defaults a span type contributes when the property is not set (Bold, Italic, Underline).</summary>
    private protected virtual FontWeight? ImpliedWeight => null;
    private protected virtual FontStyle? ImpliedStyle => null;
    private protected virtual TextDecorationKind? ImpliedDecorations => null;

    internal InlineFormat Resolve(InlineFormat inherited) => new(
        FontFamily ?? inherited.Family, FontSize ?? inherited.Size, FontWeight ?? ImpliedWeight ?? inherited.Weight,
        FontStyle ?? ImpliedStyle ?? inherited.Style, Foreground is SolidColorBrush solid ? solid.Color : inherited.Color,
        TextDecorations ?? (ImpliedDecorations is { } implied ? inherited.Decorations | implied : inherited.Decorations),
        FontStretch ?? inherited.Stretch, LetterSpacing ?? inherited.LetterSpacing, FontFeatures ?? inherited.Features,
        BaselineAlignment ?? inherited.Alignment, Background ?? inherited.Background);

    internal abstract void Flatten(List<RichTextRun> runs, InlineFormat inherited, FontDescriptor baseFont);
}

/// <summary>Resolved formatting while flattening inlines; null family/size/weight/style/color means the text block's.</summary>
internal readonly record struct InlineFormat(string? Family, double? Size, FontWeight? Weight, FontStyle? Style, Color? Color, TextDecorationKind Decorations,
    FontStretch? Stretch = null, double? LetterSpacing = null, FontFeatureCollection? Features = null,
    BaselineAlignment Alignment = BaselineAlignment.Baseline, Brush? Background = null)
{
    internal TextRunStyle? ToStyle(FontDescriptor baseFont)
    {
        var typography = Stretch is not null || LetterSpacing is not null || Features is not null;
        if (Family is null && Size is null && Weight is null && Style is null && !typography && Color is null && Decorations == TextDecorationKind.None &&
            Alignment == BaselineAlignment.Baseline && Background is null) return null;
        FontDescriptor? font = Family is null && Size is null && Weight is null && Style is null && !typography ? null :
            (Family is null ? baseFont : baseFont.WithFamily(Typography.FontFamily.Installed(Family)))
                .WithFontSize(Size ?? baseFont.FontSize).WithWeight(Weight ?? baseFont.Weight).WithStyle(Style ?? baseFont.Style)
                .WithTypography(Stretch ?? baseFont.Stretch, LetterSpacing ?? baseFont.LetterSpacing, Features ?? baseFont.Features);
        return new TextRunStyle(font, Color) { Decorations = Decorations, BaselineAlignment = Alignment, Background = Background };
    }
}

/// <summary>Standard XAML Run: a piece of text with optional formatting.</summary>
[MicroSugar.Mxui.Markup.ContentProperty(nameof(Text))]
public class DrawingRun : DrawingInline
{
    public static readonly BindableProperty<DrawingRun, string?> TextProperty = BindableProperty<DrawingRun, string?>.Create(nameof(Text), null);
    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public DrawingRun() { }
    public DrawingRun(string? text) => Text = text;
    internal override void Flatten(List<RichTextRun> runs, InlineFormat inherited, FontDescriptor baseFont)
    {
        if (string.IsNullOrEmpty(Text)) return;
        runs.Add(new RichTextRun(Text!, Resolve(inherited).ToStyle(baseFont)));
    }
}

/// <summary>Standard XAML Span: a group of inlines sharing formatting.</summary>
[MicroSugar.Mxui.Markup.ContentProperty(nameof(Inlines))]
public class DrawingSpan : DrawingInline
{
    public DrawingSpan() { Inlines = new DrawingInlineCollection(); Inlines.Changed += (_, _) => RaiseChanged(); }
    public DrawingInlineCollection Inlines { get; }
    internal override void Flatten(List<RichTextRun> runs, InlineFormat inherited, FontDescriptor baseFont)
    {
        var format = Resolve(inherited);
        foreach (var inline in Inlines) inline.Flatten(runs, format, baseFont);
    }
}

/// <summary>Standard XAML Bold: a span with bold weight.</summary>
public sealed class DrawingBold : DrawingSpan { private protected override FontWeight? ImpliedWeight => Typography.FontWeight.Bold; }
/// <summary>Standard XAML Italic: a span with italic style.</summary>
public sealed class DrawingItalic : DrawingSpan { private protected override FontStyle? ImpliedStyle => Typography.FontStyle.Italic; }
/// <summary>Standard XAML Underline: a span with an underline (added to inherited decorations).</summary>
public sealed class DrawingUnderline : DrawingSpan { private protected override TextDecorationKind? ImpliedDecorations => TextDecorationKind.Underline; }

/// <summary>Standard XAML LineBreak.</summary>
public sealed class DrawingLineBreak : DrawingInline
{
    internal override void Flatten(List<RichTextRun> runs, InlineFormat inherited, FontDescriptor baseFont) => runs.Add(new RichTextRun("\n", Resolve(inherited).ToStyle(baseFont)));
}

/// <summary>Inlines of a text block or span. Adding a string adds a <see cref="DrawingRun"/>.</summary>
public sealed class DrawingInlineCollection : ObservableCollection<DrawingInline>
{
    internal event EventHandler? Changed;
    public void Add(string text) => Add(new DrawingRun(text));
    protected override void InsertItem(int index, DrawingInline item)
    { if (item is null) throw new ArgumentNullException(nameof(item)); base.InsertItem(index, item); item.Changed += ItemChanged; }
    protected override void SetItem(int index, DrawingInline item)
    { if (item is null) throw new ArgumentNullException(nameof(item)); this[index].Changed -= ItemChanged; base.SetItem(index, item); item.Changed += ItemChanged; }
    protected override void RemoveItem(int index) { this[index].Changed -= ItemChanged; base.RemoveItem(index); }
    protected override void ClearItems() { foreach (var item in this) item.Changed -= ItemChanged; base.ClearItems(); }
    protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e) { base.OnCollectionChanged(e); Changed?.Invoke(this, EventArgs.Empty); }
    private void ItemChanged(object? sender, EventArgs e) => Changed?.Invoke(this, EventArgs.Empty);
}
