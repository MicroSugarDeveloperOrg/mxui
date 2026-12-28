using System.Numerics;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>3D transforms, phase 1: projective math and Rotate3DTransform against a 4×4 reference.</summary>
[TestClass]
public class Projection3DMathContractTests
{
    // Reference: the standard 4×4 composition (row vectors), projected point (x, y, 0, 1).
    private static Point Reference(double ax, double ay, double az, double cx, double cy, double cz, double depth, Point p)
    {
        static float R(double degrees) => (float)(degrees * Math.PI / 180);
        var m = Matrix4x4.CreateTranslation(-(float)cx, -(float)cy, -(float)cz) * Matrix4x4.CreateRotationX(R(ax)) * Matrix4x4.CreateRotationY(R(ay)) *
                Matrix4x4.CreateRotationZ(R(az)) * Matrix4x4.CreateTranslation((float)cx, (float)cy, (float)cz);
        if (depth != 0) { var perspective = Matrix4x4.Identity; perspective.M34 = -1 / (float)depth; m *= perspective; }
        var v = Vector4.Transform(new Vector4((float)p.X, (float)p.Y, 0, 1), m);
        return new Point(v.X / v.W, v.Y / v.W);
    }

    [TestMethod]
    [DataRow(0, 35, 0, 50, 40, 0, 300)]
    [DataRow(25, 0, 0, 50, 40, 0, 300)]
    [DataRow(20, -30, 15, 10, 70, 25, 500)]
    [DataRow(60, 0, 0, 0, 0, 0, 0)]
    public void MatchesTheStandardFourByFourComposition(double ax, double ay, double az, double cx, double cy, double cz, double depth)
    {
        var transform = new Rotate3DTransform(ax, ay, az, cx, cy, cz, depth);
        Assert.IsTrue(transform.IsProjective);
        foreach (var corner in new[] { new Point(0, 0), new Point(100, 0), new Point(0, 80), new Point(100, 80), new Point(37, 61) })
        {
            Assert.IsTrue(transform.ProjectiveValue.TryTransformPoint(corner, out var actual));
            var expected = Reference(ax, ay, az, cx, cy, cz, depth, corner);
            Assert.AreEqual(expected.X, actual.X, 1e-2, $"x of {corner}"); Assert.AreEqual(expected.Y, actual.Y, 1e-2, $"y of {corner}");
        }
    }

    [TestMethod]
    public void ZOnlyRotationStaysAffineAndZeroIsIdentity()
    {
        Assert.IsFalse(new Rotate3DTransform().IsProjective);
        Assert.IsTrue(new Rotate3DTransform().Value.IsIdentity);
        var z = new Rotate3DTransform(0, 0, 30, 10, 20, 0, 400);
        Assert.IsFalse(z.IsProjective, "A rotation about Z alone keeps the affine pipeline.");
        var expected = DrawingTransform.Translation(10, 20).Concat(DrawingTransform.Rotation(30 * Math.PI / 180)).Concat(DrawingTransform.Translation(-10, -20));
        var p = z.Value.TransformPoint(new Point(50, 5)); var q = expected.TransformPoint(new Point(50, 5));
        Assert.AreEqual(q.X, p.X, 1e-9); Assert.AreEqual(q.Y, p.Y, 1e-9);
        Assert.IsTrue(new Rotate3DTransform { AngleY = 360 }.Value.IsIdentity);
    }

    [TestMethod]
    public void InverseRoundTripsAndConcatOrderMatchesAffine()
    {
        var h = new Rotate3DTransform(20, -30, 15, 50, 40, 10, 400).ProjectiveValue;
        Assert.IsTrue(h.TryInvert(out var inverse));
        foreach (var point in new[] { new Point(0, 0), new Point(90, 10), new Point(30, 70) })
        {
            Assert.IsTrue(h.TryTransformPoint(point, out var projected));
            Assert.IsTrue(inverse.TryTransformPoint(projected, out var back));
            Assert.AreEqual(point.X, back.X, 1e-6); Assert.AreEqual(point.Y, back.Y, 1e-6);
        }
        var a = DrawingTransform.Translation(5, 7); var b = DrawingTransform.Rotation(0.3).Concat(DrawingTransform.Scaling(2, 3));
        var affine = a.Concat(b).TransformPoint(new Point(3, 4));
        Assert.IsTrue(DrawingProjectiveTransform.FromAffine(a).Concat(b).TryTransformPoint(new Point(3, 4), out var projective));
        Assert.AreEqual(affine.X, projective.X, 1e-9); Assert.AreEqual(affine.Y, projective.Y, 1e-9);
    }

    [TestMethod]
    public void BehindTheViewerAndEdgeOnAreReported()
    {
        // Depth 50, AngleY -60°: points with x > ~57.7 pass behind the viewer.
        var tilted = new Rotate3DTransform(0, -60, 0, 0, 0, 0, 50).ProjectiveValue;
        Assert.IsFalse(tilted.TryTransformBounds(new Rect(0, 0, 200, 100), out _));
        Assert.IsTrue(tilted.TryTransformBounds(new Rect(0, 0, 20, 100), out var near));
        Assert.IsTrue(near.Width > 0 && near.Height > 0);
        var edgeOn = new Rotate3DTransform(0, 90, 0, 0, 0, 0, 0).ProjectiveValue;
        Assert.IsFalse(edgeOn.TryInvert(out _), "An edge-on plane has no inverse.");
    }

