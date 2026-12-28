using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional backend-resource preparation for a drawing element, before a host emits ink.</summary>
public interface IDrawingRenderPreparation
{
    /// <summary>Prepares resources using the current UI-thread drawing session. Do not emit ink,
    /// retain the context, change its native transform/clip state, or transfer resource ownership
    /// to the host. Return true if metrics
    /// changed and layout must be updated; invalidate measure on the owning element as well.
    /// The host may repeat preparation/layout in bounded passes. Implementations must reuse
    /// valid resources, release them with their visual/resource lifetime, and support direct
    /// Draw callers that do not provide a preparation phase.</summary>
    bool PrepareRender(IDrawingContext context);
}
