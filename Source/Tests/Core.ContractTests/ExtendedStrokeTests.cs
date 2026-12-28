using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class ExtendedStrokeTests
{
    [TestMethod]
    public void DashCapsAndHitGeometryAgree()
    {
        var path = new DrawingPathBuilder().MoveTo(10, 20).LineTo(80, 20).Build();
        foreach (var cap in new[] { DrawingLineCap.Flat, DrawingLineCap.Round, DrawingLineCap.Square })
        {
            var style = new DrawingStrokeStyle(10, cap, dashPattern: new[] { 10d, 20d });
            var mask = path.StrokeToFillPath(style, .01);
            var normalized = path.StrokeToPath(style, .01);
            var snapshot = path.CreateGeometrySnapshot(.01);
            foreach (var p in new[] { new Point(23, 20), new Point(24, 24), new Point(30, 20), new Point(7, 20) })
            {
                Assert.AreEqual(mask.FillContains(p), path.StrokeContains(p, style, .01));
                Assert.AreEqual(mask.FillContains(p), snapshot.StrokeContains(p, style));
                Assert.AreEqual(mask.FillContains(p), normalized.FillContains(p));
            }
            Assert.AreEqual(cap != DrawingLineCap.Flat, mask.FillContains(new Point(23, 20)));
            Assert.AreEqual(cap == DrawingLineCap.Square, mask.FillContains(new Point(24, 24)));
            Assert.IsFalse(mask.FillContains(new Point(30, 20)));
        }
    }

    [TestMethod]
    public void MiterLimitUsesHalfWidthAndFallsBackToBevel()
    {
        var path = new DrawingPathBuilder().MoveTo(0, 20).LineTo(20, 20).LineTo(20, 40).Build();
        var tip = new Point(24, 16);
        foreach (var limit in new[] { 1d, 1.4, 2, 4 })
        {
            var style = new DrawingStrokeStyle(10, join: DrawingLineJoin.Miter, miterLimit: limit);
            var expected = limit >= Math.Sqrt(2);
            Assert.AreEqual(expected, path.StrokeToFillPath(style).FillContains(tip));
            Assert.AreEqual(expected, path.StrokeContains(tip, style));
            Assert.AreEqual(expected, path.CreateGeometrySnapshot().StrokeContains(tip, style));
            Assert.AreEqual(expected, path.StrokeToPath(style).FillContains(tip));
        }
    }

    [TestMethod]
    public void ClosedContinuousDashHasJoinAndNoEndpointExtensions()
    {
        var path = new DrawingPathBuilder().AddRectangle(new Rect(10, 10, 20, 20)).Build();
        foreach (var cap in new[] { DrawingLineCap.Flat, DrawingLineCap.Round, DrawingLineCap.Square })
        {
            var style = new DrawingStrokeStyle(4, cap, DrawingLineJoin.Miter, new[] { 100d, 10d });
            var mask = path.StrokeToFillPath(style);
            Assert.IsTrue(mask.FillContains(new Point(8.5, 8.5)));
            Assert.IsFalse(mask.FillContains(new Point(20, 20)));
            Assert.IsFalse(mask.FillContains(new Point(7, 10)));
        }
    }

    [TestMethod]
    public void MiterLimitIsValidatedBeforeGeometryCreation()
    {
        foreach (var value in new[] { 0d, .5, double.NaN, double.PositiveInfinity })
            Assert.AreEqual("miterLimit", Assert.ThrowsExactly<ArgumentOutOfRangeException>(
                () => new DrawingStrokeStyle(miterLimit: value)).ParamName);
        Assert.AreEqual(4d, new DrawingStrokeStyle().MiterLimit);
    }
}
