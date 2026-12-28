using MicroSugar.Mxui;
using MicroSugar.Mxui.GallerySample;
namespace MxuiSingleApp;
public static class App
{
    public static ApplicationBuilder Create()
    {
        var builder = ApplicationBuilder.UseMxuiApp<GallerySampleApp>();
#if MXUI_ANDROID || MXUI_IOS || MXUI_HARMONYOS
        builder.UseGallerySample(compact: true);
#else
        builder.UseGallerySample();
#endif
        return builder;
    }
}
