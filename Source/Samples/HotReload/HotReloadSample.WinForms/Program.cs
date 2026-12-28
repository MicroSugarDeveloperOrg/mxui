using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui;
using MicroSugar.Mxui.WinForms;
using MicroSugar.Mxui.WinForms.Rendering;
#if MXUI_HOT_RELOAD
using MicroSugar.Mxui.HotReload;
#endif
namespace MicroSugar.Mxui.HotReloadSample;
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        var gpu = args.Contains("--gpu2d", StringComparer.Ordinal);
        var builder = ApplicationBuilder.UseMxuiApp<SampleApp>()
            .UseWinForms()
            .UseRender();
        if (gpu) builder.UseNativeGPURender();
#if MXUI_HOT_RELOAD
        builder.UseHotReload();
#endif
        builder.Build().RunAsync().GetAwaiter().GetResult();
    }
}
