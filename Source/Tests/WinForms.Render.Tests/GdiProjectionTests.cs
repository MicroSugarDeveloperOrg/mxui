using System.Drawing;
using System.Drawing.Imaging;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Colors = MicroSugar.Mxui.Media.Colors;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>3D projection on GDI+ (CPU resampling fallback): the projected plane matches the homography.</summary>
[TestClass]
public class GdiProjectionTests
{
    [TestMethod]
    [DataRow(0d, 50d)]
    [DataRow(35d, -25d)]
    public void ProjectedPlaneMatchesTheHomography(double angleX, double angleY)
    {
        using var bitmap = new Bitmap(200, 200, PixelFormat.Format32bppPArgb);
        var h = new Rotate3DTransform(angleX, angleY, 0, 50, 50, 0, 300).ProjectiveValue;
        using (var graphics = Graphics.FromImage(bitmap))
        using (var session = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new MicroSugar.Mxui.Size(200, 200), 200, 200, 1, 1), () => { }))
        {
            var context = session.Context;
            context.ConcatTransform(DrawingTransform.Translation(50, 50));
            using (((IProjectiveDrawingContext)context).PushProjection(h, new Rect(0, 0, 100, 100), 64L << 20, default))
                context.FillRectangle(new Rect(0, 0, 100, 100), Colors.Red);
        }
        int inside = 0, outside = 0;
        for (var y = 2; y < 200; y += 6)
            for (var x = 2; x < 200; x += 6)
            {
                var margin = h.TryUnproject(new MicroSugar.Mxui.Point(x + .5 - 50, y + .5 - 50), out var local)
                    ? Math.Min(Math.Min(local.X, 100 - local.X), Math.Min(local.Y, 100 - local.Y)) : -100;
                var pixel = bitmap.GetPixel(x, y);
                if (margin > 3) { Assert.IsTrue(pixel.R > 200 && pixel.A > 200, $"({x},{y}) on the plane: {pixel}"); inside++; }
                else if (margin < -3) { Assert.IsTrue(pixel.A < 30, $"({x},{y}) off the plane: {pixel}"); outside++; }
            }
        Assert.IsTrue(inside > 100 && outside > 100, $"inside {inside}, outside {outside}");
    }
}
