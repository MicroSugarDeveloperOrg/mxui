using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.GTK.Rendering;

/// <summary>Borrowed Cairo context, valid only inside Render. GTK owns its transform, dirty clip,
/// lifetime and presentation. Do not dispose/cache it or multiply its coordinates by Scale again.
/// This feature does not provide a GL context or a GPU swapchain.</summary>
public interface IGtkCairoFeature : IRenderSurfaceFeature
{
    Native.Cairo.Context Context { get; }
}
