using Android.App;
using Android.Content.PM;
using Android.OS;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Android;
using MicroSugar.Mxui.Android.Rendering;
using MicroSugar.Mxui.Android.Rendering.OpenGLES;
using MicroSugar.Mxui.Rendering;
#if MXUI_SAMPLE_SKIA_GPU
using MicroSugar.Mxui.Android.Rendering.Skia;
#endif
using MicroSugar.Mxui.RenderSample;

namespace RenderSample.Android;

// configChanges="uiMode"：切深色模式时不让系统重建 Activity，而是回调 OnConfigurationChanged。
[Activity(Label = "@string/app_name", MainLauncher = true,
    ConfigurationChanges = MicroSugar.Mxui.Android.MxuiActivity.DefaultConfigurationChanges)]
public class MainActivity : MxuiActivity
{
    // Set true only when the drawing surface must visually overlay native controls.
    // SurfaceView Z order/pixel format are chosen during construction; restart after changing this.
    private const bool EnableTransparentOverlay = false;
    // Optional whole-gallery native GPU 2D. Set false to compare the independent software path.
    private const bool EnableGpu2D = true;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        RenderSampleImageExport.SnapshotBackendFactory = static () => new AndroidDrawingSnapshotBackend();

        // Choose at startup (or recreate the Activity); each mode owns a distinct
        // producer. Keep HWUI as the existing default and never silently fall back.
        var mode = Intent?.GetStringExtra("mxui.render") ?? System.Environment.GetEnvironmentVariable("MXUI_RENDER_DRAWING") ??
#if MXUI_SAMPLE_SKIA_GPU
            "skia-gpu";
        var skia = mode == "skia-gpu";
        if (mode is not ("software" or "hwui" or "gles" or "skia-gpu"))
#else
            (EnableGpu2D ? "hwui" : "software");
        if (mode is not ("software" or "hwui" or "gles"))
#endif
            throw new ArgumentException(
#if MXUI_SAMPLE_SKIA_GPU
                "mxui.render must be software, hwui, gles or skia-gpu.");
#else
                "mxui.render must be software, hwui or gles.");
#endif
        var gles = mode == "gles"
#if MXUI_SAMPLE_SKIA_GPU
            || skia
#endif
;

        // The builder resolves drawing engine and host together before views are created.
        var builder = ApplicationBuilder.UseMxuiApp<RenderSampleApp>()
            .UseRenderSample()
            .UseRender()
            .UseAndroid();
        if (gles) builder.UseNativeGPURender();
        if (mode == "hwui") builder.UseHwuiRender();
#if MXUI_SAMPLE_SKIA_GPU
        if (skia) builder.UseSkiaRender();
#endif
        builder.Build().RunAsync();
    }


}
