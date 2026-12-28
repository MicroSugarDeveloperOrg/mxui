namespace MicroSugar.Mxui.Rendering;

/// <summary>A layer that shows nothing outside its bounds. Layers are captured with a margin for antialiasing, which a
/// filter that gives transparent pixels a color would make visible.</summary>
internal sealed class ClippedLayer : IDrawingState
{
    private IDrawingState? _layer, _clip;
    private ClippedLayer(IDrawingState layer, IDrawingState clip) { _layer = layer; _clip = clip; }

    internal static IDrawingState Push(IDrawingContext context, Rect? bounds, Func<IDrawingState> push)
    {
        if (bounds is not Rect area) return push();
        var clip = context.Save();
        try { context.ClipRectangle(area); return new ClippedLayer(push(), clip); }
        catch { clip.Dispose(); throw; }
    }

    public void Dispose()
    {
        var layer = _layer; var clip = _clip; _layer = _clip = null;
        try { layer?.Dispose(); } finally { clip?.Dispose(); }
    }
}
