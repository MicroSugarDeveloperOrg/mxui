using Microsoft.UI.Xaml;
using MicroSugar.Mxui;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinUI;
using MicroSugar.Mxui.WinUI.Rendering;

namespace MicroSugar.Mxui.GallerySample.WinUI;

/// <summary>WinUI 3 平台壳。WinUI 必须经由原生 Application 启动，这里是唯一的不同点。</summary>
public partial class App : Application
{
    public App() => InitializeComponent();

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        var compact = Environment.GetCommandLineArgs().Contains("--compact", StringComparer.Ordinal);
        var builder = ApplicationBuilder.UseMxuiApp<GallerySampleApp>()
            .UseGallerySample(compact, renderFailure: error => Console.Error.WriteLine(error))
            .UseRender()
            .UseWinUI();
        await builder.Build().RunAsync();
    }
}
