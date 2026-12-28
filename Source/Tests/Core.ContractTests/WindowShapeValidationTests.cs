using MicroSugar.Mxui;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class WindowShapeValidationTests
{
    [TestMethod]
    public void RejectsNullAndUnsupportedPrimitives()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new WindowShape((WindowShapePrimitive)null!));
        Assert.ThrowsExactly<ArgumentException>(() => new WindowShape(new UnsupportedShape()));
    }
    private sealed class UnsupportedShape : WindowShapePrimitive { }
    [TestMethod]
    public void GeometryRejectsNonFiniteAndEmptyValues()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WindowShapeRectangle(new Rect(0, 0, 0, 1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WindowShapeRectangle(new Rect(double.NaN, 0, 1, 1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WindowShapeEllipse(new Point(.5, .5), 0, .5));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WindowShapeEllipse(new Point(double.PositiveInfinity, .5), .5, .5));
        Assert.ThrowsExactly<ArgumentException>(() => new WindowShapePolygon(new Point(0, 0), new Point(double.NaN, 1), new Point(1, 0)));
    }
    [TestMethod]
    public void PublishedCollectionsAreImmutableSnapshots()
    {
        var points = new[] { new Point(0, 0), new Point(1, 0), new Point(1, 1) };
        var polygon = new WindowShapePolygon(points); points[0] = new Point(9, 9);
        Assert.AreEqual(new Point(0, 0), polygon.Points[0]);
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<Point>)polygon.Points)[0] = new Point(9, 9));
        var primitives = new WindowShapePrimitive[] { polygon };
        var shape = new WindowShape(primitives); primitives[0] = new WindowShapeRectangle(new Rect(0, 0, 1, 1));
        Assert.AreSame(polygon, shape.Primitives[0]);
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<WindowShapePrimitive>)shape.Primitives)[0] = primitives[0]);
    }
    [TestMethod]
    public void ReverseWindingIsNormalizedAndConcavePolygonsRemainSupported()
    {
        var polygon = new WindowShapePolygon(new Point(0, 0), new Point(0, 1), new Point(.5, .6), new Point(1, 1), new Point(1, 0));
        var area = polygon.Points.Select((p, i) => { var next = polygon.Points[(i + 1) % polygon.Points.Count]; return p.X * next.Y - next.X * p.Y; }).Sum();
        Assert.IsTrue(area > 0);
    }
}
