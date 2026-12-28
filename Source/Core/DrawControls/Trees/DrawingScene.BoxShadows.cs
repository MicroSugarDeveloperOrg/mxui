using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene
{
    private DrawingBoxShadowRasterCache.SharedCache? _boxShadowCache;
    internal DrawingBoxShadowRasterCache.SharedCache BoxShadowCache => _boxShadowCache ??= new();
    protected override void OnReleaseDrawingResources()
    {
        _boxShadowCache?.Clear(); _boxShadowCache = null;
        base.OnReleaseDrawingResources();
    }
}
