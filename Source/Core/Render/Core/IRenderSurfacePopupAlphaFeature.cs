namespace MicroSugar.Mxui.Rendering;

/// <summary>Configures an otherwise opaque drawing surface for a transparent popup before native attachment.</summary>
public interface IRenderSurfacePopupAlphaFeature : IRenderSurfaceFeature
{
    void EnablePopupAlpha();
}
