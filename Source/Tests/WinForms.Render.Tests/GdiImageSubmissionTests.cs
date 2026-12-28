using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms.Rendering;
using ImageSampling = MicroSugar.Mxui.Media.ImageSampling;
using Size = MicroSugar.Mxui.Size;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass, DoNotParallelize]
public class GdiImageSubmissionTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod, DataRow(1d, true), DataRow(1.25d, true), DataRow(1.5d, true),
        DataRow(2d, true), DataRow(2.5d, true), DataRow(2d, false), DataRow(1.3d, true)]
    public void SoftwareFramePreservesPixelsClippingTransformAndSampling(double dpi, bool transient)
    {
        var width = (int)(32 * dpi); var height = (int)(24 * dpi);
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                new[] { (byte)(x * 4), (byte)(y * 5), (byte)((x + y) * 2), (byte)((x * 17 + y * 7) % 256) }.CopyTo(pixels, (y * width + x) * 4);
        // A frame of a software engine is drawn once, an image of the application again and again.
        var frame = DrawingImage.FromOwnedRgba32(width, height, (byte[])pixels.Clone(), transient);
        using var image = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var offset = (y * width + x) * 4;
                image.SetPixel(x, y, Color.FromArgb(pixels[offset + 3], pixels[offset], pixels[offset + 1], pixels[offset + 2]));
            }
        var info = new RenderSurfaceInfo(new Size(width / dpi, height / dpi), width, height, dpi, dpi, 1);
        foreach (var format in new[] { PixelFormat.Format32bppArgb, PixelFormat.Format32bppPArgb, PixelFormat.Format32bppRgb })
        {
            using var expected = new Bitmap(width, height, format);
            using var actual = new Bitmap(width, height, format);
            foreach (var modifier in new[] { 0, 1, 2, 3, 4, 5 })
                foreach (var sampling in new[] { ImageSampling.Linear, ImageSampling.Nearest })
                    foreach (var background in new[] { Color.FromArgb(180, 55, 90, 125), Color.White })
                    {
                        void Paint(Bitmap target, bool optimized)
                        {
                            using var graphics = Graphics.FromImage(target);
                            graphics.Clear(background);
                            using var session = new WinFormsDrawingSession(graphics, info, () => { });
                            if (modifier == 1) { using var clip = new GraphicsPath(); clip.AddEllipse(3, 2, 30, 24); graphics.SetClip(clip, CombineMode.Intersect); }
                            if (modifier == 2) graphics.TranslateTransform(1.5f, 2.25f);
                            if (modifier == 3) graphics.RotateTransform(17);
                            if (modifier == 4) graphics.PixelOffsetMode = PixelOffsetMode.Half;
                            if (modifier == 5) graphics.PixelOffsetMode = PixelOffsetMode.None;
                            if (optimized)
                            {
                                var aligned = false;
                                using var observer = RenderPerformanceDiagnostics.Subscribe(sample => aligned |= sample.Stage == "Gdi.Image.Draw.PixelAligned");
                                using var before = graphics.Transform;
                                var offset = graphics.PixelOffsetMode; var interpolation = graphics.InterpolationMode;
                                ((IImageSamplingDrawingContext)session.Context).DrawImage(frame, new Rect(0, 0, width, height), new Rect(info.LogicalSize), sampling);
                                using var after = graphics.Transform;
                                CollectionAssert.AreEqual(before.Elements, after.Elements);
                                Assert.AreEqual(offset, graphics.PixelOffsetMode); Assert.AreEqual(interpolation, graphics.InterpolationMode);
                                Assert.AreEqual(transient && modifier is 0 or 1 or 4 or 5 &&
                                    (double)(float)(width / dpi) * (float)dpi == width && (double)(float)(height / dpi) * (float)dpi == height, aligned,
                                    "Only an exact, untransformed transient backing frame can use the aligned path.");
                            }
                            else
                            {
                                graphics.InterpolationMode = sampling == ImageSampling.Linear ? InterpolationMode.Bilinear : InterpolationMode.NearestNeighbor;
                                if (sampling == ImageSampling.Nearest) graphics.PixelOffsetMode = PixelOffsetMode.Half;
                                using var attributes = new ImageAttributes(); attributes.SetWrapMode(WrapMode.TileFlipXY);
                                graphics.DrawImage(image, new[] { new PointF(0, 0), new PointF((float)(width / dpi), 0), new PointF(0, (float)(height / dpi)) },
                                    new RectangleF(0, 0, width, height), GraphicsUnit.Pixel, attributes);
                            }
                        }
                        Paint(expected, false); Paint(actual, true);
                        for (var y = 0; y < actual.Height; y++)
                            for (var x = 0; x < actual.Width; x++)
                                Assert.AreEqual(expected.GetPixel(x, y), actual.GetPixel(x, y), $"dpi={dpi} modifier={modifier} sampling={sampling}, pixel={x},{y}");
                    }
        }
    }

    [TestMethod, TestCategory("Performance")]
    public void NativeImageSubmissionAtNormalHighDpiViewport()
    {
        using var image = new Bitmap(2200, 2800, PixelFormat.Format32bppArgb);
        using (var paint = Graphics.FromImage(image)) paint.Clear(Color.FromArgb(180, 55, 90, 125));
        using var target = new Bitmap(2200, 2800);
        using var graphics = Graphics.FromImage(target);
        graphics.ScaleTransform(2, 2); graphics.InterpolationMode = InterpolationMode.Bilinear;
        using var attributes = new ImageAttributes(); attributes.SetWrapMode(WrapMode.TileFlipXY);
        var source = new RectangleF(0, 0, 2200, 2800);
        var destination = new Rectangle(0, 0, 1100, 1400);
        var points = new[] { new PointF(0, 0), new PointF(1100, 0), new PointF(0, 1400) };
        foreach (var mode in new[] { "affine", "unscaled", "rectangle", "unscaled", "affine" })
        {
            void Draw()
            {
                if (mode == "unscaled")
                {
                    var state = graphics.Save(); graphics.ResetTransform();
                    graphics.DrawImageUnscaled(image, 0, 0); graphics.Restore(state);
                }
                else if (mode == "rectangle") graphics.DrawImage(image, destination, 0f, 0f, 2200f, 2800f, GraphicsUnit.Pixel, attributes);
                else graphics.DrawImage(image, points, source, GraphicsUnit.Pixel, attributes);
            }
            for (var i = 0; i < 8; i++) Draw();
            var start = Stopwatch.GetTimestamp();
            for (var i = 0; i < 40; i++) Draw();
            TestContext.WriteLine($"Native {mode} 2200x2800: {Stopwatch.GetElapsedTime(start).TotalMilliseconds / 40:F2}ms/draw; CPU bitmap target, not native present.");
        }
    }
}
