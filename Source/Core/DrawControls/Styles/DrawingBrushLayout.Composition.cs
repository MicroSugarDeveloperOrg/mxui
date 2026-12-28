using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

internal static class DrawingBrushLayout
{
    internal static Brush? Compose(DrawingElement? target,Brush? image,Brush? color,DrawingBrushOptions options)
        =>Compose(target,image,color,options.Position,options.Size,options.Repeat,options.Origin,options.Clip);
    internal static bool HasFontLengths(DrawingBrushList<DrawingBrushPosition> positions, DrawingBrushList<DrawingBrushSize> sizes)
        => positions.Any(p => Font(p.X) || Font(p.Y)) || sizes.Any(s => Font(s.Width) || Font(s.Height));
    private static bool Font(DrawingLength? length) => length is { } value && value.HasContext;
    internal static Brush? Compose(DrawingElement? target, Brush? image, Brush? color, DrawingBrushList<DrawingBrushPosition> positions, DrawingBrushList<DrawingBrushSize> sizes,
        DrawingBrushList<DrawingBrushRepeat> repeats, DrawingBrushList<DrawingBrushBox> origins, DrawingBrushList<DrawingBrushBox> clips)
    {
        if (HasFontLengths(positions,sizes))
        {
            var font = target?.FontSize ?? 14; var root = target is null ? 14 : DrawingFontMetrics.RootFontSize(target, false);
            positions = DrawingBrushList<DrawingBrushPosition>.Computed(positions.Select(p => new DrawingBrushPosition(target is null?p.X.WithFonts(font,root):p.X.WithContext(target),target is null?p.Y.WithFonts(font,root):p.Y.WithContext(target))).ToArray());
            sizes = DrawingBrushList<DrawingBrushSize>.Computed(sizes.Select(s => new DrawingBrushSize(target is null?s.Width?.WithFonts(font,root):s.Width?.WithContext(target),target is null?s.Height?.WithFonts(font,root):s.Height?.WithContext(target), s.Mode)).ToArray());
        }
        Thickness Insets(DrawingBrushBox box) => target?.BrushBoxInsets(box) ?? Thickness.Zero;
        var count = image is DrawingLayeredBrush sourceLayers ? sourceLayers.Layers.Count : 1;
        if (image is not null && (image is MicroSugar.Mxui.Rendering.DrawingImageBrush || image is DrawingLayeredBrush bitmapLayers && bitmapLayers.Layers.Any(layer => layer is MicroSugar.Mxui.Rendering.DrawingImageBrush) ||
            positions.Any(p => p.X.Value != 0 || p.X.Offset != 0 || p.Y.Value != 0 || p.Y.Offset != 0) ||
            sizes.Any(s => s.Width is not null || s.Height is not null || s.Mode != DrawingBrushSizeMode.Explicit) ||
            repeats.Any(r => r.X != DrawingBrushRepeatMode.Repeat || r.Y != DrawingBrushRepeatMode.Repeat) ||
            Enumerable.Range(0, count).Any(i => !Insets(origins.Cycle(i)).Equals(Thickness.Zero) || !Insets(clips.Cycle(i)).Equals(Thickness.Zero))))
        {
            Brush Layer(Brush brush, int index) => new DrawingPlacedBrush(brush, positions.Cycle(index), sizes.Cycle(index), repeats.Cycle(index), Insets(origins.Cycle(index)), Insets(clips.Cycle(index)));
            image = image is DrawingLayeredBrush images ? new DrawingLayeredBrush(images.Layers.Select(Layer).ToArray()) : Layer(image, 0);
        }
        var colorInset = Insets(clips.Cycle(count - 1));
        if (color is not null && color is not SolidColorBrush { Color.A: 0 } && !colorInset.Equals(Thickness.Zero))
            color = new DrawingPlacedBrush(color, default, new(null, null), new(DrawingBrushRepeatMode.NoRepeat, DrawingBrushRepeatMode.NoRepeat), clipInset: colorInset);
        if (image is null) return color;
        return color is null || color is SolidColorBrush { Color.A: 0 } ? image :
            new DrawingLayeredBrush(image is DrawingLayeredBrush layers ? layers.Layers.Concat([color]).ToArray() : [image, color]);
    }
}
