using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

// Standard ContentPresenter text settings (TextWrapping, TextTrimming, TextAlignment, LineHeight, MaxLines): they apply
// to the text block the presenter generates for string / scalar content. Null leaves the text block's own default.
public partial class DrawingContentPresenter
{
    public static readonly BindableProperty<DrawingContentPresenter, TextLayoutWrapping?> WrappingProperty =
        BindableProperty<DrawingContentPresenter, TextLayoutWrapping?>.Create(nameof(Wrapping), null, propertyChanged: static (p, _, _) => p.RefreshAppearance());
    public static readonly BindableProperty<DrawingContentPresenter, TextLayoutTrimming?> TrimmingProperty =
        BindableProperty<DrawingContentPresenter, TextLayoutTrimming?>.Create(nameof(Trimming), null, propertyChanged: static (p, _, _) => p.RefreshAppearance());
    public static readonly BindableProperty<DrawingContentPresenter, TextLayoutAlignment?> TextAlignmentProperty =
        BindableProperty<DrawingContentPresenter, TextLayoutAlignment?>.Create(nameof(TextAlignment), null, propertyChanged: static (p, _, _) => p.RefreshAppearance());
    public static readonly BindableProperty<DrawingContentPresenter, double?> LineHeightProperty =
        BindableProperty<DrawingContentPresenter, double?>.Create(nameof(LineHeight), null, propertyChanged: static (p, _, _) => p.RefreshAppearance());
    public static readonly BindableProperty<DrawingContentPresenter, int?> MaxLinesProperty =
        BindableProperty<DrawingContentPresenter, int?>.Create(nameof(MaxLines), null, validateValue: static (_, v) => v is null or >= 0, propertyChanged: static (p, _, _) => p.RefreshAppearance());

    public TextLayoutWrapping? Wrapping { get => GetValue(WrappingProperty); set => SetValue(WrappingProperty, value); }
    public TextLayoutTrimming? Trimming { get => GetValue(TrimmingProperty); set => SetValue(TrimmingProperty, value); }
    public TextLayoutAlignment? TextAlignment { get => GetValue(TextAlignmentProperty); set => SetValue(TextAlignmentProperty, value); }
    public double? LineHeight { get => GetValue(LineHeightProperty); set => SetValue(LineHeightProperty, value); }
    public int? MaxLines { get => GetValue(MaxLinesProperty); set => SetValue(MaxLinesProperty, value); }

    private void ApplyTextSettings(DrawingTextBlock text)
    {
        if (Wrapping is { } wrapping) text.Wrapping = wrapping;
        if (Trimming is { } trimming) text.Trimming = trimming;
        if (TextAlignment is { } alignment) text.TextAlignment = alignment;
        if (LineHeight is { } lineHeight) text.LineHeight = lineHeight;
        if (MaxLines is { } maxLines) text.MaxLines = maxLines;
    }
}
