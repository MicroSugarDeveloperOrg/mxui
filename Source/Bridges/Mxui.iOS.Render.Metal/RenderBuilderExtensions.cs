using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.iOS.Rendering.Metal;

/// <summary>Static optional bridge registration. Native resources are created per mounted view.</summary>
public static class IOSNativeGpuRenderBuilderExtensions
{
    public static ApplicationBuilder UseNativeGPURender(this ApplicationBuilder builder)
        => UseNativeGPURender(builder, MicroSugar.Mxui.Rendering.Composition.GpuColorSpace.Srgb);
    public static ApplicationBuilder UseNativeGPURender(this ApplicationBuilder builder, MicroSugar.Mxui.Rendering.Composition.GpuColorSpace colorSpace)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (colorSpace is not (MicroSugar.Mxui.Rendering.Composition.GpuColorSpace.Srgb or MicroSugar.Mxui.Rendering.Composition.GpuColorSpace.ExtendedLinearSrgb)) throw new NotSupportedException("Select SDR sRGB or FP16 EDR.");
        return MicroSugar.Mxui.iOS.Rendering.IOSRenderBuilderExtensions.UseRender(builder).UseRender(options =>
        { options.NativeGpu = true; options.Register(new RenderBackendRegistration("iOS:NativeGpu", RenderDrawingMode.NativeGpu, _ => new AppleMetalRenderSurfaceHost(colorSpace == MicroSugar.Mxui.Rendering.Composition.GpuColorSpace.ExtendedLinearSrgb ? 256L * 1024 * 1024 : 64L * 1024 * 1024, colorSpace), renderer => renderer.UseGpu2DRender())); });
    }
}
