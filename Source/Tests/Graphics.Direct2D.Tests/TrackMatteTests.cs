using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct2D;
using MicroSugar.Mxui.Rendering.Direct3D11;

namespace MicroSugar.Mxui.Graphics.Tests;

[TestClass]
public sealed class TrackMatteTests
{
    [TestMethod]
    [DataRow(false, false, false)]
    [DataRow(false, false, true)]
    [DataRow(false, true, false)]
    [DataRow(false, true, true)]
    [DataRow(true, false, false)]
    [DataRow(true, false, true)]
    [DataRow(true, true, false)]
    [DataRow(true, true, true)]
    public void TransformedTrackMattePublishesInsideAClippedFrame(bool retained, bool extendedColor, bool inverted)
    {
        using var device = new Direct3D11Device();
        IGpuSurfaceLease? output = null;
        var space = extendedColor ? GpuColorSpace.ExtendedLinearSrgb : GpuColorSpace.Srgb;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device, colorSpace: space);
        var info = new RenderSurfaceInfo(new Size(1044, 801), 1044, 801, 1, 1, 1);
        using (var firstFrame = backend.BeginGpuDraw(info, new(1, TimeSpan.Zero, TimeSpan.Zero)))
            firstFrame.Context.FillRectangle(new Rect(info.LogicalSize), Colors.White);

        Rect? damage = retained ? new Rect(20, 130, 1002, 530) : null;
        using (var frame = backend.BeginGpuDraw(info, new(2, TimeSpan.Zero, TimeSpan.Zero, damage)))
        {
            var context = frame.Context;
            context.FillRectangle(new Rect(info.LogicalSize), Colors.White);
            using var page = context.Save();
            ((IPathClipDrawingContext)context).ClipPath(new DrawingPathBuilder().AddRoundedRectangle(new Rect(20, 130, 1002, 530), 5).Build());
            context.ConcatTransform(DrawingTransform.Translation(31, 220.484375));
            context.ClipRectangle(new Rect(0, 0, 200, 160));
            context.ConcatTransform(DrawingTransform.Translation(20, 0).Concat(DrawingTransform.Scaling(1.6, 1.6)));
            var layers = (IBlendLayerDrawingContext)context;
            using (layers.PushBlendLayer(1, DrawingBlendMode.SourceOver, null, 64L << 20))
            {
                using (context.Save())
                {
                    context.ConcatTransform(DrawingTransform.Translation(10, 0));
                    context.FillPath(new DrawingPathBuilder()
                        .MoveTo(20, 30).LineTo(60, 30).LineTo(60, 70).LineTo(20, 70).Close()
                        .MoveTo(40, 30).LineTo(80, 30).LineTo(80, 70).LineTo(40, 70).Close().Build(), Colors.Blue);
                }
                var maskMode = inverted ? DrawingBlendMode.DestinationOut : DrawingBlendMode.DestinationIn;
                using (layers.PushBlendLayer(1, maskMode, null, 64L << 20))
                {
                    Assert.IsTrue(layers.SupportsBlendMode(DrawingBlendMode.Multiply),
                        "A nested destination-dependent composite needs a materialized, readable source.");
                    var circle = new DrawingPathBuilder().MoveTo(90, 50)
                        .CubicTo(90, 72.1, 72.1, 90, 50, 90).CubicTo(27.9, 90, 10, 72.1, 10, 50)
                        .CubicTo(10, 27.9, 27.9, 10, 50, 10).CubicTo(72.1, 10, 90, 27.9, 90, 50).Close().Build();
                    context.FillPath(circle, Colors.White);
                }
            }
        }
        Assert.AreEqual(2L, backend.SubmittedFrames);
        Assert.IsNotNull(output);
        var format = extendedColor ? GpuPixelFormat.Rgba16Float : GpuPixelFormat.Bgra8;
        var pixels = GpuPixelProbe.Read(device, output, format);
        foreach (var (x, y, expectedRed) in new[] { (130, 301, inverted ? 255 : 0), (193, 273, inverted ? 0 : 255), (230, 300, 255) })
        {
            var index = y * info.PixelWidth + x;
            var red = extendedColor ? (float)BitConverter.ToHalf(pixels, index * 8) * 255 : pixels[index * 4 + 2];
            Assert.AreEqual(expectedRed, red, 1, $"Red at ({x},{y}).");
        }
    }
}
