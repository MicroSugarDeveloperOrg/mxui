using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Rendering.Direct2D;

namespace MicroSugar.Mxui.Graphics.Tests;

/// <summary>Blend layers on Direct2D: a DestinationIn mask layer and layer opacity (native composite modes).</summary>
[TestClass]
public sealed class BlendLayerTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void MaskLayerKeepsOnlyTheMaskedHalfAndOpacityFades(bool bounded)
    {
        using var device = new Direct3D11Device();
        IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        var info = new RenderSurfaceInfo(new Size(200, 150), 200, 150, 1, 1, 1);
        using (var session = backend.BeginGpuDraw(info, new(1, TimeSpan.Zero, TimeSpan.Zero)))
        {
            var context = session.Context;
            var layers = (IBlendLayerDrawingContext)context;
            Assert.IsTrue(layers.SupportsBlendMode(DrawingBlendMode.DestinationIn));
            Assert.IsTrue(layers.SupportsBlendMode(DrawingBlendMode.Multiply), "Separable modes blend against the readable root target.");
            Rect? bounds = bounded ? new Rect(0, 0, 100, 100) : null;
            // Left square: red content, masked to its left half.
            using (layers.PushBlendLayer(1, DrawingBlendMode.SourceOver, bounds, 64L << 20))
            {
                context.FillRectangle(new Rect(0, 0, 100, 100), Colors.Red);
                using (layers.PushBlendLayer(1, DrawingBlendMode.DestinationIn, bounds, 64L << 20))
                    context.FillRectangle(new Rect(0, 0, 50, 100), Colors.Black);
            }
            // Bottom strip: cyan multiplied onto yellow (Blend effect on the backdrop copy).
            context.FillRectangle(new Rect(0, 100, 200, 50), new MicroSugar.Mxui.Media.Color(255, 255, 255, 0));
            using (layers.PushBlendLayer(1, DrawingBlendMode.Multiply, bounded ? new Rect(0, 100, 200, 50) : null, 64L << 20))
                context.FillRectangle(new Rect(0, 100, 200, 50), new MicroSugar.Mxui.Media.Color(255, 0, 255, 255));
            // Right square: blue at half opacity.
            using (layers.PushBlendLayer(.5, DrawingBlendMode.SourceOver, bounded ? new Rect(100, 0, 100, 100) : null, 64L << 20))
                context.FillRectangle(new Rect(100, 0, 100, 100), Colors.Blue);
        }
        var pixels = GpuPixelProbe.Read(device, output!);
        byte A(int x, int y) => pixels[(y * 200 + x) * 4 + 3];
        byte R(int x, int y) => pixels[(y * 200 + x) * 4 + 2];
        Assert.IsTrue(R(25, 50) > 200 && A(25, 50) > 200, $"The masked half keeps the content: R {R(25, 50)} A {A(25, 50)}; strip {R(100, 125)},{A(100, 125)}; right {A(150, 50)}");
        Assert.IsTrue(A(75, 50) < 20, "The unmasked half is cleared.");
        Assert.IsTrue(A(150, 50) is > 100 and < 160, $"Half opacity: alpha {A(150, 50)}");
        byte G(int x, int y) => pixels[(y * 200 + x) * 4 + 1]; byte B(int x, int y) => pixels[(y * 200 + x) * 4];
        Assert.IsTrue(R(100, 125) < 40 && G(100, 125) > 220 && B(100, 125) < 40, $"Yellow x cyan = green: {R(100, 125)},{G(100, 125)},{B(100, 125)}");
        backend.Dispose();
    }
}
