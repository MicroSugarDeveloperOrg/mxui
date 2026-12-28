using MicroSugar.Mxui;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm;
using SampleCore;

// 初始化 Mxui 框架
await ApplicationBuilder.UseMxuiApp<MxuiApp>()
                        .UseWasm()
                        .Build()
                        .RunAsync();
