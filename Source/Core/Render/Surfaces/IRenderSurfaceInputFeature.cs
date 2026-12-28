namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional startup-focus policy. Explicit RequestFocus remains available.</summary>
public interface IRenderSurfaceInitialFocusFeature : IRenderSurfaceFeature
{
    void SuppressInitialFocus();
}

/// <summary>Optional single-view surface input binding. UI-thread only. The returned lease is
/// exclusive and must be disposed before the host. Pointer positions are surface-local logical pixels.
/// Focus/key routing uses the existing Core view/window channel; no native click is synthesized here.</summary>
public interface IRenderSurfaceInputFeature : IRenderSurfaceFeature
{
    IDisposable BindInput(IView view, IPointerTarget target);
    void SetInputEnabled(bool enabled, bool focusable);
    bool RequestFocus();
    void ReleasePointer();
}
