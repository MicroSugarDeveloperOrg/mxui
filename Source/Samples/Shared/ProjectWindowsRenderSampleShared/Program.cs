using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms;
using MicroSugar.Mxui.WinForms.Rendering;
#if MXUI_SAMPLE_SKIA_GPU
using MicroSugar.Mxui.WinForms.Rendering.Skia;
namespace MicroSugar.Mxui.RenderSample.Skia.Winform;
#else
namespace MicroSugar.Mxui.RenderSample.Winform;
#endif

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        MicroSugar.Mxui.RenderSample.RenderSampleImageExport.SnapshotBackendFactory = static () => new WinFormsDrawingSnapshotBackend();
        var modes = args.Where(x => x.StartsWith("--mode=", StringComparison.Ordinal)).ToArray();
        if (modes.Length > 1 || modes.Length != 0 && args.Contains("--gpu2d", StringComparer.Ordinal) ||
            args.Any(x => !x.StartsWith("--mode=", StringComparison.Ordinal) && x is not ("--gpu2d" or "--primitives")))
            throw new ArgumentException("Choose one rendering mode.");
        var mode = modes.Length == 0 ? "software" : modes[0][7..];
        if (args.Contains("--gpu2d", StringComparer.Ordinal)) mode = "native-gpu";
#if MXUI_SAMPLE_SKIA_GPU
        if (args.Contains("--primitives", StringComparer.Ordinal)) throw new ArgumentException("Use RenderSample.WinForms --gpu2d --primitives.");
        if (mode is not ("software" or "gdi" or "native-gpu" or "skia-gpu")) throw new ArgumentException("Unknown rendering mode: " + mode);
#else
        if (mode is not ("software" or "native-gpu")) throw new ArgumentException("Unknown rendering mode: " + mode);
        if (args.Contains("--primitives", StringComparer.Ordinal))
        {
            if (mode != "native-gpu") throw new ArgumentException("The foundation demo requires --gpu2d --primitives.");
            Gpu2DPrimitiveWindow.Run(); return;
        }
#endif
        RunGallery(mode);
    }
    private static void RunGallery(string mode)
    {
        if (mode == "native-gpu") ConfigureGpuGallery();
        var builder = ApplicationBuilder.UseMxuiApp<RenderSampleApp>()
            .UseRenderSample(renderFailure: error => Console.Error.WriteLine(error))
            .UseRender()
            .UseWinForms();
        if (mode == "native-gpu") builder.UseNativeGPURender();
#if MXUI_SAMPLE_SKIA_GPU
        if (mode is "software" or "skia-gpu") builder.UseSkiaRender();
        if (mode == "skia-gpu") builder.UseNativeGPURender();
#endif
        var application = builder.Build();
        application.RunAsync().GetAwaiter().GetResult();
    }
    // Native producer registration belongs only to its explicitly selected device route.
    private static void ConfigureGpuGallery() => RenderSampleComposition.GpuDiagnosticProducerFactory =
        () => new MicroSugar.Mxui.Rendering.Direct3D11.Direct2DGpuDiagnosticProducer();
}
