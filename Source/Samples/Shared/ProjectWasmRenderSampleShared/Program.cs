using MicroSugar.Mxui;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm;
using MicroSugar.Mxui.Wasm.Rendering;
using MicroSugar.Mxui.Wasm.Rendering.WebGL2;
using MicroSugar.Mxui.Wasm.Rendering.Skia;


var drawingMode = Environment.GetEnvironmentVariable("MXUI_RENDER_DRAWING");
var skiaDrawing = drawingMode == "skia-gpu";
var gpuDrawing = drawingMode == "webgl2" || skiaDrawing;
// enableRasterEffects 关闭：DropShadow/Blur 每帧都在 drawing.js 里走 OffscreenCanvas
// 离屏合成，是浏览器上卡顿的大头（多效果叠加时成本陡增）。需要验收效果时再临时打开。
var builder = ApplicationBuilder.UseMxuiApp<RenderSampleApp>()
    .UseRenderSample(enableRasterEffects: false, renderFailure: error =>
        { Console.Error.WriteLine(error);  })
    .UseWasm();
builder.UseRender();
if (gpuDrawing) builder.UseNativeGPURender();
if (skiaDrawing) builder.UseSkiaRender();
builder.UseInitialization(new ApplicationInitialization("RenderSample.Offscreen",
    async (_, token) => { await WasmRenderSurfaceHost.InitializeDrawingAsync("/Mxui.Wasm.Render/drawing.js", token);
        RenderSampleImageExport.SnapshotBackendFactory = static () => new WasmDrawingSnapshotBackend(); },
    configurationKey: "/Mxui.Wasm.Render/drawing.js", dependencies: new[] { WasmApplicationRegistration.CoreInitializationKey }));
await builder.Build().RunAsync();
