using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// Optional measured-text capability. Layout creation and drawing occur on the current drawing session's
/// UI thread. Returned layouts may be reused by later sessions only with the backend instance and surface
/// generation that created them; callers own and dispose each layout.
/// </summary>
public interface ITextLayoutContext : IDrawingContext
{
    /// <summary>Create and measure a layout. The returned resource is owned by the caller.</summary>
    TextLayout CreateTextLayout(TextLayoutRequest request);
    /// <summary>
    /// Draw a measured layout at its logical top-left origin. Foreign-backend, stale-generation and
    /// disposed layouts are rejected rather than remeasured or silently degraded.
    /// </summary>
    void DrawTextLayout(TextLayout layout, Point origin, Color color);
}