    [TestMethod]
    public void DeviceCompositeMapsLayerPixelsThroughTheDeviceHomography()
    {
        var h = new Rotate3DTransform(15, -35, 5, 40, 30, 0, 350).ProjectiveValue;
        var device = DrawingTransform.Scaling(1.75, 1.75).Concat(DrawingTransform.Translation(12, -7)).Concat(DrawingTransform.Rotation(0.2));
        var composite = h.ToDeviceComposite(device, 30, 20);
        foreach (var pixel in new[] { new Point(0, 0), new Point(55, 12), new Point(90, 70) })
        {
            var local = device.Inverse().TransformPoint(new Point(pixel.X + 30, pixel.Y + 20));
            Assert.IsTrue(h.TryTransformPoint(local, out var projected));
            var expected = device.TransformPoint(projected);
            Assert.IsTrue(composite.TryTransformPoint(pixel, out var actual));
            Assert.AreEqual(expected.X, actual.X, 1e-6); Assert.AreEqual(expected.Y, actual.Y, 1e-6);
        }
        var values = composite.ToNativeMatrixValues();
        Assert.AreEqual((float)composite.M31, values[2]); Assert.AreEqual((float)composite.M13, values[6]);
    }

    [TestMethod]
    public void CpuResamplerReproducesTranslationsAndFillsTheProjectedQuad()
    {
        const int size = 8; var source = new byte[size * size * 4];
        for (var i = 0; i < size * size; i++) { source[i * 4] = (byte)(i * 3); source[i * 4 + 1] = 40; source[i * 4 + 2] = 200; source[i * 4 + 3] = 255; }
        var shift = DrawingProjectiveTransform.FromAffine(DrawingTransform.Translation(10, 5));
        Assert.IsTrue(DrawingProjectiveResampler.TryGetBounds(shift, size, size, 100, 100, out var area));
        Assert.AreEqual((10, 5, size, size), (area.X, area.Y, area.Width, area.Height));
        var destination = new byte[area.Width * area.Height * 4];
        DrawingProjectiveResampler.Resample(source, size, size, size * 4, shift, destination, area, area.Width * 4);
        CollectionAssert.AreEqual(source, destination, "An integer translation copies pixels exactly.");

        // Perspective: a 32×32 layer whose pixels are local units, tilted about Y with strong perspective.
        const int large = 32; var plane = new byte[large * large * 4];
        for (var i = 0; i < large * large; i++) plane[i * 4 + 3] = 255;
        var h = new Rotate3DTransform(0, 50, 0, 16, 16, 0, 60).ProjectiveValue.ToDeviceComposite(DrawingTransform.Translation(20, 20), 20, 20);
        Assert.IsTrue(DrawingProjectiveResampler.TryGetBounds(h, large, large, 200, 200, out var projected));
        var output = new byte[projected.Width * projected.Height * 4];
        DrawingProjectiveResampler.Resample(plane, large, large, large * 4, h, output, projected, projected.Width * 4);
        int inside = 0, outside = 0;
        for (var y = 0; y < projected.Height; y++)
            for (var x = 0; x < projected.Width; x++)
            {
                var alpha = output[(y * projected.Width + x) * 4 + 3];
                if (!h.TryUnproject(new Point(projected.X + x + .5, projected.Y + y + .5), out var local)) { Assert.AreEqual(0, alpha); continue; }
                var margin = Math.Min(Math.Min(local.X, large - local.X), Math.Min(local.Y, large - local.Y));
                if (margin > 1) { Assert.AreEqual(255, alpha, $"({x},{y})"); inside++; }
                else if (margin < -1) { Assert.AreEqual(0, alpha, $"({x},{y})"); outside++; }
            }
        Assert.IsTrue(inside > 200 && outside > 10, $"inside {inside}, outside {outside}");
    }

    [TestMethod]
    public void GroupsComposeProjectiveChildren()
    {
        var rotate = new Rotate3DTransform(0, 30, 0, 50, 50, 0, 300);
        var group = new TransformGroup { Children = { new TranslateTransform { X = 10 }, rotate } };
        Assert.IsTrue(group.IsProjective);
        Assert.IsTrue(group.ProjectiveValue.TryTransformPoint(new Point(20, 20), out var grouped));
        Assert.IsTrue(rotate.ProjectiveValue.TryTransformPoint(new Point(20, 20), out var rotated));
        Assert.AreEqual(rotated.X + 10, grouped.X, 1e-9, "The group applies its later child first, like the affine Value.");
        Assert.AreEqual(rotated.Y, grouped.Y, 1e-9);
        Assert.IsFalse(new TransformGroup { Children = { new TranslateTransform { X = 1 } } }.IsProjective);
    }
}
