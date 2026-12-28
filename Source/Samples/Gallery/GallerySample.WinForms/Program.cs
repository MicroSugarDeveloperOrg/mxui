using MicroSugar.Mxui;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.WinForms;
using MicroSugar.Mxui.WinForms.Rendering;

namespace MicroSugar.Mxui.GallerySample.WinForms;

/// <summary>
/// WinForms 平台壳。和另外七个壳唯一的差别就是最后那句 UseWinForms()，
/// 以及这里选择的渲染后端（Direct2D）。
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        var compact = args.Contains("--compact", StringComparer.Ordinal);
        ApplicationBuilder.UseMxuiApp<GallerySampleApp>()
            .UseGallerySample(compact, renderFailure: error => Console.Error.WriteLine(error))
            .UseRender()
            .UseWinForms()
            .Build()
            .RunAsync()
            .GetAwaiter()
            .GetResult();
    }
}
