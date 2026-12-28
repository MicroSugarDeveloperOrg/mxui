using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.Android.Rendering;

/// <summary>Static optional bridge registration. Native resources are created per mounted view.</summary>
public static class AndroidRenderBuilderExtensions
{
    public static ApplicationBuilder UseRender(this ApplicationBuilder builder)
        => builder.UseRender(options => options.Register(new RenderBackendRegistration("Android:Software", RenderDrawingMode.Software, _ => new AndroidRenderSurfaceHost((AndroidContext.CurrentActivity ?? throw new InvalidOperationException("No current Mxui Activity.")), true, false, false))));
    public static ApplicationBuilder UseHwuiRender(this ApplicationBuilder builder)
        => builder.UseRender(options => { options.NativeGpu = true; options.Register(new RenderBackendRegistration("Android:HWUI", RenderDrawingMode.NativeGpu,
            _ => new AndroidRenderSurfaceHost(AndroidContext.CurrentActivity ?? throw new InvalidOperationException("No current Mxui Activity."), true, false, true), renderer => renderer.UseGpu2DRender())); });
}

