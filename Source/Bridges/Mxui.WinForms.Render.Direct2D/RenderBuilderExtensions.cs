using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.WinForms.Rendering;

/// <summary>Static optional bridge registration. Native resources are created per mounted view.</summary>
public static class WinFormsDirect2DRenderBuilderExtensions
{
    public static ApplicationBuilder UseNativeGPURender(this ApplicationBuilder builder)
        => UseNativeGPURender(builder, MicroSugar.Mxui.Rendering.Composition.GpuColorSpace.Srgb);
    /// <summary>Explicit FP16 scRGB output requires HDR to be enabled on the window's display.
    /// Software and other GPU backends retain their own independent registration.</summary>
    public static ApplicationBuilder UseNativeGPURender(this ApplicationBuilder builder, MicroSugar.Mxui.Rendering.Composition.GpuColorSpace colorSpace)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (colorSpace is not (MicroSugar.Mxui.Rendering.Composition.GpuColorSpace.Srgb or MicroSugar.Mxui.Rendering.Composition.GpuColorSpace.ExtendedLinearSrgb))
            throw new NotSupportedException("The native Direct2D host supports SDR sRGB or HDR FP16 scRGB output.");
        return MicroSugar.Mxui.WinForms.Rendering.WinFormsRenderBuilderExtensions.UseRender(builder).UseRender(options =>
        { options.NativeGpu = true; options.Register(new RenderBackendRegistration("WinForms:NativeGpu", RenderDrawingMode.NativeGpu, _ => WinFormsDirect2D.CreateHost(colorSpace: colorSpace), renderer => renderer.UseGpu2DRender()) { SupportsTransparentWindows = true, SupportsMultipleTransparentSurfaces = true }); });
    }
}
