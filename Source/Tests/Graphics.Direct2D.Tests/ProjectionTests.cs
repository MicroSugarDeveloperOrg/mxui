using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Rendering.Direct2D;

namespace MicroSugar.Mxui.Graphics.Tests;

/// <summary>3D projection through Direct2D's 3D Transform effect: the projected plane, bounded and unbounded capture.</summary>
[TestClass]
public sealed class ProjectionTests
{
    [TestMethod]
    [DataRow(true, 0d, 50d)]
    [DataRow(false, 0d, 50d)]
    [DataRow(true, 35d, -25d)]
    public void ProjectedPlaneMatchesTheHomography(bool bounded, double angleX, double angleY)
    {
        using var device = new Direct3D11Device();
        IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        var info = new RenderSurfaceInfo(new Size(200, 200), 400, 400, 2, 2, 1);
        var h = new Rotate3DTransform(angleX, angleY, 0, 50, 50, 0, 300).ProjectiveValue;
        using (var session = backend.BeginGpuDraw(info, new(1, TimeSpan.Zero, TimeSpan.Zero)))
        {
            var context = session.Context;
            using (context.Save())
            {
                context.ConcatTransform(DrawingTransform.Translation(50, 50));
                using (((IProjectiveDrawingContext)context).PushProjection(h, bounded ? new Rect(0, 0, 100, 100) : null, 64L * 1024 * 1024, default))
                    context.FillRectangle(new Rect(0, 0, 100, 100), Colors.Red);
            }
        }
        var pixels = GpuPixelProbe.Read(device, output!);
        int inside = 0, outside = 0;
        for (var y = 3; y < 400; y += 9)
            for (var x = 3; x < 400; x += 9)
            {
                var logical = new Point((x + .5) / 2 - 50, (y + .5) / 2 - 50);
                var margin = h.TryUnproject(logical, out var local) ? Math.Min(Math.Min(local.X, 100 - local.X), Math.Min(local.Y, 100 - local.Y)) : -100;
                var i = (y * 400 + x) * 4;
                if (margin > 3) { Assert.IsTrue(pixels[i + 2] > 200 && pixels[i + 3] > 200, $"({x},{y}) on the plane"); inside++; }
                else if (margin < -3) { Assert.IsTrue(pixels[i + 3] < 30, $"({x},{y}) off the plane"); outside++; }
            }
        Assert.IsTrue(inside > 100 && outside > 100, $"inside {inside}, outside {outside}");
        backend.Dispose();
        Assert.AreEqual(0L, device.AllocatedSurfaceBytes);
    }
}
