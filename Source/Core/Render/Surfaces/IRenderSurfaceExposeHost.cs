namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional unsolicited native paint notification, separate from surface lifecycle changes.
/// Raise synchronously immediately before Frame, with the native paint clip in logical coordinates.
/// Null bounds require a full repaint. This notification must not schedule another native paint.
/// After Frame completes, the controller may requeue application damage not covered by these bounds.</summary>
public interface IRenderSurfaceExposeHost
{
    event EventHandler<RenderSurfaceExposeEventArgs>? Exposed;
}

public sealed class RenderSurfaceExposeEventArgs : EventArgs
{
    public Rect? Bounds { get; }
    /// <summary>The exact rectilinear paint clip when provided by the native host.</summary>
    public IReadOnlyList<Rect>? Regions { get; }
    /// <summary>The native drawable area in surface logical coordinates, independently
    /// of the current paint damage. Null means the entire surface; empty means clipped out.
    /// Hosts must not pass the current paint clip as the visible area.</summary>
    public Rect? VisibleBounds { get; }
    public RenderSurfaceExposeEventArgs(Rect? bounds = null) => Bounds = bounds;
    public RenderSurfaceExposeEventArgs(Rect? bounds, Rect? visibleBounds) : this(bounds)
        => VisibleBounds = visibleBounds;
    public RenderSurfaceExposeEventArgs(Rect bounds, Rect? visibleBounds, IReadOnlyList<Rect> regions)
        : this(bounds, visibleBounds) => Regions = regions;
}
