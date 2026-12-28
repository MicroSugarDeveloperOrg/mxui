using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.GTK.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Color = MicroSugar.Mxui.Media.Color;
using Colors = MicroSugar.Mxui.Media.Colors;

namespace MicroSugar.Mxui.ContractTests;

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;

/// <summary>Blend layers on Cairo: Multiply against the backdrop (native blend operator) and a DestinationIn mask.</summary>
[TestClass]
public class GtkBlendLayerTests
{
    [TestMethod]
    public void MultiplyAndMaskComposite()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 200, 100);
        using (var native = new Cairo.Context(target))
        using (var session = new GtkDrawingSession(native, new RenderSurfaceInfo(new Size(200, 100), 200, 100, 1, 1), () => { }))
        {
            var context = session.Context;
            var layers = (IBlendLayerDrawingContext)context;
            context.FillRectangle(new Rect(0, 0, 200, 100), Color.FromRgb(255, 255, 0));
            using (layers.PushBlendLayer(1, DrawingBlendMode.Multiply, new Rect(0, 0, 100, 100), 64L << 20))
                context.FillRectangle(new Rect(0, 0, 100, 100), Color.FromRgb(0, 255, 255));
            using (layers.PushBlendLayer(1, DrawingBlendMode.SourceOver, new Rect(100, 0, 100, 100), 64L << 20))
            {
                context.FillRectangle(new Rect(100, 0, 100, 100), Colors.Red);
                using (layers.PushBlendLayer(1, DrawingBlendMode.DestinationIn, new Rect(100, 0, 100, 100), 64L << 20))
                    context.FillRectangle(new Rect(100, 0, 50, 100), Colors.Black);
            }
        }
        target.Flush();
        var data = target.Data;
        (int A, int R, int G, int B) Pixel(int x, int y)
        {
            var p = BitConverter.ToInt32(data, y * target.Stride + x * 4);
            return ((p >> 24) & 255, (p >> 16) & 255, (p >> 8) & 255, p & 255);
        }
        var multiplied = Pixel(50, 50);
        Assert.IsTrue(multiplied.R < 30 && multiplied.G > 220 && multiplied.B < 30, $"Yellow x cyan = green: {multiplied}");
        var kept = Pixel(125, 50); var masked = Pixel(175, 50);
        Assert.IsTrue(kept.R > 220 && kept.G < 30, $"Masked half keeps red: {kept}");
        Assert.IsTrue(masked.R > 220 && masked.G > 220 && masked.B < 30, $"Unmasked half shows the yellow backdrop: {masked}");
    }
}
