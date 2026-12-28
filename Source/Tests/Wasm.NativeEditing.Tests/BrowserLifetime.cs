using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Wasm;
using MicroSugar.Mxui.Wasm.Rendering;

internal sealed partial class BrowserLifetime : MxuiApplication
{
    [JSImport("globalThis.watchView")] private static partial int Watch(JSObject view);
    [JSImport("globalThis.viewAlive")] private static partial bool Alive(int id);
    [JSImport("globalThis.gc")] private static partial void Collect();

    internal static Task StartAsync() => ApplicationBuilder.UseMxuiApp<BrowserLifetime>().UseWasm().UseRender().Build().RunAsync();
    protected override Task<bool> OnStarting() => Task.FromResult(true);
    protected override Task<bool> OnStopping() => Task.FromResult(true);
    protected override Task<bool> OnStopped() => Task.FromResult(true);

    protected override Task<IVirtualView?> OnCreating()
    {
        var panel = new StackPanel();
        _ = Verify(panel);
        return Task.FromResult<IVirtualView?>(new Window { Content = panel });
    }

    private static async Task Verify(StackPanel panel)
    {
        try
        {
            await Task.Delay(300);
            var checks = new ViewLifetimeChecks(panel, view =>
            {
                var id = Watch((JSObject)view);
                return () => Alive(id);
            }, Collect, Console.WriteLine);
            foreach (int delay in checks.Run()) await Task.Delay(delay);
            Console.WriteLine("MXUI_LIFETIME_PASS");
        }
        catch (Exception error) { Console.Error.WriteLine("MXUI_LIFETIME_FAIL " + error); }
    }
}
