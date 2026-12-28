using MicroSugar.Mxui.Rendering;
#if IOS || __IOS__
using MicroSugar.Mxui.iOS.Rendering;
using MicroSugar.Mxui.iOS.Rendering.Metal;
#if MXUI_SAMPLE_SKIA_GPU
using MicroSugar.Mxui.iOS.Rendering.Skia;
#endif
using SoftwareHost = MicroSugar.Mxui.iOS.Rendering.IOSRenderSurfaceHost;
using NativeHost = MicroSugar.Mxui.iOS.Rendering.Metal.AppleMetalRenderSurfaceHost;
#if MXUI_SAMPLE_SKIA_GPU
using SkiaHost = MicroSugar.Mxui.iOS.Rendering.Skia.AppleSkiaMetalRenderSurfaceHost;
#endif
#else
using MicroSugar.Mxui.macOS.Rendering;
using MicroSugar.Mxui.macOS.Rendering.Metal;
#if MXUI_SAMPLE_SKIA_GPU
using MicroSugar.Mxui.macOS.Rendering.Skia;
#endif
using SoftwareHost = MicroSugar.Mxui.macOS.Rendering.MacOSRenderSurfaceHost;
using NativeHost = MicroSugar.Mxui.macOS.Rendering.Metal.AppleMetalRenderSurfaceHost;
#if MXUI_SAMPLE_SKIA_GPU
using SkiaHost = MicroSugar.Mxui.macOS.Rendering.Skia.AppleSkiaMetalRenderSurfaceHost;
#endif
#endif

namespace MicroSugar.Mxui.RenderSample.Apple;

internal enum AppleRenderSampleMode { Software, NativeGpu, SkiaGpu }
internal static class AppleRenderSampleModes
{
    internal static AppleRenderSampleMode Parse(IEnumerable<string> arguments)
    {
        var args = arguments.ToArray();
        var modes = args.Where(x => x.StartsWith("--mode=", StringComparison.Ordinal)).ToArray();
        if (modes.Length > 1 || (modes.Length != 0 && args.Contains("--gpu2d", StringComparer.Ordinal)))
            throw new ArgumentException("Choose one rendering mode.");
        if (modes.Length == 0)
        {
            if (args.Contains("--gpu2d", StringComparer.Ordinal)) return AppleRenderSampleMode.NativeGpu;
#if MXUI_SAMPLE_SKIA_GPU
            return AppleRenderSampleMode.SkiaGpu;
#else
            return AppleRenderSampleMode.Software;
#endif
        }
        return modes[0] switch
        {
            "--mode=software" => AppleRenderSampleMode.Software,
            "--mode=native-gpu" => AppleRenderSampleMode.NativeGpu,
#if MXUI_SAMPLE_SKIA_GPU
            "--mode=skia-gpu" => AppleRenderSampleMode.SkiaGpu,
#endif
            _ => throw new ArgumentException("Unsupported rendering mode: " + modes[0])
        };
    }
    internal static ApplicationBuilder UseAppleRenderSample(this ApplicationBuilder builder, AppleRenderSampleMode mode)
    {
        builder.UseRender();
        if (mode != AppleRenderSampleMode.Software) builder.UseNativeGPURender();
#if MXUI_SAMPLE_SKIA_GPU
        if (mode == AppleRenderSampleMode.SkiaGpu) builder.UseSkiaRender();
#endif
        return builder;
    }
}
