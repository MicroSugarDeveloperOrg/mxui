using MicroSugar.Mxui.Imaging;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Shared sample registration. Each factory call must create a fresh surface host.</summary>
public static class RenderSampleRegistration
{
    public static DrawControls.SoftKeyboardMode DefaultKeyboardMode => InputMethodFactory is null
        ? DrawControls.SoftKeyboardMode.Latin : DrawControls.SoftKeyboardMode.Pinyin;

    public static Func<Input.ISoftKeyboardInputMethod>? InputMethodFactory { get; set; }

    public static ApplicationBuilder UseRenderSample(this ApplicationBuilder builder,
        bool enableRasterEffects = true, bool enableTextEditor = true, Action<Exception>? renderFailure = null)
        => builder.UseImageLoading().UseInitialization(new ApplicationInitialization("RenderSample.Options", (context, _) =>
        { ((RenderSampleApp)context.Application).Configure(enableRasterEffects, enableTextEditor, renderFailure); return Task.CompletedTask; },
            configurationKey: $"{enableRasterEffects}:{enableTextEditor}"));

    public static void RegisterRenderSample(this IViewHandlerProvider provider, Func<IRenderSurfaceHost> hostFactory)
    {
        if (provider == null) throw new ArgumentNullException(nameof(provider));
        if (hostFactory == null) throw new ArgumentNullException(nameof(hostFactory));
        provider.RegisterRenderSurfaces(hostFactory);
        provider.RegisterDrawingContentViews(hostFactory);
    }
}
