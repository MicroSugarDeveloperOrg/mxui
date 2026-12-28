using MicroSugar.Mxui;
using MicroSugar.Mxui.GTK;
using MicroSugar.Mxui.GTK.Rendering;
using MicroSugar.Mxui.GTK.Rendering.OpenGL;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;

RenderSampleImageExport.SnapshotBackendFactory = static () => new GtkDrawingSnapshotBackend();
var gpu2D = args.Contains("--gpu2d", StringComparer.OrdinalIgnoreCase);
//gpu2D = true;
var builder = ApplicationBuilder.UseMxuiApp<RenderSampleApp>()
    .UseRenderSample(renderFailure: error => Console.Error.WriteLine(error))
    .UseRender()
    .UseGTK();
if (gpu2D) builder.UseNativeGPURender();
await builder.Build().RunAsync();
