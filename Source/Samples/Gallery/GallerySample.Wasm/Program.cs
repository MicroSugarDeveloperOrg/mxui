using MicroSugar.Mxui;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm;
using MicroSugar.Mxui.Wasm.Rendering;
using MicroSugar.Mxui.Wasm.Rendering.WebGL2;

var builder = ApplicationBuilder.UseMxuiApp<GallerySampleApp>()
    .UseGallerySample(renderFailure: error => Console.Error.WriteLine(error))
    .UseRender()
    .UseWasm();
if (Environment.GetEnvironmentVariable("MXUI_GALLERY_GPU") == "1") builder.UseNativeGPURender();
// 软件绘制路径需要先加载 drawing.js；GPU 路径由 WebGL2 后端自行准备。
if (Environment.GetEnvironmentVariable("MXUI_GALLERY_GPU") != "1")
    builder.UseInitialization(new ApplicationInitialization("GallerySample.WasmDrawing",
        async (_, token) => await WasmRenderSurfaceHost.InitializeDrawingAsync("/Mxui.Wasm.Render/drawing.js", token),
        configurationKey: "/Mxui.Wasm.Render/drawing.js",
        dependencies: new[] { WasmApplicationRegistration.CoreInitializationKey }));
await builder.Build().RunAsync();
