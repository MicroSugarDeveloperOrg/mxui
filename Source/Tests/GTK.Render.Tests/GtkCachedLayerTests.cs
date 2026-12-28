using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.GTK.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Colors = MicroSugar.Mxui.Media.Colors;

namespace MicroSugar.Mxui.ContractTests;

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;

/// <summary>Retained CacheMode layers on Cairo: recorded once, replayed under a later, moved transform.</summary>
[TestClass]
public class GtkCachedLayerTests
{
    [TestMethod]
    public void RecordedLayerReplaysUnderAMovedTransform()
    {
        using var element = new DrawingBorder();
        var key = new EffectLayerKey(element, 1, 1);
        var painted = 0;
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 200, 100);
        void Frame(double x)
        {
            using var native = new Cairo.Context(target);
            native.Operator = Cairo.Operator.Clear; native.Paint(); native.Operator = Cairo.Operator.Over;
            using var session = new GtkDrawingSession(native, new RenderSurfaceInfo(new Size(200, 100), 200, 100, 1, 1), () => { });
            var context = session.Context; var layers = (ICachedLayerDrawingContext)context;
            using (context.Save())
            {
                context.ConcatTransform(DrawingTransform.Translation(x, 10));
                if (!layers.TryDrawCachedLayer(key, new Rect(0, 0, 40, 30), 1))
                    using (layers.PushCachedLayer(key, new Rect(0, 0, 40, 30), 1, 64L << 20)) { context.FillRectangle(new Rect(0, 0, 40, 30), Colors.Red); painted++; }
            }
        }
        Frame(10);
        Frame(120);
        Assert.AreEqual(1, painted, "The second frame replays the retained layer.");
        target.Flush();
        int Pixel(int x, int y) => BitConverter.ToInt32(target.Data, y * target.Stride + x * 4);
        Assert.AreEqual(255, (Pixel(140, 25) >> 16) & 255, "Replayed at the new position (red).");
        Assert.AreEqual(0, (Pixel(30, 25) >> 24) & 255, "Nothing at the old position in the new frame.");
    }
}
