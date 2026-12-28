namespace MicroSugar.Mxui.Rendering;

/// <summary>Creates the active backend's text layouts on the surface's layout thread,
/// without starting a drawing frame. The caller owns the returned layout. It can be
/// drawn by this surface's drawing sessions until the surface generation changes.</summary>
public interface IRenderSurfaceTextLayoutFeature : IRenderSurfaceFeature
{
    /// <summary>Returns null if the active text backend is temporarily unavailable.</summary>
    TextLayout? CreateTextLayout(TextLayoutRequest request);
}

// Opt in only when shaping works before the renderer attaches or the window is visible.
internal interface IRenderSurfacePreShowTextLayoutFeature : IRenderSurfaceTextLayoutFeature
{
}

// Some backends can shape text before the native presentation surface exists.
internal interface IRenderSurfacePreRealizeTextLayoutFeature : IRenderSurfacePreShowTextLayoutFeature
{
}

// The metrics are usable before presentation, but the first drawing session
// owns a different layout generation or device.
internal interface IRenderSurfaceTransientPreShowTextLayoutFeature : IRenderSurfacePreShowTextLayoutFeature
{
}
