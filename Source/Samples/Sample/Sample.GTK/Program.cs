using MicroSugar.Mxui;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.GTK;
using SampleCore;
using Sample.GTK;

// ⚠️ 入口线程必须是 STA（[STAThread]），不能用顶层语句的隐式 Main 或 async Main：
// .NET 对未标注的入口线程默认初始化成 MTA，而 GTK3 Windows 后端的 OLE2 拖放
// 在 MTA 线程上会 g_error 中止进程（"OleInitialize failed"，2026-09-30 实测）；
// 且桥的 DragDropProvider 在 MTA 下会如实降级 IsSupported=false。
// ⚠️ [STAThread] 对 async Main **无效**（特性不在编译器生成的真实入口点上，实测
// GetApartmentState 仍报 MTA）—— 所以 Main 必须是同步方法，异步逻辑挪到 MainAsync。
// 这与 WinForms 宿主要求 [STAThread] 是同一个约束（Sample.Winforms 同理）。
internal static class Program
{
    [STAThread]
    private static void Main()
        => MainAsync().GetAwaiter().GetResult();

    private static async Task MainAsync()
    {
        // NativeViewHost（① 同进程原生视图托管）演示：托管 GTK3 原生 Calendar。
        NativeViewHostWindow.ViewHostFactory = static () => new GtkNativeViewHost();

        await ApplicationBuilder.UseMxuiApp<MxuiApp>()
                        .UseGTK("com.microsugar.mxui.sample.gtk3")
                        .UseViewHandler(() =>  new ViewHandlerProvider())
                        .Build()
                        .RunAsync();
    }
}
