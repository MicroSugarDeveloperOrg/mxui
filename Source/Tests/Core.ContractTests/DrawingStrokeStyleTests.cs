using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingStrokeStyleTests
{
    [TestMethod]
    public void DashesAreCopiedOddPatternsRepeatedAndPhaseNormalized()
    {
        var input = new[] { 2d, 3d, 4d };
        var style = new DrawingStrokeStyle(dashPattern: input, dashOffset: -2);
        input[0] = 100;
        CollectionAssert.AreEqual(new[] { 2d, 3d, 4d, 2d, 3d, 4d }, style.CopyDashPattern());
        Assert.AreEqual(16d, style.DashOffset);
        var copy = style.CopyDashPattern(); copy[0] = 200;
        Assert.AreEqual(2d, style.DashPattern[0]);
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<double>)style.DashPattern).Clear());
        Assert.AreEqual(0d, new DrawingStrokeStyle(dashOffset: 12).DashOffset);
    }
    [TestMethod]
    public void InvalidDashesAreRejectedAndAllCapsAreSupported()
    {
        foreach (var value in new[] { 0d, -1d, double.NaN, double.PositiveInfinity })
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingStrokeStyle(dashPattern: new[] { value, 2d }));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingStrokeStyle(dashPattern: new[] { double.MaxValue }));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingStrokeStyle(dashOffset: double.NaN));
        foreach (var cap in new[] { DrawingLineCap.Round, DrawingLineCap.Square })
            Assert.AreEqual(cap, new DrawingStrokeStyle(cap: cap, dashPattern: new[] { 2d, 2d }).Cap);
    }
    [TestMethod]
    public void DefaultsPreserveLegacyStroke()
    {
        var style = new DrawingStrokeStyle();
        Assert.AreEqual(1d, style.Width);
        Assert.AreEqual(DrawingLineCap.Flat, style.Cap);
        Assert.AreEqual(DrawingLineJoin.Round, style.Join);
    }
    [TestMethod]
    public void InvalidValuesAreRejected()
    {
        foreach (var width in new[] { 0d, -1d, double.NaN, double.PositiveInfinity })
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingStrokeStyle(width));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingStrokeStyle(cap: (DrawingLineCap)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingStrokeStyle(join: (DrawingLineJoin)99));
    }
    [TestMethod]
    public void ValuesAreRetained()
    {
        var style = new DrawingStrokeStyle(3.5, DrawingLineCap.Square, DrawingLineJoin.Bevel);
        Assert.AreEqual(3.5, style.Width);
        Assert.AreEqual(DrawingLineCap.Square, style.Cap);
        Assert.AreEqual(DrawingLineJoin.Bevel, style.Join);
    }
}
