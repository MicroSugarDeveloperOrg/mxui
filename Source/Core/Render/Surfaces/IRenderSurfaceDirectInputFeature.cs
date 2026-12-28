namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional input lease without an IView. Focus callbacks describe native focus facts.
/// Keyboard routing is owned by the mounting adapter, not this pointer/focus lease.</summary>
public interface IRenderSurfaceDirectInputFeature : IRenderSurfaceFeature
{
    IDisposable BindInput(IPointerTarget target, Action<EventArgs> gotFocus, Action<EventArgs> lostFocus);
    bool RequestFocus();
    void ReleasePointer();
}
