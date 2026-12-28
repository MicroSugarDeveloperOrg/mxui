using MicroSugar.Mxui;
using MicroSugar.Mxui.GTK4;
using MicroSugar.Mxui.GTK4.Rendering;
using MicroSugar.Mxui.GTK4.Rendering.OpenGL;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;

RenderSampleImageExport.SnapshotBackendFactory = static () => new Gtk4DrawingSnapshotBackend();
var gpu2D = args.Contains("--gpu2d", StringComparer.OrdinalIgnoreCase);
//gpu2D = true;
var builder = ApplicationBuilder.UseMxuiApp<RenderSampleApp>()
    .UseRenderSample(renderFailure: error => Console.Error.WriteLine(error))
    .UseRender()
    .UseGTK4();
if (gpu2D) builder.UseNativeGPURender();
await builder.Build().RunAsync();
