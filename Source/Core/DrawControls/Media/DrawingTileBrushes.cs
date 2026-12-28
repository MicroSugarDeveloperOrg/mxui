using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>How tile brush content repeats beyond its destination rectangle (standard TileMode).</summary>
public enum DrawingTileMode
{
    /// <summary>One tile; the rest of the fill stays empty.</summary>
    None,
    /// <summary>Repeat the tile.</summary>
    Tile,
    /// <summary>Repeat, mirroring every other column.</summary>
    FlipX,
    /// <summary>Repeat, mirroring every other row.</summary>
    FlipY,
    /// <summary>Repeat, mirroring every other column and row.</summary>
    FlipXY,
}

/// <summary>
/// Content brush base (standard TileBrush): the content's <see cref="SourceRect"/> is stretched and aligned into the
/// <see cref="DestinationRect"/> (relative to the filled shape's bounds by default) and repeated per
/// <see cref="TileMode"/>. Painting clips to the shape and draws the content once per visible tile through the ordinary
/// drawing calls: no offscreen bitmap, so every backend supports it.
/// </summary>
public abstract class DrawingTileBrush : Brush
{
    /// <summary>Upper bound on tiles per fill; beyond it only the base tile is drawn.</summary>
    public const int MaximumTiles = 1024;
    private protected DrawingTileBrush() { }
    public ImageStretch Stretch { get; init; } = ImageStretch.Uniform;
    /// <summary>Horizontal placement of the stretched content in the destination (Stretch counts as Center).</summary>
    public HorizontalAlignment AlignmentX { get; init; } = HorizontalAlignment.Center;
    /// <summary>Vertical placement of the stretched content in the destination (Stretch counts as Center).</summary>
    public VerticalAlignment AlignmentY { get; init; } = VerticalAlignment.Center;
    public DrawingTileMode TileMode { get; init; } = DrawingTileMode.None;
    /// <summary>The part of the content that is shown (relative to the content bounds by default).</summary>
    public RelativeRect SourceRect { get; init; } = RelativeRect.Fill;
    /// <summary>The base tile (relative to the filled shape's bounds by default).</summary>
    public RelativeRect DestinationRect { get; init; } = RelativeRect.Fill;

    /// <summary>The content's natural bounds; empty content paints nothing.</summary>
    internal abstract Rect ContentBounds { get; }
    /// <summary>Paints the content in its own coordinates.</summary>
    internal abstract void DrawContent(IDrawingContext context);

    private protected bool TileEquals(DrawingTileBrush other) => Stretch == other.Stretch && AlignmentX == other.AlignmentX && AlignmentY == other.AlignmentY &&
        TileMode == other.TileMode && SourceRect.Equals(other.SourceRect) && DestinationRect.Equals(other.DestinationRect);
    private protected int TileHash(int hash)
    {
        unchecked { return ((((hash * 31 + (int)Stretch) * 31 + (int)TileMode) * 31 + SourceRect.GetHashCode()) * 31) + DestinationRect.GetHashCode(); }
    }

