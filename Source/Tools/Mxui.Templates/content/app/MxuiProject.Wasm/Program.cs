using MicroSugar.Mxui;
using MicroSugar.Mxui.Wasm;
using MicroSugar.Mxui.Wasm.Rendering;
await global::MxuiProject.Wasm.PlatformStartup.Configure(ApplicationBuilder.UseMxuiApp<MxuiProject.App>()).Build().RunAsync();
