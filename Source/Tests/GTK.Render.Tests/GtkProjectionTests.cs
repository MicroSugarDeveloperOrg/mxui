using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.GTK.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Colors = MicroSugar.Mxui.Media.Colors;

namespace MicroSugar.Mxui.ContractTests;

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;

/// <summary>3D projection on Cairo (CPU resampling fallback): the projected plane matches the homography.</summary>
[TestClass]
public class GtkProjectionTests
{
    [TestMethod]
    [DataRow(0d, 50d)]
    [DataRow(35d, -25d)]
    public void ProjectedPlaneMatchesTheHomography(double angleX, double angleY)
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 200, 200);
        var h = new Rotate3DTransform(angleX, angleY, 0, 50, 50, 0, 300).ProjectiveValue;
        using (var native = new Cairo.Context(target))
        using (var session = new GtkDrawingSession(native, new RenderSurfaceInfo(new Size(200, 200), 200, 200, 1, 1), () => { }))
        {
            var context = session.Context;
            context.ConcatTransform(DrawingTransform.Translation(50, 50));
            using (((IProjectiveDrawingContext)context).PushProjection(h, new Rect(0, 0, 100, 100), 64L << 20, default))
                context.FillRectangle(new Rect(0, 0, 100, 100), Colors.Red);
        }
        target.Flush();
        var data = target.Data;
        int inside = 0, outside = 0;
        for (var y = 2; y < 200; y += 6)
            for (var x = 2; x < 200; x += 6)
            {
                var margin = h.TryUnproject(new Point(x + .5 - 50, y + .5 - 50), out var local)
                    ? Math.Min(Math.Min(local.X, 100 - local.X), Math.Min(local.Y, 100 - local.Y)) : -100;
                var pixel = BitConverter.ToInt32(data, y * target.Stride + x * 4);
                int alpha = (pixel >> 24) & 255, red = (pixel >> 16) & 255;
                if (margin > 3) { Assert.IsTrue(red > 200 && alpha > 200, $"({x},{y}) on the plane: {pixel:x8}"); inside++; }
                else if (margin < -3) { Assert.IsTrue(alpha < 30, $"({x},{y}) off the plane: {pixel:x8}"); outside++; }
            }
        Assert.IsTrue(inside > 100 && outside > 100, $"inside {inside}, outside {outside}");
    }
}
