using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.GTK4.Rendering;

/// <summary>Borrowed Cairo context, valid only inside Render. Preserve GTK's logical transform and
/// clipping; do not cache or dispose it, or perform GTK widget mutations during drawing.
/// GTK owns presentation. This is not a GL context or GPU swapchain.</summary>
public interface IGtk4CairoFeature : IRenderSurfaceFeature
{
    Cairo.Context Context { get; }
}
