using MicroSugar.Mxui;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.macOS;
using SampleCore;
using Sample.macOS;

// NativeViewHost（① 同进程原生视图托管）演示：托管 macOS 原生 NSDatePicker。
NativeViewHostWindow.ViewHostFactory = static () => new MacNativeViewHost();

// Mxui macOS 入口：使用 Mxui 框架替代标准 storyboard 模板
await ApplicationBuilder.UseMxuiApp<MxuiApp>()
                        .UseMacOS()
                        .Build()
                        .RunAsync();
