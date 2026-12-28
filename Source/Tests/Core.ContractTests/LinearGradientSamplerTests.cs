using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class LinearGradientSamplerTests
{
    [TestMethod]
    public void SamplesInterpolatedChannelsAndClampsEndpoints()
    {
        var gradient = new LinearGradientBrush(
            new GradientStop(0, new Color(0, 0, 0, 0)),
            new GradientStop(1, new Color(255, 200, 100, 0)));
        Assert.AreEqual(new Color(128, 100, 50, 0), LinearGradientSampler.Sample(gradient, 0.5));
        Assert.AreEqual(new Color(0, 0, 0, 0), LinearGradientSampler.Sample(gradient, -1));
        Assert.AreEqual(new Color(255, 200, 100, 0), LinearGradientSampler.Sample(gradient, 2));
    }

    [TestMethod]
    public void ExactDuplicateOffsetUsesRightHandHardStop()
    {
        var gradient = new LinearGradientBrush(
            new GradientStop(0, Colors.Red),
            new GradientStop(0.5, Colors.Green),
            new GradientStop(0.5, Colors.Blue),
            new GradientStop(1, Colors.White));
        Assert.AreEqual(Colors.Blue, LinearGradientSampler.Sample(gradient, 0.5));
        var beforeEdge = LinearGradientSampler.Sample(gradient, 0.499999);
        Assert.IsTrue(beforeEdge.G > beforeEdge.R && beforeEdge.G > beforeEdge.B);
    }

    [TestMethod]
    public void NaNAndUncoveredAxisEndsUseNearestStop()
    {
        var gradient = new LinearGradientBrush(
            new GradientStop(0.25, Colors.Red),
            new GradientStop(0.75, Colors.Blue));
        Assert.AreEqual(Colors.Red, LinearGradientSampler.Sample(gradient, double.NaN));
        Assert.AreEqual(Colors.Red, LinearGradientSampler.Sample(gradient, 0));
        Assert.AreEqual(Colors.Blue, LinearGradientSampler.Sample(gradient, 1));
    }

    [TestMethod]
    public void AxisUsesExplicitBoundsAndAllowsRelativeEndpointsOutsideUnitBox()
    {
        var gradient = new LinearGradientBrush(
            new Point(-0.25, 0.5), new Point(1.5, -0.5),
            new GradientStop(0, Colors.Red), new GradientStop(1, Colors.Blue));
        var axis = LinearGradientAxis.Resolve(new Rect(10, 20, 80, 40), gradient);
        Assert.AreEqual(new Point(-10, 40), axis.Start);
        Assert.AreEqual(new Point(130, 0), axis.End);
    }

    [TestMethod]
    public void AxisRejectsNonFiniteCoordinatesAndNegativeDimensions()
    {
        var gradient = new LinearGradientBrush(
            new Point(0, 0), new Point(1, 1),
            new GradientStop(0, Colors.Red), new GradientStop(1, Colors.Blue));

        var invalidBounds = new[]
        {
            new Rect(double.NaN, 0, 10, 10),
            new Rect(0, double.PositiveInfinity, 10, 10),
            new Rect(0, 0, -1, 10),
            new Rect(0, 0, 10, -1)
        };
        foreach (var bounds in invalidBounds)
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(
                () => LinearGradientAxis.Resolve(bounds, gradient));
    }

    [TestMethod]
    public void BrushRejectsZeroLengthAndNonFiniteAxesAtConstruction()
    {
        var stops = new[] { new GradientStop(0, Colors.Red), new GradientStop(1, Colors.Blue) };

        Assert.ThrowsExactly<ArgumentException>(
            () => new LinearGradientBrush(new Point(0.5, 0.5), new Point(0.5, 0.5), stops));
        Assert.ThrowsExactly<ArgumentException>(
            () => new LinearGradientBrush(new Point(double.NaN, 0), new Point(1, 0), stops));
        Assert.ThrowsExactly<ArgumentException>(
            () => new LinearGradientBrush(new Point(0, 0), new Point(1, double.PositiveInfinity), stops));
    }
}
