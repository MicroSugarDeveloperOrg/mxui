using MicroSugar.Mxui;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.macOS;
using MicroSugar.Mxui.macOS.Rendering;
using MicroSugar.Mxui.macOS.Rendering.Metal;
using MicroSugar.Mxui.Rendering;

var compact = args.Contains("--compact", StringComparer.Ordinal);
await ApplicationBuilder.UseMxuiApp<GallerySampleApp>()
    .UseGallerySample(compact, renderFailure: error => Console.Error.WriteLine(error))
    .UseRender()
    .UseMacOS()
    .Build()
    .RunAsync();
