using MicroSugar.Mxui;
using MicroSugar.Mxui.macOS;
using MicroSugar.Mxui.macOS.Rendering;
using MicroSugar.Mxui.macOS.Rendering.Metal;
using MicroSugar.Mxui.RenderSample.Apple;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;

var mode = AppleRenderSampleModes.Parse(args);
RenderSampleImageExport.SnapshotBackendFactory = static () => new AppleDrawingSnapshotBackend();
await ApplicationBuilder.UseMxuiApp<RenderSampleApp>()
    .UseRenderSample(renderFailure: error => Console.Error.WriteLine(error))
    .UseAppleRenderSample(mode)
    .UseMacOS()
    .Build()
    .RunAsync();
