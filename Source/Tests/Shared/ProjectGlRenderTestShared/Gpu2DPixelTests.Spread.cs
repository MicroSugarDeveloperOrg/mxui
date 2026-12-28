using MicroSugar.Mxui.Media;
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
    /// <summary>Standard GradientSpreadMethod on the GPU: a 32px red-to-blue period across a 128px rectangle.</summary>
    [TestMethod]
    public void GradientSpreadRepeatsAndReflects() => Run((native, device) =>
    {
        byte[] At(GradientSpreadMethod method, int x)
        {
            var brush = new LinearGradientBrush(new Point(0, 0.5), new Point(0.25, 0.5), new GradientStop(0, Red), new GradientStop(1, Blue)) { SpreadMethod = method };
            var pixels = Draw(native, device, context => ((IBrushDrawingContext)context).FillRectangle(new Rect(0, 0, 128, 20), brush));
            return WglTestContext.Pixel(pixels, x, 10);
        }
        // x = 40 is t = 1.25: Pad is blue, Repeat restarts (mostly red), Reflect comes back (mostly blue).
        var pad = At(GradientSpreadMethod.Pad, 40); var repeat = At(GradientSpreadMethod.Repeat, 40); var reflect = At(GradientSpreadMethod.Reflect, 40);
        Assert.IsTrue(pad[2] > 240 && pad[0] < 15, $"Pad: [{string.Join(',', pad)}]");
        Assert.IsTrue(repeat[0] > repeat[2] + 80, $"Repeat: [{string.Join(',', repeat)}]");
        Assert.IsTrue(reflect[2] > reflect[0] + 80, $"Reflect: [{string.Join(',', reflect)}]");
        var mirrored = At(GradientSpreadMethod.Reflect, 24); var reflected = At(GradientSpreadMethod.Reflect, 39);
        Assert.IsTrue(Math.Abs(mirrored[0] - reflected[0]) <= 12, "Reflect is symmetric about the period end (x=31.5).");
    });

#if !MXUI_SKIA_GPU_TEST
    /// <summary>Colors computed here, not taken from another shader: a GPU can draw every version of the search wrongly.</summary>
    [TestMethod]
    [DataRow(new[] { 0.0, 0.5, 1 })]
    [DataRow(new[] { 0.25, 0.4, 0.75 })]
    [DataRow(new[] { 0, 0.2, 0.5, 0.5, 0.5, 1 })]
    [DataRow(new[] { 0, 0.1, 0.2, 0.3, 0.6, 0.7, 0.9, 1 })]
    [DataRow(null)]
    public void GradientWithManyStopsHasTheColorOfEverySegment(double[]? offsets) => Run((native, device) =>
    {
        offsets ??= [.. Enumerable.Range(0, 64).Select(i => i / 63.0)];
        var stops = offsets.Select((offset, i) => new GradientStop(offset,
            new MicroSugar.Mxui.Media.Color((byte)(255 - i % 3 * 60), (byte)(i % 2 * 255), (byte)(i * 70 % 256), (byte)(i * 110 % 256)))).ToArray();
        var brush = new LinearGradientBrush(new Point(0, 0.5), new Point(1, 0.5), stops);
        // Shapes before and after it use the other program.
        var pixels = Draw(native, device, context =>
        {
            context.FillRectangle(new Rect(0, 0, 128, 8), Red);
            ((IBrushDrawingContext)context).FillRectangle(new Rect(0, 8, 128, 16), brush);
            context.FillRectangle(new Rect(0, 24, 128, 8), Blue);
        });
        double[] Premultiplied(int i) { var c = stops[i].Color; return [c.R * c.A / 255.0, c.G * c.A / 255.0, c.B * c.A / 255.0, c.A]; }
        for (var x = 0; x < 128; x++)
        {
            var t = (x + 0.5) / 128;
            var end = Array.FindIndex(offsets, 1, offset => t < offset);
            var expected = end < 0 ? Premultiplied(offsets.Length - 1) : Premultiplied(end - 1).Zip(Premultiplied(end), (from, to) =>
                from + (to - from) * Math.Clamp((t - offsets[end - 1]) / (offsets[end] - offsets[end - 1]), 0, 1)).ToArray();
            var actual = WglTestContext.Pixel(pixels, x, 16);
            for (var channel = 0; channel < 4; channel++)
                Assert.AreEqual(expected[channel], actual[channel], 1.5, $"x {x}, channel {channel}: [{string.Join(',', actual)}] for [{string.Join(',', expected)}]");
        }
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255 }, WglTestContext.Pixel(pixels, 64, 4));
        CollectionAssert.AreEqual(new byte[] { 0, 0, 255, 255 }, WglTestContext.Pixel(pixels, 64, 28));
    });
#endif
}
