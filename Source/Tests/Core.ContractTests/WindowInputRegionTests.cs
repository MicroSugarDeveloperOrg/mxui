using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class WindowInputRegionTests
{
    [TestMethod]
    public void EmptySnapshotIsEmptyAndDoesNotAliasTheCaller()
    {
        var empty = new WindowInputRegion();
        Assert.IsFalse(empty.Contains(new Point(.5, .5)));
        Assert.AreEqual(0, empty.GetRectangles(200, 100).Count);
        WindowShapePrimitive[] source = { new WindowShapeRectangle(new Rect(.2, .2, .6, .6)) };
        var region = new WindowInputRegion(source);
        source[0] = new WindowShapeRectangle(new Rect(2, 2, 1, 1));
        Assert.IsTrue(region.Contains(new Point(.5, .5)));
        Assert.IsFalse(region.Contains(new Point(-.1, .5)));
        Assert.IsFalse(region.Contains(new Point(double.NaN, .5)));
    }
    [TestMethod]
    public void GeometryUnionAndNativeRectanglesAgreeAtEveryPixelCenter()
    {
        var region = new WindowInputRegion(
            new WindowShapeEllipse(new Point(.3, .45), .25, .4),
            new WindowShapeRectangle(new Rect(.3, .3, .4, .3)),
            new WindowShapePolygon(new Point(.55, .2), new Point(.95, .5), new Point(.55, .8)));
        foreach (var size in new[] { (73, 51), (146, 102), (127, 89) })
        {
            var rectangles = region.GetRectangles(size.Item1, size.Item2);
            for (var y = 0; y < size.Item2; y++) for (var x = 0; x < size.Item1; x++)
            {
                var expected = region.Contains(new Point((x + .5) / size.Item1, (y + .5) / size.Item2));
                var actual = rectangles.Any(r => x >= r.X && x < r.Right && y >= r.Y && y < r.Bottom);
                Assert.AreEqual(expected, actual, $"{x},{y} at {size}");
            }
        }
    }
    [TestMethod]
    public void OverlappingInputRectanglesMergeWithoutAnXorHole()
    {
        var region = new WindowInputRegion(new WindowShapeRectangle(new Rect(0, 0, .7, 1)),
            new WindowShapeRectangle(new Rect(.3, 0, .7, 1)));
        var rectangles = region.GetRectangles(120, 80);
        Assert.AreEqual(1, rectangles.Count);
        Assert.AreEqual(new Rect(0, 0, 120, 80), rectangles[0]);
    }
    [TestMethod]
    public void ImageAlphaThresholdPreservesHolesAndCopiesItsInput()
    {
        var pixels = new byte[4 * 4 * 4];
        for (var i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
        pixels[(1 * 4 + 1) * 4 + 3] = 0;
        pixels[(2 * 4 + 2) * 4 + 3] = 40;
        var region = DrawingWindowInputRegion.FromImage(DrawingImage.FromRgba32(4, 4, pixels), 40);
        Array.Clear(pixels);
        Assert.IsTrue(region.Contains(new Point(.125, .125)));
        Assert.IsFalse(region.Contains(new Point(.375, .375)));
        Assert.IsFalse(region.Contains(new Point(.625, .625)));
        Assert.AreEqual(0, DrawingWindowInputRegion.FromImage(DrawingImage.FromRgba32(1, 1, new byte[4])).Primitives.Count);
    }
    [TestMethod]
    public void VectorInputPreservesHolesUsingTheGeometryFillRule()
    {
        var geometry = DrawingGeometry.Parse("M0 0 L100 0 L100 100 L0 100 Z M25 25 L25 75 L75 75 L75 25 Z");
        var region = DrawingWindowInputRegion.FromGeometry(geometry, 100, 100);
        Assert.IsTrue(region.Contains(new Point(.1, .1)));
        Assert.IsFalse(region.Contains(new Point(.5, .5)));
    }
    [TestMethod]
    public void PolygonInputUsesNonzeroWindingForRepeatedContours()
    {
        var region = new WindowInputRegion(new WindowShapePolygon(
            new Point(.1, .1), new Point(.9, .1), new Point(.9, .9), new Point(.1, .9),
            new Point(.1, .1), new Point(.9, .1), new Point(.9, .9), new Point(.1, .9)));
        Assert.IsTrue(region.Contains(new Point(.5, .5)));
        Assert.IsTrue(region.GetRectangles(100, 100).Any(r => r.X <= 50 && r.Right > 50 && r.Y <= 50 && r.Bottom > 50));
    }
    [TestMethod]
    public void InvalidGeometryAndDimensionsAreRejected()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new WindowInputRegion(null!));
        Assert.ThrowsExactly<ArgumentException>(() => new WindowInputRegion(new WindowShapePrimitive[] { null! }));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WindowInputRegion().GetRectangles(0, 50));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WindowInputRegion().GetRectangles(100, 65537));
    }
}
