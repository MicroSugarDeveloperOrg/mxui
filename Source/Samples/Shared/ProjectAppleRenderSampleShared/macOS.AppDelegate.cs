using AppKit;
using Foundation;

#if MXUI_SAMPLE_SKIA_GPU
namespace RenderSample.Skia.macOS;
#else
namespace RenderSurface.macOS;
#endif

[Register("AppDelegate")]
public sealed class AppDelegate : NSApplicationDelegate
{
}
