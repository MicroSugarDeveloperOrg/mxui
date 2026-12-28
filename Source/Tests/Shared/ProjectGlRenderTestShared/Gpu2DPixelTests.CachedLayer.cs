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
    /// <summary>Retained CacheMode layers: recorded once, replayed (without painting) under a moved transform.</summary>
    [TestMethod]
    public void CachedLayerReplaysUnderAMovedTransform() => Run((native, device) =>
    {
        using var element = new MicroSugar.Mxui.DrawControls.DrawingBorder();
        var key = new EffectLayerKey(element, 1, 1);
        var painted = 0;
        void Paint(IDrawingContext context, double x)
        {
            var layers = (ICachedLayerDrawingContext)context;
            using (context.Save())
            {
                context.ConcatTransform(DrawingTransform.Translation(x, 10));
                if (!layers.TryDrawCachedLayer(key, new Rect(0, 0, 40, 30), 1))
                    using (layers.PushCachedLayer(key, new Rect(0, 0, 40, 30), 1, 64L << 20)) { context.FillRectangle(new Rect(0, 0, 40, 30), Red); painted++; }
            }
        }
        Draw(native, device, context => Paint(context, 10));
        var pixels = Draw(native, device, context => Paint(context, 70));
        Assert.AreEqual(1, painted, "The second frame replays the retained layer.");
        var moved = WglTestContext.Pixel(pixels, 90, 25); var old = WglTestContext.Pixel(pixels, 20, 25);
        Assert.IsTrue(moved[0] > 200 && moved[3] > 200, $"Replayed at the new position: [{string.Join(',', moved)}]");
        Assert.IsTrue(old[3] < 20, $"Nothing at the old position: [{string.Join(',', old)}]");
    });
}
