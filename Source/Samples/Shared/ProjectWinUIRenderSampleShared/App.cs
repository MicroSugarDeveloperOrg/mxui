using Microsoft.UI.Xaml;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinUI;
using MicroSugar.Mxui.WinUI.Rendering;

#if MXUI_SAMPLE_SKIA_GPU
using MicroSugar.Mxui.WinUI.Rendering.Skia;
namespace MicroSugar.Mxui.RenderSample.Skia.WinUI;
#else
namespace MicroSugar.Mxui.RenderSurface.WinUI;
#endif

public partial class App : Application
{
    public App() => InitializeComponent();

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            RenderSampleImageExport.SnapshotBackendFactory = static () => new WinUIDrawingSnapshotBackend();
            // WinUI 3 does not populate LaunchActivatedEventArgs.Arguments for desktop apps.
            var launchFlags = Environment.GetCommandLineArgs().Skip(1).ToArray();
#if !MXUI_SAMPLE_SKIA_GPU
            if (launchFlags.Contains("--native-menu-smoke", StringComparer.Ordinal))
            {
                try { await NativeMenuSmoke.RunAsync(); }
                catch (Exception error)
                {
                    File.WriteAllText(NativeMenuSmoke.LogPath, "FAIL: " + error);
                    Environment.ExitCode = 1;
                }
                finally { Exit(); }
                return;
            }
            if (launchFlags.Contains("--window-lifetime-smoke", StringComparer.OrdinalIgnoreCase))
            {
                try { await WindowLifetimeSmoke.RunAsync(); }
                catch (Exception error)
                {
                    System.IO.File.WriteAllText(WindowLifetimeSmoke.LogPath, "FAIL: " + error);
                    throw;
                }
                finally { Exit(); }
                return;
            }
            if (launchFlags.Contains("--win2d-smoke", StringComparer.OrdinalIgnoreCase))
            {
                try { Win2DRendererSmoke.Run(); }
                catch (Exception error)
                {
                    System.IO.File.WriteAllText(
                        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mxui-win2d-smoke.log"),
                        "FAIL: " + error);
                    throw;
                }
                finally { Exit(); }
                return;
            }
            if (launchFlags.Contains("--win2d-bench", StringComparer.OrdinalIgnoreCase))
            {
                try { Win2DRendererSmoke.Benchmark(); }
                catch (Exception error)
                {
                    System.IO.File.WriteAllText(
                        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mxui-win2d-bench.log"),
                        "FAIL: " + error);
                    throw;
                }
                finally { Exit(); }
                return;
            }
#endif
#if MXUI_SAMPLE_SKIA_GPU
            if (launchFlags.Contains("--skia-software-raster-smoke", StringComparer.Ordinal))
            {
                await WinUISkiaSmoke.RunSoftwareRasterAsync(); Exit(); return;
            }
            if (launchFlags.Contains("--skia-gpu-smoke", StringComparer.Ordinal))
            {
                await WinUISkiaSmoke.RunAsync(this); Exit(); return;
            }
#endif
            var modes = launchFlags.Where(x => x.StartsWith("--mode=", StringComparison.Ordinal)).ToArray();
            if (modes.Length > 1 || modes.Length != 0 && launchFlags.Contains("--gpu2d")) throw new ArgumentException("Choose one rendering mode.");
#if MXUI_SAMPLE_SKIA_GPU
            var mode = modes.Length == 0 ? "skia-gpu" : modes[0][7..];
            if (mode is not ("software" or "native-gpu" or "skia-gpu")) throw new ArgumentException("Unknown rendering mode: " + mode);
#else
            var mode = modes.Length == 0 ? "default" : modes[0][7..];
            if (mode is not ("default" or "native-gpu")) throw new ArgumentException("Unknown rendering mode: " + mode);
#endif
            // Keep the author's explicit Win2D sample selection. This separate gate
            // exercises the host-provided default without changing normal launches.
            var useWin2D = launchFlags.Contains("--win2d", StringComparer.OrdinalIgnoreCase);
            var useSharedGpu2D = mode == "native-gpu" || launchFlags.Contains("--gpu2d", StringComparer.OrdinalIgnoreCase);
#if !MXUI_SAMPLE_SKIA_GPU
            RenderSampleComposition.GpuDiagnosticProducerFactory = useSharedGpu2D
                ? static () => new MicroSugar.Mxui.Rendering.Direct3D11.Direct2DGpuDiagnosticProducer()
                : static () => new Win2DGpuDiagnosticProducer();
            var useHostDefault = launchFlags.Contains("--host-default-win2d", StringComparer.OrdinalIgnoreCase)
                && !useWin2D;
#else
            RenderSampleComposition.GpuDiagnosticProducerFactory = useSharedGpu2D
                ? static () => new MicroSugar.Mxui.Rendering.Direct3D11.Direct2DGpuDiagnosticProducer() : null;
#endif
            var startupSmoke = launchFlags.Contains("--gallery-startup-smoke", StringComparer.Ordinal);
            var titleBarSmoke = launchFlags.Contains("--titlebar-smoke", StringComparer.Ordinal);
            if (startupSmoke) Environment.SetEnvironmentVariable("MXUI_RENDER_SAMPLE", "gallery");
            var builder = ApplicationBuilder.UseMxuiApp<RenderSampleApp>()
                .UseRenderSample(
                        renderFailure: error =>
                        {
                            try
                            {
                                System.IO.File.WriteAllText(
                                    System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mxui-winui-render-error.log"),
                                    error.ToString());
                            }
                            catch { /* Diagnostics must not replace the render failure. */ }
                        })
                .UseWinUI()
                .UseRender();
            if (useSharedGpu2D) builder.UseNativeGPURender();
#if MXUI_SAMPLE_SKIA_GPU
            if (!useSharedGpu2D) builder.UseSkiaRender();
            if (mode == "skia-gpu" && !useSharedGpu2D) builder.UseNativeGPURender();
#endif
            var mxuiApp = builder.Build();
            if (startupSmoke) mxuiApp.ExitMode = AppExitMode.Never;
            await mxuiApp.RunAsync();
            if (titleBarSmoke)
            {
                await WinUiTitleBarRegression.RunAsync(mxuiApp);
                Exit();
                return;
            }
            if (startupSmoke)
            {
                await GalleryStartupSmoke.RunAsync(mxuiApp);
                Exit();
            }
        }
        catch (Exception ex)
        {
            System.IO.File.WriteAllText(
                System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mxui-winui-render-error.log"),
                ex.ToString());
            throw;
        }
    }
}
