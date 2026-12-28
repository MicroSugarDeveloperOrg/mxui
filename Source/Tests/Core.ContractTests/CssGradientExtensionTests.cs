using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class CssGradientExtensionTests
{
    private static DrawingBorder Create(string value, double width = 200, double height = 100)
    {
        var assembly = CssPaintAndIndexedBindingContractTests.Compile("<DrawingBorder xmlns=\"urn:mxui:drawing\" Background=\"" + value + "\"/>");
        var border = (DrawingBorder)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
        border.Arrange(new Rect(0, 0, width, height)); return border;
    }
    private static Color At(DrawingBorder border, double x, double y) => border.Background switch
    { DrawingSampledGradientBrush gradient => gradient.Sample(new(x, y)), SolidColorBrush solid => solid.Color, _ => throw new AssertFailedException("Expected compiled advanced gradient.") };
    private static void Near(Color expected, Color actual)
        => Assert.IsTrue(Math.Abs(expected.R - actual.R) <= 1 && Math.Abs(expected.G - actual.G) <= 1 && Math.Abs(expected.B - actual.B) <= 1 && expected.A == actual.A, $"Expected {expected}, actual {actual}");

    [TestMethod]
    public void RepeatingGradientsPreservePhaseNegativeStopsAndZeroPeriodAverage()
    {
        using var linear = Create("repeating-linear-gradient(to right, red 10px, blue 20px)");
        Assert.AreEqual(Colors.Red, At(linear, 0, 0)); Near(Color.FromRgb(128, 0, 128), At(linear, 5, 0)); Near(At(linear, 5, 0), At(linear, 195, 0));
        using var radial = Create("repeating-radial-gradient(circle 20px at 0 0, red -10px, blue 10px)");
        Assert.AreEqual(Color.FromRgb(128, 0, 128), At(radial, 0, 0)); Assert.AreEqual(At(radial, 5, 0), At(radial, 25, 0));
        using var flat = Create("repeating-linear-gradient(red 0px, white 0px, blue 0px)");
        Assert.AreEqual(Color.FromRgb(191, 128, 191), At(flat, 10, 10));
    }
    [TestMethod]
    public void ConicAnglesAreClockwiseFromTopAndSupportEdgeOffsets()
    {
        using var conic = Create("conic-gradient(from 90deg at right 20px bottom 10px, red 0deg 180deg, blue 180deg 360deg)");
        Assert.AreEqual(Colors.Red, At(conic, 190, 90)); Assert.AreEqual(Colors.Red, At(conic, 180, 95));
        Assert.AreEqual(Colors.Blue, At(conic, 170, 90)); Assert.AreEqual(Colors.Blue, At(conic, 180, 80));
        using var repeated = Create("repeating-conic-gradient(red 0turn .125turn, blue .125turn .25turn)");
        Assert.AreEqual(Colors.Red, At(repeated, 110, 10)); Assert.AreEqual(Colors.Red, At(repeated, 140, 60));
    }
    [TestMethod]
    public void TransitionHintsAndExplicitSpacesChangeTheActualColor()
    {
        using var hint = Create("linear-gradient(to right, red 0%, 25%, blue 100%)");
        Assert.AreEqual(Color.FromRgb(128, 0, 128), At(hint, 50, 0));
        using var automatic = Create("linear-gradient(to right in srgb, red, 70%, green, blue)");
        Near(Color.FromRgb(128, 64, 0), At(automatic, 140, 0));
        using var linear = Create("linear-gradient(to right in srgb-linear, red, blue)");
        Assert.AreEqual(Color.FromRgb(188, 0, 188), At(linear, 100, 0));
        using var ok = Create("radial-gradient(in oklab circle 100px at center, red, blue)");
        Assert.AreEqual(Color.Mix(Colors.Red, Colors.Blue, .5, .5, ColorInterpolationSpace.Oklab), At(ok, 150, 50));
    }
    [TestMethod]
    public void AdvancedPaintKeepsOldBrushImmutableAndRefreshesCurrentColor()
    {
        using var target = new DrawingBorder { Foreground = Brushes.Red };
        BindableValueSubscription.ApplyLocal(target, DrawingElement.BackgroundProperty, DrawingCssPaint.Conic(0, new(.5, true), new(.5, true), new(DrawingCurrentColor.Instance), new(Colors.White)));
        target.Arrange(new Rect(0, 0, 200, 100)); var first = (DrawingSampledGradientBrush)target.Background!;
        var before = first.Sample(new(150, 50)); target.Foreground = Brushes.Blue;
        Assert.AreNotSame(first, target.Background); Assert.AreEqual(before, first.Sample(new(150, 50))); Assert.AreNotEqual(before, At(target, 150, 50));
    }
    [TestMethod]
    [DataRow("conic-gradient(red 2px, blue)")]
    [DataRow("linear-gradient(red, 20%, 50%, blue)")]
    [DataRow("linear-gradient(20%, red, blue)")]
    [DataRow("radial-gradient(at right 2px left 3px, red, blue)")]
    [DataRow("conic-gradient(from 1, red, blue)")]
    public void InvalidExtendedSyntaxFailsAtBuildTime(string value)
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("DrawingBorder { background: " + value + "; }", extension: ".mxcss");
        Assert.AreNotEqual(0, result.Code); StringAssert.Contains(result.Errors, "MXUI1003");
    }
}
