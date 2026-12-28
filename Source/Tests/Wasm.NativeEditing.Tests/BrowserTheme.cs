using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Wasm;

internal sealed partial class BrowserTheme : MxuiApplication
{
    [JSImport("globalThis.checkScopedTheme")]
    private static partial void Check(JSObject element, string mode);

    internal static Task StartAsync() => ApplicationBuilder.UseMxuiApp<BrowserTheme>().UseWasm().Build().RunAsync();
    protected override Task<bool> OnStarting() => Task.FromResult(true);
    protected override Task<bool> OnStopping() => Task.FromResult(true);
    protected override Task<bool> OnStopped() => Task.FromResult(true);

    protected override Task<IVirtualView?> OnCreating()
    {
        var checks = new ScopedThemeChecks();
        _ = Run(checks);
        return Task.FromResult<IVirtualView?>(new Window { Content = checks.Root });
    }

    private static async Task Run(ScopedThemeChecks checks)
    {
        try
        {
            foreach (var delay in checks.Run((view, mode) => Check((JSObject)view.Handler!.PlatformView!.View!, mode)))
                await Task.Delay(delay);
            Console.WriteLine("MXUI_THEME_PASS");
        }
        catch (Exception error) { Console.WriteLine("MXUI_THEME_FAIL " + error); }
    }
}
