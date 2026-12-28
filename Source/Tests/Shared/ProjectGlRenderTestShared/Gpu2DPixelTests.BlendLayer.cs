using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
#if MXUI_SKIA_GPU_TEST
using OpenGlDrawingBackend = MicroSugar.Mxui.Rendering.Skia.Gpu.SkiaGlDrawingBackend;
#elif MXUI_GLES
using MicroSugar.Mxui.Rendering.OpenGLES;
#else
using MicroSugar.Mxui.Rendering.OpenGL;
#endif

#if MXUI_SKIA_GPU_TEST
namespace MicroSugar.Mxui.SkiaGpu.Tests;
#elif MXUI_GLES
namespace MicroSugar.Mxui.OpenGles.Tests;
#else
namespace MicroSugar.Mxui.OpenGl.Tests;
#endif


public sealed unsafe partial class Gpu2DPixelTests
{
    /// <summary>Blend layers: a DestinationIn mask keeps half of a red square; layer opacity fades blue.</summary>
    [TestMethod]
    public void BlendLayerMaskAndOpacity() => Run((native, device) =>
    {
        var pixels = Draw(native, device, context =>
        {
            var layers = (IBlendLayerDrawingContext)context;
            using (layers.PushBlendLayer(1, DrawingBlendMode.SourceOver, new Rect(0, 0, 64, 64), 64L << 20))
            {
                context.FillRectangle(new Rect(0, 0, 64, 64), Red);
                using (layers.PushBlendLayer(1, DrawingBlendMode.DestinationIn, new Rect(0, 0, 64, 64), 64L << 20))
                    context.FillRectangle(new Rect(0, 0, 32, 64), new MicroSugar.Mxui.Media.Color(255, 0, 0, 0));
            }
            using (layers.PushBlendLayer(.5, DrawingBlendMode.SourceOver, new Rect(64, 0, 64, 64), 64L << 20))
                context.FillRectangle(new Rect(64, 0, 64, 64), new MicroSugar.Mxui.Media.Color(255, 0, 0, 255));
        });
        var kept = WglTestContext.Pixel(pixels, 16, 32); var masked = WglTestContext.Pixel(pixels, 48, 32); var faded = WglTestContext.Pixel(pixels, 96, 32);
        Assert.IsTrue(kept[0] > 200 && kept[3] > 200, $"Masked half keeps red: [{string.Join(',', kept)}]");
        Assert.IsTrue(masked[3] < 20, $"Unmasked half is cleared: [{string.Join(',', masked)}]");
        Assert.IsTrue(faded[3] is > 100 and < 160, $"Half opacity: [{string.Join(',', faded)}]");
    });
}
