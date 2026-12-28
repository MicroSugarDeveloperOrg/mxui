using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Win2D;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.WinUI.Rendering;

/// <summary>Static optional bridge registration. Native resources are created per mounted view.</summary>
public static class WinUINativeGpuRenderBuilderExtensions
{
    public static ApplicationBuilder UseNativeGPURender(this ApplicationBuilder builder)
        => MicroSugar.Mxui.WinUI.Rendering.WinUIRenderBuilderExtensions.UseRender(builder).UseRender(options =>
        { options.NativeGpu = true; options.Register(new RenderBackendRegistration("WinUI:NativeGpu", RenderDrawingMode.NativeGpu, _ => WinUIGpu2D.CreateHost(), renderer => renderer.UseGpu2DRender(), FontPrewarm) { SupportsTransparentWindows = true, SupportsMultipleTransparentSurfaces = true }); });
    /// <summary>Opt in to native FP16/scRGB presentation; no SDR or software fallback.</summary>
    public static ApplicationBuilder UseNativeGPURender(this ApplicationBuilder builder, GpuColorSpace colorSpace)
    {
        if (colorSpace == GpuColorSpace.Srgb) return builder.UseNativeGPURender();
        if (colorSpace != GpuColorSpace.ExtendedLinearSrgb) throw new NotSupportedException("WinUI HDR requires FP16 scRGB.");
        return WinUIRenderBuilderExtensions.UseRender(builder).UseRender(options =>
        { options.NativeGpu = true; options.Register(new RenderBackendRegistration("WinUI:NativeGpu", RenderDrawingMode.NativeGpu,
            _ => WinUIGpu2D.CreateHost(colorSpace), renderer => renderer.UseGpu2DRender(), FontPrewarm)); });
    }

    // Same startup overlap as the Software registration, for the Win2D GPU text path's own font cache.
    private static readonly ApplicationInitialization FontPrewarm = new("WinUI:NativeGpu:Win2DFonts", static (context, cancellation) =>
    {
        if (context.Application is IFontRegistryProvider { Fonts: { } registry }) Win2DGpuDrawingBackend.BeginFontPrewarm(registry);
        return Task.CompletedTask;
    });
}
