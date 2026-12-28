using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class RadialGradientSamplerTests
{
    private static RadialGradientBrush Brush(Point? origin = null) => new(new Point(.5, .5), .5, .5,
        origin ?? new Point(.25, .5), new GradientStop(0, Colors.Red), new GradientStop(1, Colors.Blue));

    [TestMethod]
    public void FocalPositionUsesRayToEllipseRatherThanShiftedCircle()
    {
        var brush = Brush(); var size = new Size(200, 100);
        Assert.AreEqual(Colors.Red, RadialGradientSampler.Sample(brush, size, new Point(50, 50)));
        var left = RadialGradientSampler.Sample(brush, size, new Point(25, 50));
        var right = RadialGradientSampler.Sample(brush, size, new Point(125, 50));
        Assert.AreEqual(left, right);
        Assert.AreEqual((byte)128, left.R); Assert.AreEqual((byte)128, left.B);
        Assert.AreEqual(Colors.Blue, RadialGradientSampler.Sample(brush, size, new Point(200, 50)));
        Assert.AreEqual(Colors.Blue, RadialGradientSampler.Sample(brush, size, new Point(double.MaxValue, 50)));
    }

    [TestMethod]
    public void FocusOutsideOrOnEllipseIsRejected()
    {
        foreach (var origin in new[] { new Point(0, .5), new Point(1.1, .5) })
            Assert.ThrowsExactly<NotSupportedException>(() => RadialGradientSampler.Sample(Brush(origin), new Size(200, 100), Point.Zero));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RadialGradientSampler.Sample(Brush(), Size.Zero, Point.Zero));
    }

    [TestMethod]
    public void RasterUsesPhysicalPixelCentersAndBoundsBudget()
    {
        var image = RadialGradientSampler.Rasterize(Brush(), new Size(10, 10), 2, 3);
        Assert.AreEqual(20, image.PixelWidth); Assert.AreEqual(30, image.PixelHeight);
        Assert.IsTrue(image.IsTransient);
        var c = RadialGradientSampler.Sample(Brush(), new Size(10, 10), new Point(.25, 1d / 6));
        var pixels = image.CopyRgba32Pixels();
        CollectionAssert.AreEqual(new byte[] { c.R, c.G, c.B, c.A }, pixels.Take(4).ToArray());
        Assert.ThrowsExactly<InvalidOperationException>(() => RadialGradientSampler.Rasterize(Brush(), new Size(4096, 4096), 1, 1));
    }
}
