using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.WinForms.Rendering;

/// <summary>Static optional bridge registration. Native resources are created per mounted view.</summary>
public static class WinFormsNativeGpuRenderBuilderExtensions
{
    public static ApplicationBuilder UseNativeGPURender(this ApplicationBuilder builder)
        => MicroSugar.Mxui.WinForms.Rendering.WinFormsRenderBuilderExtensions.UseRender(builder).UseRender(options =>
        { options.NativeGpu = true; options.Register(new RenderBackendRegistration("WinForms:NativeGpu", RenderDrawingMode.NativeGpu, _ => WinFormsGpu2D.CreateHost(), renderer => renderer.UseGpu2DRender()) { SupportsTransparentWindows = true, SupportsMultipleTransparentSurfaces = true }); });
}
