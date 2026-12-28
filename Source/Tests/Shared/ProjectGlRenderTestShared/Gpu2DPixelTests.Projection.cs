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
    /// <summary>3D projection: pixels well inside the projected plane are drawn, pixels well outside stay empty.</summary>
    [TestMethod]
    [DataRow(0d, 50d)]
    [DataRow(35d, -25d)]
    public void ProjectionDrawsTheProjectedPlane(double angleX, double angleY) => Run((native, device) =>
    {
        var h = new Rotate3DTransform(angleX, angleY, 0, 32, 32, 0, 200).ProjectiveValue;
        var pixels = Draw(native, device, context =>
        {
            context.ConcatTransform(DrawingTransform.Translation(32, 32));
            using (((IProjectiveDrawingContext)context).PushProjection(h, new Rect(0, 0, 64, 64), 64L << 20, default))
                context.FillRectangle(new Rect(0, 0, 64, 64), Red);
        });
        int inside = 0, outside = 0;
        for (var y = 2; y < 128; y += 5)
            for (var x = 2; x < 128; x += 5)
            {
                var margin = h.TryUnproject(new Point(x + .5 - 32, y + .5 - 32), out var local)
                    ? Math.Min(Math.Min(local.X, 64 - local.X), Math.Min(local.Y, 64 - local.Y)) : -100;
                var actual = WglTestContext.Pixel(pixels, x, y);
                if (margin > 3) { Assert.IsTrue(actual[0] > 200 && actual[3] > 200, $"({x},{y}) on the plane: [{string.Join(',', actual)}]"); inside++; }
                else if (margin < -3) { Assert.IsTrue(actual[3] < 30, $"({x},{y}) off the plane: [{string.Join(',', actual)}]"); outside++; }
            }
        Assert.IsTrue(inside > 40 && outside > 40, $"inside {inside}, outside {outside}");
    });
}
