using MicroSugar.Mxui;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.GTK;
using MicroSugar.Mxui.GTK.Rendering;
using MicroSugar.Mxui.GTK.Rendering.OpenGL;
using MicroSugar.Mxui.Rendering;

var compact = args.Contains("--compact", StringComparer.Ordinal);
var builder = ApplicationBuilder.UseMxuiApp<GallerySampleApp>()
    .UseGallerySample(compact, renderFailure: error => Console.Error.WriteLine(error))
    .UseRender()
    .UseGTK();
if (args.Contains("--gpu2d", StringComparer.OrdinalIgnoreCase)) builder.UseNativeGPURender();
await builder.Build().RunAsync();
