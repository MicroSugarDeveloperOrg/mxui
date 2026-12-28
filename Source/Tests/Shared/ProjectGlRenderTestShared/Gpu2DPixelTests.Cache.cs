using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
#if MXUI_SKIA_GPU_TEST
using MicroSugar.Mxui.Rendering.Skia.Gpu;
#if MXUI_GLES
using MicroSugar.Mxui.Rendering.OpenGLES;
#else
using MicroSugar.Mxui.Rendering.OpenGL;
#endif
using OpenGlDrawingBackend = MicroSugar.Mxui.Rendering.Skia.Gpu.SkiaGlDrawingBackend;
#elif MXUI_GLES
using MicroSugar.Mxui.Rendering.OpenGLES;
#else
using MicroSugar.Mxui.Rendering.OpenGL;
#endif
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Color = MicroSugar.Mxui.Media.Color;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

#if MXUI_SKIA_GPU_TEST
namespace MicroSugar.Mxui.SkiaGpu.Tests;
#elif MXUI_GLES
namespace MicroSugar.Mxui.OpenGles.Tests;
#else
namespace MicroSugar.Mxui.OpenGl.Tests;
#endif

// The texture cache: the least recently used entry goes first, and a page may need more entries than fit.
public sealed partial class Gpu2DPixelTests
{
    [TestMethod, DataRow(256), DataRow(257), DataRow(600)]
    public void DensePageDrawsEveryText(int count) => Run((native, device) =>
    {
        var layouts = Enumerable.Range(0, count).Select(i => (TextLayout)new MaskLayout(new TextLayoutRequest("t" + i), Owner, 1, new Size(3, 8))).ToArray();
        for (var frame = 0; frame < 2; frame++)
        {
            var pixels = Draw(native, device, context =>
            {
                for (var i = 0; i < count; i++) ((ITextLayoutContext)context).DrawTextLayout(layouts[i], new Point(i % 40 * 3, i / 40 * 8), Red);
            });
            foreach (var i in new[] { 0, count / 2, count - 1 }) Pixel(pixels, i % 40 * 3 + 1, i / 40 * 8 + 4, 128, 0, 0, 128);
        }
    });

    [TestMethod, DataRow(128), DataRow(129), DataRow(300)]
    public void DensePageDrawsEveryImage(int count) => Run((native, device) =>
    {
        var pixels = Draw(native, device, context =>
        {
            for (var i = 0; i < count; i++) ((IImageDrawingContext)context).DrawImage(DrawingImage.FromRgba32(1, 1, [255, 0, 0, 255]), new Rect(0, 0, 1, 1), new Rect(i % 40 * 3, i / 40 * 8, 3, 8));
        });
        foreach (var i in new[] { 0, count / 2, count - 1 }) Pixel(pixels, i % 40 * 3 + 1, i / 40 * 8 + 4, 255, 0, 0, 255);
    });

#if !MXUI_SKIA_GPU_TEST
    [TestMethod]
    public void StreamedImagesDoNotPushOutTextThatEveryFrameDraws() => Run((native, _) =>
    {
        using var device = new OpenGlDrawingBackend(native.GetProcAddress, 1_500_000);
        var info = new RenderSurfaceInfo(new Size(100, 60), 100, 60, 1, 1, 1);
        var layout = new MaskLayout(new TextLayoutRequest("label"), Owner, 1, new Size(20, 10));
        var pixels = new byte[256 * 256 * 4];
        for (var i = 0; i < pixels.Length; i += 4) { pixels[i + 2] = 255; pixels[i + 3] = 255; }
        long settled = 0;
        for (var frame = 0; frame < 40; frame++)
        {
            using (var session = device.BeginDraw(info, new MaskText(), Owner))
            {
                ((IImageDrawingContext)session.Context).DrawImage(DrawingImage.FromRgba32(256, 256, pixels), new Rect(0, 0, 256, 256), new Rect(50, 0, 50, 60));
                ((ITextLayoutContext)session.Context).DrawTextLayout(layout, new Point(0, 0), Red);
                Assert.AreEqual(128, RootPixel(native, device, 5, 5)[0], 1);
                Assert.AreEqual(255, RootPixel(native, device, 70, 30)[2]);
            }
            Assert.IsLessThanOrEqualTo(device.TextureLimitBytes, device.TextureBytes);
            if (frame == 9) settled = device.TextUploads;
        }
        Assert.AreEqual(settled, device.TextUploads, "A camera or a video would draw every text again in every frame.");
    });
#endif
}
