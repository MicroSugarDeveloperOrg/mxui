using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.Android.Rendering.OpenGLES;

/// <summary>Static optional bridge registration. Native resources are created per mounted view.</summary>
public static class AndroidNativeGpuRenderBuilderExtensions
{
    public static ApplicationBuilder UseNativeGPURender(this ApplicationBuilder builder)
        => builder.UseNativeGPURender(GpuColorSpace.Srgb);

    public static ApplicationBuilder UseNativeGPURender(this ApplicationBuilder builder, GpuColorSpace colorSpace)
        => AndroidRenderBuilderExtensions.UseRender(builder).UseRender(options => { options.NativeGpu = true; options.Register(new RenderBackendRegistration("Android:NativeGpu", RenderDrawingMode.NativeGpu, _ => new AndroidOpenGlesRenderSurfaceHost(AndroidContext.CurrentActivity ?? throw new InvalidOperationException("No current Mxui Activity."), maximumTextureBytes: colorSpace == GpuColorSpace.Srgb ? 64L * 1024 * 1024 : 256L * 1024 * 1024, colorSpace: colorSpace), renderer => renderer.UseGpu2DRender())); });
}
