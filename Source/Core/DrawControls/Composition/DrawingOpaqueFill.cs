using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Finds out whether a painted region of the scene is opaque: some ancestor of the moving content really filled a
/// rectangle around it with an opaque color. What is painted later cannot make those pixels transparent again.</summary>
internal sealed class DrawingOpaqueFill(DrawingElement content, Rect region) : IDisposable
{
    [ThreadStatic] private static DrawingOpaqueFill? _current;
    private readonly DrawingOpaqueFill? _previous = _current;
    private DrawingElement? _filled;
    private Rect _bounds;
    /// <summary>The largest opaque rectangle found, in scene coordinates.</summary>
    internal Rect? Area { get; private set; }
    internal static DrawingOpaqueFill Watch(DrawingElement content, Rect region) { var watch = new DrawingOpaqueFill(content, region); _current = watch; return watch; }
    internal static void Report(DrawingElement element, Rect bounds, Brush brush)
    {
        if (_current is { } watch && DrawingBrushPainter.FlattenSolid(brush) is SolidColorBrush { Color.A: 255 }) { watch._filled = element; watch._bounds = bounds; }
    }
    /// <summary>The element has painted its own content, with nothing but a translation and these clips and layers around it.</summary>
    internal static void Painted(IDrawingElement element, DrawingTransform scene, Rect? clip, int layers)
    {
        if (_current is not { } watch || !ReferenceEquals(watch._filled, element)) return;
        watch._filled = null;
        if (layers != 0 || scene.M11 != 1 || scene.M22 != 1 || scene.M12 != 0 || scene.M21 != 0 || !watch.Surrounds(element)) return;
        var area = watch._bounds.Offset(scene.OffsetX, scene.OffsetY);
        if (clip is { } visible) area = DrawingEffectBounds.Intersect(area, visible);
        if (Contains(area, region: watch.Region) && (watch.Area is not { } known || area.Width * area.Height > known.Width * known.Height)) watch.Area = area;
    }
    private Rect Region => region;
    internal static bool Contains(Rect area, Rect region)
        => area.Left <= region.Left && area.Top <= region.Top && area.Right >= region.Right && area.Bottom >= region.Bottom;
    // The ancestors of interleaved content have no opacity, effect, geometry clip or transform of their own.
    private bool Surrounds(IDrawingElement element)
    {
        for (var node = content.VisualParent; node is not null; node = node.VisualParent) if (ReferenceEquals(node, element)) return true;
        return false;
    }
    public void Dispose() => _current = _previous;
}
