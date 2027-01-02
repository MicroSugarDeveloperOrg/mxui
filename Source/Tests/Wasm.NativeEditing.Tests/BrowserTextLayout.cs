using MicroSugar.Mxui;
using MicroSugar.Mxui.ContractTests;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.Wasm;
using MicroSugar.Mxui.Wasm.Rendering;
using MicroSugar.Mxui.Wasm.Rendering.Dom;
using MicroSugar.Mxui.Wasm.Rendering.WebGL2;

internal sealed partial class BrowserTextLayout : MxuiApplication
{
    static partial void ConfigureExtension(ApplicationBuilder builder, string backend, ref bool configured);

    internal static Task RunAsync(string backend)
    {
        var first = Environment.GetEnvironmentVariable("MXUI_FIRST_MEASURE") == "1";
        var builder = (first ? ApplicationBuilder.UseMxuiApp<FirstMeasureContract>() : ApplicationBuilder.UseMxuiApp<BrowserTextLayout>()).UseWasm();
        switch (backend)
        {
            case "canvas": builder.UseRender(); break;
            case "skia" when first || Environment.GetEnvironmentVariable("MXUI_COLOR_FILTERS") == "1" || Environment.GetEnvironmentVariable("MXUI_PIXELS") == "1":
                MicroSugar.Mxui.Wasm.Rendering.Skia.WasmSkiaDrawingRegistration.UseWasmSkiaDrawing(builder); break;
            case "webgl2": builder.UseRender().UseNativeGPURender(); break;
            case "dom": builder.UseDomRender(); break;
            default:
                var configured = false;
                ConfigureExtension(builder, backend, ref configured);
                if (!configured) throw new ArgumentException(nameof(backend));
                break;
        }
        return builder.Build().RunAsync();
    }

    protected override Task<bool> OnStarting() => Task.FromResult(true);
    protected override Task<bool> OnStopping() => Task.FromResult(true);
    protected override Task<bool> OnStopped() => Task.FromResult(true);

    protected override Task<IVirtualView?> OnCreating()
    {
        if (Environment.GetEnvironmentVariable("MXUI_LINE_END") == "1")
            return Task.FromResult<IVirtualView?>(new Window { Content = new DrawingContentView(new DrawingScene(this) { Content = new LineEndProbe() }) });
        if (Environment.GetEnvironmentVariable("MXUI_PIXELS") == "1")
            return Task.FromResult<IVirtualView?>(new Window { Content = new DrawingContentView(new DrawingScene(this) { Content = new BrowserPixelEffects() }) });
        if (Environment.GetEnvironmentVariable("MXUI_COLOR_FILTERS") == "1")
            return Task.FromResult<IVirtualView?>(new Window { Content = new DrawingContentView(new DrawingScene(this) { Content = new BrowserColorFilters() }) });
        if (Environment.GetEnvironmentVariable("MXUI_DOM_EFFECTS") is { Length: > 0 } domEffectsMode)
            return Task.FromResult<IVirtualView?>(BrowserDomEffects.CreateView(this, domEffectsMode));
        var probe = new TextLayoutAccessContract.Probe { ReportsGlyphs = false };
        var scene = new DrawingScene(this) { Content = probe };
        var view = new DrawingContentView(scene);
        var window = new Window { Content = view, Width = 640, Height = 360 };
        _ = VerifyAsync(scene, probe, view);
        return Task.FromResult<IVirtualView?>(window);
    }

    // Browser frames arrive asynchronously. Exercise the same stages as VerifyMounted.
    private static async Task VerifyAsync(DrawingScene scene, TextLayoutAccessContract.Probe probe, DrawingContentView view)
    {
        async Task WaitForDraw()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            while (!probe.Checked.Contains("draw"))
            {
                if (view.LastRenderError is { } error) throw error;
                await Task.Delay(10, timeout.Token);
            }
        }

        try
        {
            await WaitForDraw();
            probe.Checked.Clear();
            probe.VerifyProvider(scene, "idle");
            Assert.IsTrue(probe.Kept!.IsCurrent);
            using var idle = TextLayoutAccessContract.CreateLayout(scene);
            using var callback = scene.RequestAnimationFrame(_ =>
            {
                probe.VerifyProvider(scene, "animation frame");
                probe.Stage = "frame measure";
                probe.InvalidateMeasure();
            });
            probe.InvalidateVisual();
            await WaitForDraw();
            CollectionAssert.IsSubsetOf(new[] { "idle", "animation frame", "frame measure", "draw" }, probe.Checked);
            Assert.IsTrue(idle.IsCurrent);
            idle.Dispose();
            Assert.IsFalse(idle.IsCurrent);
            Console.WriteLine("MXUI_TEXT_PASS " + string.Join(", ", probe.Checked));
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("MXUI_TEXT_FAIL " + error);
        }
        finally { probe.Kept?.Dispose(); }
    }

    private sealed class LineEndProbe : DrawingElement
    {
        protected override Size MeasureOverride(Size available) => new(200, 80);
        protected override void OnDraw(IDrawingContext context)
        {
            foreach (var rich in new[] { false, true })
            {
                try
                {
                    TextLineEndContract.Verify((IMultilineTextGeometryContext)context, rich, 0.05);
                    Console.WriteLine($"C167_PASS rich={rich}");
                }
                catch (Exception error) { Console.WriteLine($"C167_FAIL rich={rich} {error}"); }
            }
        }
    }
}
