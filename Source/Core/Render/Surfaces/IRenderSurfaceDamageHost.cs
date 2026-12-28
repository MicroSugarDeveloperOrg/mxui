namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional native paint-region scheduling. Null means full-surface damage.
/// Hosts without this interface continue to repaint the full surface.</summary>
public interface IRenderSurfaceDamageHost
{
    void SetDamage(Rect? logicalBounds);
}

/// <summary>A drawing mode can advertise damage support on a shared host before it acquires its target.</summary>
public interface IRenderSurfaceDamageFeature : IRenderSurfaceFeature, IRenderSurfaceDamageHost { }

/// <summary>Available when the current on-demand target can keep its last frame without acquiring a drawing session.</summary>
internal interface IRenderSurfaceContinuationFeature : IRenderSurfaceFeature { }

/// <summary>Optional companion to single-rectangle damage scheduling. The host
/// queues the supplied snapshot in one frame and reports the acquired native
/// clip through its expose event. Expand each logical region by a device pixel
/// for antialiasing and round outward to pixel boundaries before clipping.
/// Use single-rectangle scheduling for full frames.</summary>
public interface IRenderSurfaceRegionDamageFeature : IRenderSurfaceFeature
{
    void SetDamageRegions(IReadOnlyList<Rect>? regions);
}

/// <summary>Exact native damage can be used to skip scene ink between the rectangles.</summary>
internal interface IRenderSurfaceSparseTraversalFeature : IRenderSurfaceFeature { }
