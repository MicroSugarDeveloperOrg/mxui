using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Reuses the GPU text cache/tiling pipeline for native stroke coverage.
/// Immutable expanded-layout keys keep fill/stroke and different stroke styles independent.</summary>
public sealed class DrawingGlyphStrokeRasterizer : IMultilineDrawingGlyphRasterizer, IDrawingGlyphLayoutValidator, IFontCoverageSource
{
    IFontCoverage? IFontCoverageSource.FontCoverage => _inner as IFontCoverage ?? (_inner as IFontCoverageSource)?.FontCoverage;
    private static readonly ConditionalWeakTable<IDrawingGlyphRasterizer, DrawingGlyphStrokeRasterizer> Providers = new();
    private readonly IDrawingGlyphRasterizer _inner;
    private readonly ConditionalWeakTable<TextLayout, List<StrokeLayout>> _layouts = new();
    private DrawingGlyphStrokeRasterizer(IDrawingGlyphRasterizer inner) => _inner = inner;
    public static DrawingGlyphStrokeRasterizer Wrap(IDrawingGlyphRasterizer inner)
        => inner as DrawingGlyphStrokeRasterizer ?? Providers.GetValue(inner ?? throw new ArgumentNullException(nameof(inner)), value => new(value));
    public TextLayout Stroke(TextLayout layout, DrawingStrokeStyle style)
    {
        if (layout is null) throw new ArgumentNullException(nameof(layout));
        if (layout.IsDisposed) throw new ObjectDisposedException(nameof(layout));
        if (_inner is not IDrawingGlyphStrokeRasterizer) throw new NotSupportedException("This glyph provider has no text-stroke capability.");
        var padding = DrawingTextStroke.Padding(style); var entries = _layouts.GetOrCreateValue(layout);
        foreach (var entry in entries)
            if (Same(entry.Style, style)) return entry;
        var wrapped = new StrokeLayout(layout, style, padding);
        if (entries.Count == 8) { entries[0].Dispose(); entries.RemoveAt(0); } entries.Add(wrapped); return wrapped;
    }
    /// <summary>Stroke keys share the lifetime of their caller-owned native layout.</summary>
    public static bool IsRetired(TextLayout layout) => layout.IsDisposed || layout is StrokeLayout stroke && stroke.Original.IsDisposed;
    private static bool Same(DrawingStrokeStyle a, DrawingStrokeStyle b) => a.Width == b.Width && a.Cap == b.Cap && a.Join == b.Join && a.MiterLimit == b.MiterLimit && a.DashOffset == b.DashOffset && a.DashPattern.SequenceEqual(b.DashPattern);
    private sealed class StrokeLayout(TextLayout original, DrawingStrokeStyle style, double padding)
        : TextLayout(original.Request, new(new Size(original.Metrics.Size.Width + padding * 2, original.Metrics.Size.Height + padding * 2), Array.Empty<TextLineMetrics>()))
    {
        internal TextLayout Original { get; } = original; internal DrawingStrokeStyle Style { get; } = style; internal double Padding { get; } = padding;
        protected override void DisposeCore() { } // Original remains caller-owned.
    }
    private static TextLayout Original(TextLayout layout) => layout is StrokeLayout stroke ? stroke.Original : layout;
    public TextLayout Create(TextLayoutRequest request, object owner, long generation) => _inner.Create(request, owner, generation);
    public DrawingImage Rasterize(TextLayout layout, Rect region, double x, double y, object owner, long generation)
        => layout is StrokeLayout stroke
            ? ((IDrawingGlyphStrokeRasterizer)_inner).RasterizeStroke(stroke.Original, new(region.X - stroke.Padding, region.Y - stroke.Padding, region.Width, region.Height), x, y, stroke.Style, owner, generation)
            : _inner.Rasterize(layout, region, x, y, owner, generation);
    public Media.Color? GetRasterForeground(TextLayout layout, Media.Color foreground)
        => layout is not StrokeLayout && _inner is IDrawingColorGlyphRasterizer color && color.HasColorGlyphs(layout)
            ? new Media.Color(255, foreground.R, foreground.G, foreground.B)
            : null;

    public DrawingImage Rasterize(TextLayout layout, Rect region, double x, double y,
        Media.Color? foreground, object owner, long generation)
        => foreground is Media.Color ink && _inner is IDrawingColorGlyphRasterizer color
            ? color.RasterizeColor(layout, region, x, y, ink, owner, generation)
            : Rasterize(layout, region, x, y, owner, generation);

    public void ValidateTextLayout(TextLayout layout, object owner, long generation) => DrawingGlyphLayoutValidation.Validate(_inner, Original(layout), owner, generation);
    public Rect GetCaretBounds(TextLayout layout, int position, object owner, long generation) => _inner.GetCaretBounds(Original(layout), position, owner, generation);
    public int HitTestTextPosition(TextLayout layout, Point point, object owner, long generation) => _inner.HitTestTextPosition(Original(layout), point, owner, generation);
    public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length, object owner, long generation) => _inner.GetTextRangeBounds(Original(layout), start, length, owner, generation);
    public Rect GetCaretBounds(TextLayout layout, TextCaretPosition position, object owner, long generation)
        => (_inner as IMultilineDrawingGlyphRasterizer ?? throw new NotSupportedException()).GetCaretBounds(Original(layout), position, owner, generation);
    public TextHitTestResult HitTestText(TextLayout layout, Point point, object owner, long generation)
        => (_inner as IMultilineDrawingGlyphRasterizer ?? throw new NotSupportedException()).HitTestText(Original(layout), point, owner, generation);
}
