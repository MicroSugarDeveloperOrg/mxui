using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.GTK4.Rendering.OpenGL;

/// <summary>Static optional bridge registration. Native resources are created per mounted view.</summary>
public static class GTK4NativeGpuRenderBuilderExtensions
{
    public static ApplicationBuilder UseNativeGPURender(this ApplicationBuilder builder)
        => MicroSugar.Mxui.GTK4.Rendering.GTK4RenderBuilderExtensions.UseRender(builder).UseRender(options =>
        { options.NativeGpu = true; options.Register(new RenderBackendRegistration("GTK4:NativeGpu", RenderDrawingMode.NativeGpu, _ => new GtkOpenGlRenderSurfaceHost(), renderer => renderer.UseGpu2DRender()) { SupportsTransparentWindows = true, SupportsMultipleTransparentSurfaces = true }); });

    /// <summary>Explicit Linux Wayland FP16 scRGB output. Unsupported HDR displays/drivers fail; no SDR fallback.</summary>
    public static ApplicationBuilder UseNativeGPURender(this ApplicationBuilder builder, GpuColorSpace colorSpace)
    {
        if (colorSpace == GpuColorSpace.Srgb) return builder.UseNativeGPURender();
        if (colorSpace != GpuColorSpace.ExtendedLinearSrgb) throw new NotSupportedException("GTK HDR output requires FP16 linear scRGB.");
        return MicroSugar.Mxui.GTK4.Rendering.GTK4RenderBuilderExtensions.UseRender(builder).UseRender(options =>
        { options.NativeGpu = true; options.Register(new RenderBackendRegistration("GTK4:NativeGpu", RenderDrawingMode.NativeGpu, _ => new GtkWaylandHdrRenderSurfaceHost(), renderer => renderer.UseGpu2DRender())); });
    }
}
