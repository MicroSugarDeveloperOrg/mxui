namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional 2D backend capability. BeginDraw is only valid inside Render, with no nested
/// sessions. It establishes logical-pixel coordinates and must clean up if initialization fails.
/// The backend/host owns presentation; application drawing code must not present separately.</summary>
public interface IDrawingSurfaceFeature : IRenderSurfaceFeature
{
    IDrawingSession BeginDraw();
}
