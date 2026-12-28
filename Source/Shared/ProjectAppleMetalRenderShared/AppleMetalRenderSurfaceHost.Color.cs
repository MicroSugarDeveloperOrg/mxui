using CoreAnimation;
using CoreGraphics;
using Metal;
using MicroSugar.Mxui.Rendering;

#if MXUI_METAL_IOS
#if MXUI_SKIA_METAL
namespace MicroSugar.Mxui.iOS.Rendering.Skia;
#else
namespace MicroSugar.Mxui.iOS.Rendering.Metal;
#endif
#else
#if MXUI_SKIA_METAL
namespace MicroSugar.Mxui.macOS.Rendering.Skia;
#else
namespace MicroSugar.Mxui.macOS.Rendering.Metal;
#endif
#endif

#if MXUI_SKIA_METAL
public sealed partial class AppleSkiaMetalRenderSurfaceHost
#else
public sealed partial class AppleMetalRenderSurfaceHost
#endif
{
    private void ConfigureColor()
    {
        if (!_extendedColor) return;
#if MXUI_METAL_IOS
        if (!OperatingSystem.IsIOSVersionAtLeast(16)) throw new NotSupportedException("The FP16 EDR host requires iOS 16 or newer.");
#endif
        if (_view!.Layer is not CAMetalLayer layer) throw new NotSupportedException("HDR requires a native CAMetalLayer.");
        _view.ColorPixelFormat = MTLPixelFormat.RGBA16Float;
        using var space = CGColorSpace.CreateWithName(CGColorSpaceNames.ExtendedLinearSrgb) ?? throw new NotSupportedException("The extended-linear sRGB color space is unavailable.");
        layer.ColorSpace = space; layer.WantsExtendedDynamicRangeContent = true;
    }
    private bool ValidateColorDisplay()
    {
        if (!_extendedColor) return true;
#if MXUI_METAL_IOS
        if (!OperatingSystem.IsIOSVersionAtLeast(16)) throw new NotSupportedException("EDR display queries require iOS 16 or newer.");
        var screen = _view?.Window?.WindowScene?.Screen;
        if (screen is null) return false;
        var headroom = (double)screen.CurrentEdrHeadroom;
#else
        var screen = _view?.Window?.Screen;
        if (screen is null) return false;
        var headroom = (double)screen.MaximumExtendedDynamicRangeColorComponentValue;
#endif
        if (!double.IsFinite(headroom) || headroom <= 1) throw new NotSupportedException("The window's current display has no usable EDR headroom; no SDR or software fallback is selected. Retry explicitly when the display becomes available.");
        if (_view!.ColorPixelFormat != MTLPixelFormat.RGBA16Float || _view.Layer is not CAMetalLayer { WantsExtendedDynamicRangeContent: true })
            throw new InvalidOperationException("The HDR drawable/color configuration was changed outside its owner.");
        return true;
    }
}
