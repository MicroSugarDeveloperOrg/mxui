using MicroSugar.Mxui;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.GTK4;
using SampleCore;
using Sample.GTK4;

// NativeViewHost（① 同进程原生视图托管）演示：托管 GTK4 原生 Calendar。
NativeViewHostWindow.ViewHostFactory = static () => new Gtk4NativeViewHost();

await ApplicationBuilder.UseMxuiApp<MxuiApp>()
                        .UseGTK4("com.microsugar.mxui.sample.gtk4")
                        .Build()
                        .RunAsync();
