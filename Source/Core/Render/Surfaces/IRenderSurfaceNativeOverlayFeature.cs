namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// Hosts native platform views above a drawing surface.
/// Every slot is a clip container plus the mounted view; coordinates are surface logical pixels.
/// Native views always stay above the drawing surface (airspace rule N-1): drawing content cannot
/// cover them, and ancestor rotation/skew/opacity is not applied.
/// Create, update and dispose slots on the surface UI thread.
/// </summary>
public interface IRenderSurfaceNativeOverlayFeature : IRenderSurfaceFeature
{
    INativeOverlaySlot CreateSlot();
}

/// <summary>One native view mounted above the surface. Disposing unmounts without destroying the view.</summary>
public interface INativeOverlaySlot : IDisposable
{
    /// <summary>Mounts a platform view object. Returns false when the object is not a view of this
    /// platform or already has another parent; the slot then stays an empty placeholder (never throws
    /// for type mismatch). With <paramref name="fill"/> the overlay sizes the view to the slot bounds
    /// (factory views); otherwise the view keeps the frame its own Mxui handler assigns, relative to the
    /// slot origin (hosted native View subtrees).</summary>
    bool Mount(object platformView, bool fill);

    /// <summary>Removes the mounted view from the overlay without destroying it.</summary>
    void Unmount();

    /// <summary>Places the slot. <paramref name="bounds"/> is the full view rectangle and
    /// <paramref name="clip"/> the visible part (already intersected with ancestor clips).
    /// When <paramref name="visible"/> is false the view is hidden but kept (rule N-2).</summary>
    void Update(Rect bounds, Rect clip, bool visible);

    /// <summary>Stacking order among slots of the same surface; higher values are above.</summary>
    void SetOrder(int order);
}
