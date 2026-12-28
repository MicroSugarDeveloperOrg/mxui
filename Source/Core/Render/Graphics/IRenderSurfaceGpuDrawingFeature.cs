namespace MicroSugar.Mxui.Rendering;

/// <summary>Explicit GPU 2D drawing, independent of a 3D renderer. Implementations provide
/// the same drawing/context capabilities used by DrawingScene, not just a texture presenter.
/// BeginDraw must never silently rasterize/read back a complete frame on the CPU.</summary>
public interface IRenderSurfaceGpuDrawingFeature : IRenderSurfaceFeature
{
    string BackendName { get; }
    /// <summary>True only if pixels outside Damage survive across drawing sessions.
    /// Swap-chain/HWUI buffers do not imply this guarantee.</summary>
    bool PreservesContents { get; }
    /// <summary>Invalidate retained content/layout ownership on dimensions, scale or generation changes.</summary>
    void ResizeGpuDrawing(RenderSurfaceInfo info);
    IDrawingSession BeginGpuDraw(RenderSurfaceInfo info, RenderFrame frame);
}
