using MicroSugar.Mxui.Apple;
using MicroSugar.Mxui.Media;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.macOS.ContractTests;

[TestClass]
public sealed class AppleLinearGradientAxisTests
{
    [TestMethod]
    [DataRow(0.72, 0.72, 272, 48)]
    [DataRow(0.28, 0.28, 272, 48)]
    [DataRow(0.72, 0.28, 48, 48)]
    [DataRow(0.72, 0.28, 0, 48)]
    [DataRow(0.72, 0.28, 272, 0)]
    [DataRow(0.28, 0.72, 272, 48)]
    public void AxisAlignedSquareAndDegenerateGeometryKeepTheEndpoint(double x, double y, int width, int height)
    {
        var end = new Point(x, y);
        Assert.AreEqual(end, AppleLinearGradientAxis.ProjectEnd(new Point(0.28, 0.72), end, new Size(width, height)));
    }

    [TestMethod]
    [DataRow(272, 48)]
    [DataRow(544, 48)]
    [DataRow(48, 272)]
    public void ProjectedAxisKeepsPixelSpaceGradientValuesThroughoutTheBox(int width, int height)
    {
        var start = new Point(0.28, 0.72);
        var end = new Point(0.72, 0.28);
        var projected = AppleLinearGradientAxis.ProjectEnd(start, end, new Size(width, height));
        foreach (var x in new[] { 0d, 60d / 272, 0.5, 212d / 272, 1d })
        foreach (var y in new[] { 0d, 10d / 48, 38d / 48, 1d })
        {
            var p = new Point(x, y);
            Assert.AreEqual(Parameter(p, start, end, width, height), Parameter(p, start, projected, 1, 1), 1e-12);
        }
    }

    [TestMethod]
    public void RepeatKeepsTheSamePhaseAfterExtendingAndProjecting()
    {
        var brush = new LinearGradientBrush(new Point(0.28, 0.72), new Point(0.55, 0.39),
            new GradientStop(0, Color.FromRgb(0, 0, 0)), new GradientStop(1, Color.FromRgb(255, 255, 255)))
            { SpreadMethod = GradientSpreadMethod.Repeat };
        var expanded = GradientSpread.NormalizeForAnySize(brush);
        var projected = AppleLinearGradientAxis.ProjectEnd(expanded.StartPoint, expanded.EndPoint, new Size(272, 48));
        foreach (var p in new[] { new Point(0.13, 0.23), new Point(0.83, 0.77) })
        {
            var t = Parameter(p, expanded.StartPoint, projected, 1, 1);
            var before = expanded.GradientStops.Last(stop => stop.Offset < t);
            var after = expanded.GradientStops.First(stop => stop.Offset > t);
            var phase = (t - before.Offset) / (after.Offset - before.Offset);
            Assert.AreEqual(GradientSpread.Map(Parameter(p, brush.StartPoint, brush.EndPoint, 272, 48),
                GradientSpreadMethod.Repeat), phase, 1e-12);
        }
    }

    private static double Parameter(Point p, Point start, Point end, double width, double height)
    {
        var dx = (end.X - start.X) * width;
        var dy = (end.Y - start.Y) * height;
        return ((p.X - start.X) * width * dx + (p.Y - start.Y) * height * dy) / (dx * dx + dy * dy);
    }
}
