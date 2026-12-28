using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingElement
{
    internal static readonly BindableProperty<DrawingElement, DrawingBrushList<DrawingBrushBox>> BackgroundOriginProperty =
        BindableProperty<DrawingElement, DrawingBrushList<DrawingBrushBox>>.Create(nameof(BackgroundOrigin),
            new(DrawingBrushBox.PaddingBox), validateValue: static (_, value) => ValidBackgroundBoxes(value), options: BindablePropertyOptions.AffectsRender);
    internal static readonly BindableProperty<DrawingElement, DrawingBrushList<DrawingBrushBox>> BackgroundClipProperty =
        BindableProperty<DrawingElement, DrawingBrushList<DrawingBrushBox>>.Create(nameof(BackgroundClip),
            new(DrawingBrushBox.BorderBox), validateValue: static (_, value) => ValidBackgroundBoxes(value), options: BindablePropertyOptions.AffectsRender);
    internal DrawingBrushList<DrawingBrushBox> BackgroundOrigin { get => GetValue(BackgroundOriginProperty); set => SetValue(BackgroundOriginProperty, value); }
    internal DrawingBrushList<DrawingBrushBox> BackgroundClip { get => GetValue(BackgroundClipProperty); set => SetValue(BackgroundClipProperty, value); }
    private static bool ValidBackgroundBoxes(DrawingBrushList<DrawingBrushBox>? value) => value is not null && value.All(box =>
        box is DrawingBrushBox.BorderBox or DrawingBrushBox.PaddingBox or DrawingBrushBox.ContentBox);
    internal Thickness BrushBoxInsets(DrawingBrushBox box)
    {
        if (box == DrawingBrushBox.BorderBox) return Thickness.Zero;
        var border = BorderThickness;
        if (box == DrawingBrushBox.PaddingBox) return border;
        // Bindable-property registration is typed and AOT-safe; no CLR member lookup
        // or catalogue of concrete controls is needed to read the used padding.
        var property = BindableProperty.FindRegistered(GetType(), "Padding");
        var padding = property?.PropertyType == typeof(Thickness) ? UsedBox(property) : Thickness.Zero;
        double Sum(double value, double inset) => value > double.MaxValue - inset ? double.MaxValue : value + inset;
        return new(Sum(padding.Left, border.Left), Sum(padding.Top, border.Top), Sum(padding.Right, border.Right), Sum(padding.Bottom, border.Bottom));
    }
    internal static readonly BindableProperty<DrawingElement, DrawingBrushList<DrawingBrushPosition>> BackgroundPositionProperty =
        BindableProperty<DrawingElement, DrawingBrushList<DrawingBrushPosition>>.Create(nameof(BackgroundPosition),
            new(new DrawingBrushPosition(default, default)), validateValue: static (_, value) => value is not null && value.All(p => DrawingLength.IsFinite(p.X) && DrawingLength.IsFinite(p.Y)), options: BindablePropertyOptions.AffectsRender);
    internal static readonly BindableProperty<DrawingElement, DrawingBrushList<DrawingBrushSize>> BackgroundSizeProperty =
        BindableProperty<DrawingElement, DrawingBrushList<DrawingBrushSize>>.Create(nameof(BackgroundSize),
            new(new DrawingBrushSize(null, null)), validateValue: static (_, value) => value is not null && value.All(s =>
                (s.Width is null || DrawingLength.IsFinite(s.Width.Value)) && (s.Height is null || DrawingLength.IsFinite(s.Height.Value)) &&
                s.Mode is DrawingBrushSizeMode.Explicit or DrawingBrushSizeMode.Cover or DrawingBrushSizeMode.Contain), options: BindablePropertyOptions.AffectsRender);
    internal static readonly BindableProperty<DrawingElement, DrawingBrushList<DrawingBrushRepeat>> BackgroundRepeatProperty =
        BindableProperty<DrawingElement, DrawingBrushList<DrawingBrushRepeat>>.Create(nameof(BackgroundRepeat),
            new(new DrawingBrushRepeat(DrawingBrushRepeatMode.Repeat, DrawingBrushRepeatMode.Repeat)), validateValue: static (_, value) => value is not null && value.All(r =>
                r.X is >= DrawingBrushRepeatMode.Repeat and <= DrawingBrushRepeatMode.Round &&
                r.Y is >= DrawingBrushRepeatMode.Repeat and <= DrawingBrushRepeatMode.Round), options: BindablePropertyOptions.AffectsRender);
    internal DrawingBrushList<DrawingBrushPosition> BackgroundPosition { get => GetValue(BackgroundPositionProperty); set => SetValue(BackgroundPositionProperty, value); }
    internal DrawingBrushList<DrawingBrushSize> BackgroundSize { get => GetValue(BackgroundSizeProperty); set => SetValue(BackgroundSizeProperty, value); }
    internal DrawingBrushList<DrawingBrushRepeat> BackgroundRepeat { get => GetValue(BackgroundRepeatProperty); set => SetValue(BackgroundRepeatProperty, value); }
}