    /// <summary>Paints the tiles covering <paramref name="area"/> (already clipped to the shape) for a fill of <paramref name="bounds"/>.</summary>
    internal void Paint(IDrawingContext context, Rect bounds, Rect area)
    {
        var content = ContentBounds;
        if (content.IsEmpty || content.Width <= 0 || content.Height <= 0) return;
        var source = SourceRect.ToPixels(content);
        var destination = DestinationRect.ToPixels(bounds);
        if (source.Width <= 0 || source.Height <= 0 || destination.Width <= 0 || destination.Height <= 0) return;
        double sx = destination.Width / source.Width, sy = destination.Height / source.Height;
        switch (Stretch)
        {
            case ImageStretch.None: sx = sy = 1; break;
            case ImageStretch.Uniform: sx = sy = Math.Min(sx, sy); break;
            case ImageStretch.UniformToFill: sx = sy = Math.Max(sx, sy); break;
        }
        var width = source.Width * sx; var height = source.Height * sy;
        var x = AlignmentX switch { HorizontalAlignment.Left => 0, HorizontalAlignment.Right => destination.Width - width, _ => (destination.Width - width) / 2 };
        var y = AlignmentY switch { VerticalAlignment.Top => 0, VerticalAlignment.Bottom => destination.Height - height, _ => (destination.Height - height) / 2 };
        // Content -> tile coordinates (origin at the tile's top-left corner).
        var placement = DrawingTransform.Translation(x, y).Concat(DrawingTransform.Scaling(sx, sy)).Concat(DrawingTransform.Translation(-source.X, -source.Y));

        int firstColumn = 0, lastColumn = 0, firstRow = 0, lastRow = 0;
        if (TileMode != DrawingTileMode.None)
        {
            firstColumn = (int)Math.Floor((area.X - destination.X) / destination.Width); lastColumn = (int)Math.Ceiling((area.Right - destination.X) / destination.Width) - 1;
            firstRow = (int)Math.Floor((area.Y - destination.Y) / destination.Height); lastRow = (int)Math.Ceiling((area.Bottom - destination.Y) / destination.Height) - 1;
            if ((long)(lastColumn - firstColumn + 1) * (lastRow - firstRow + 1) > MaximumTiles) firstColumn = lastColumn = firstRow = lastRow = 0;
        }
        var flipX = TileMode is DrawingTileMode.FlipX or DrawingTileMode.FlipXY;
        var flipY = TileMode is DrawingTileMode.FlipY or DrawingTileMode.FlipXY;
        for (var row = firstRow; row <= lastRow; row++)
            for (var column = firstColumn; column <= lastColumn; column++)
            {
                var tile = new Rect(destination.X + column * destination.Width, destination.Y + row * destination.Height, destination.Width, destination.Height);
                var mirrorX = flipX && (column & 1) != 0; var mirrorY = flipY && (row & 1) != 0;
                var mirror = DrawingTransform.Translation(mirrorX ? tile.Width : 0, mirrorY ? tile.Height : 0).Concat(DrawingTransform.Scaling(mirrorX ? -1 : 1, mirrorY ? -1 : 1));
                using var state = context.Save();
                context.ClipRectangle(tile);
                context.ConcatTransform(DrawingTransform.Translation(tile.X, tile.Y).Concat(mirror).Concat(placement));
                DrawContent(context);
            }
    }
}

/// <summary>Fills with vector content (standard DrawingBrush).</summary>
public sealed class DrawingBrush : DrawingTileBrush
{
    public VectorDrawing Drawing { get; }
    public DrawingBrush(VectorDrawing drawing) => Drawing = drawing ?? throw new ArgumentNullException(nameof(drawing));
    internal override Rect ContentBounds => Drawing.Bounds;
    internal override void DrawContent(IDrawingContext context) => Drawing.Draw(context);
    protected override bool EqualsCore(Brush other) => other is DrawingBrush brush && ReferenceEquals(Drawing, brush.Drawing) && TileEquals(brush);
    protected override int GetHashCodeCore() => TileHash(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Drawing));
}

/// <summary>
/// Fills with the current appearance of a live element (standard VisualBrush). The element must be in a mounted
/// scene; its content is painted inline (no offscreen bitmap) and changes inside it repaint the users. An element
/// cannot paint itself through its own brush (the nested occurrence is skipped).
/// </summary>
public sealed class DrawingVisualBrush : DrawingTileBrush
{
    public DrawingElement Visual { get; }
    public DrawingVisualBrush(DrawingElement visual) => Visual = visual ?? throw new ArgumentNullException(nameof(visual));
    internal override Rect ContentBounds => Visual.IsDisposed ? default : new Rect(0, 0, Visual.LayoutRect.Width, Visual.LayoutRect.Height);
    [ThreadStatic] private static List<DrawingElement>? _painting;
    internal override void DrawContent(IDrawingContext context)
    {
        if (Visual.IsDisposed || Visual.VisualRoot is not DrawingScene scene) return;
        var painting = _painting ??= new();
        foreach (var active in painting) if (ReferenceEquals(active, Visual)) return;
        painting.Add(Visual);
        try { scene.PaintVisualBrushContent(context, Visual); }
        finally { painting.RemoveAt(painting.Count - 1); }
    }
    protected override bool EqualsCore(Brush other) => other is DrawingVisualBrush brush && ReferenceEquals(Visual, brush.Visual) && TileEquals(brush);
    protected override int GetHashCodeCore() => TileHash(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Visual));
}
