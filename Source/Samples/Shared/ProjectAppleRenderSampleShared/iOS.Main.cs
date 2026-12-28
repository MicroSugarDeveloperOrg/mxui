#if MXUI_SAMPLE_SKIA_GPU
using RenderSample.Skia.iOS;
#else
using RenderSurface.iOS;
#endif

UIApplication.Main(args, null, typeof(AppDelegate));
