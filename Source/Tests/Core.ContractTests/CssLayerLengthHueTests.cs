using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class CssLayerLengthHueTests
{
    private static DrawingBorder Border(string attributes)
    {
        var assembly = CssPaintAndIndexedBindingContractTests.Compile("<DrawingBorder xmlns=\"urn:mxui:drawing\" " + attributes + "/>");
        return (DrawingBorder)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
    }
    [TestMethod]
    public void LayersPreserveOrderContextualColorsAndOldBrushSnapshots()
    {
        using var border = Border("Background=\"linear-gradient(to right, currentColor, transparent), none, blue\"");
        border.Foreground = Brushes.Red; border.Arrange(new(0, 0, 200, 100));
        var first = (DrawingLayeredBrush)border.Background!;
        Assert.AreEqual(3, first.Layers.Count);
        Assert.AreEqual(Colors.Red, ((LinearGradientBrush)first.Layers[0]).GradientStops[0].Color);
        Assert.AreEqual(Colors.Transparent, ((SolidColorBrush)first.Layers[1]).Color);
        Assert.AreEqual(Colors.Blue, ((SolidColorBrush)first.Layers[2]).Color);
        border.Foreground = Brushes.Green;
        Assert.AreEqual(Colors.Green, ((LinearGradientBrush)((DrawingLayeredBrush)border.Background!).Layers[0]).GradientStops[0].Color);
        Assert.AreEqual(Colors.Red, ((LinearGradientBrush)first.Layers[0]).GradientStops[0].Color);
    }
    [TestMethod]
    public void ScalarEmRemFollowFontsReparentingAndLocalPriority()
    {
        using var border = new DrawingBorder();
        var assembly = CssPaintAndIndexedBindingContractTests.Compile("DrawingBorder { width: calc(2em + 1rem + 4px); }", extension: ".mxcss");
        var sheet = (DrawingStyleSheet)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
        using var style = sheet.Attach(border);
        var root = new DrawingBorder { FontSize = 20, Child = border };
        Assert.AreEqual(64d, border.Width);
        border.FontSize = 10; Assert.AreEqual(44d, border.Width);
        root.FontSize = 30; Assert.AreEqual(54d, border.Width);
        root.Child = null;
        var other = new DrawingBorder { FontSize = 40, Child = border };
        Assert.AreEqual(64d, border.Width);
        border.Width = 100; other.FontSize = 50; Assert.AreEqual(100d, border.Width);
    }
    [TestMethod]
    public void RemLengthsOnOneRootFollowItAndReleaseRemovedConsumers()
    {
        var assembly = CssPaintAndIndexedBindingContractTests.Compile("DrawingBorder { width: calc(1rem + 4px); }", extension: ".mxcss");
        var sheet = (DrawingStyleSheet)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
        var root = new DrawingStack { FontSize = 20 };
        var borders = new DrawingBorder[300]; var leases = new IDisposable[borders.Length];
        for (var i = 0; i < borders.Length; i++) { borders[i] = new DrawingBorder(); leases[i] = sheet.Attach(borders[i]); root.Children.Add(borders[i]); }
        Assert.IsTrue(borders.All(border => border.Width == 24d));
        root.FontSize = 30; Assert.IsTrue(borders.All(border => border.Width == 34d));
        // A removed length leaves the root: it follows its own (initial) font size and no longer the old root.
        for (var i = 0; i < 150; i++) root.Children.Remove(borders[i]);
        root.FontSize = 10;
        Assert.IsTrue(borders.Take(150).All(border => border.Width == 18d));
        Assert.IsTrue(borders.Skip(150).All(border => border.Width == 14d));
        var released = AttachThenRemove(sheet, root);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Assert.IsFalse(released.IsAlive, "A live root must not keep a removed rem consumer alive.");
        root.FontSize = 12; Assert.IsTrue(borders.Skip(150).All(border => border.Width == 16d));
        foreach (var lease in leases) lease.Dispose();
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference AttachThenRemove(DrawingStyleSheet sheet, DrawingStack root)
    {
        var border = new DrawingBorder(); _ = sheet.Attach(border); root.Children.Add(border);
        Assert.AreEqual(root.FontSize + 4, border.Width);
        root.Children.Remove(border);
        return new WeakReference(border);
    }
    [TestMethod]
    public void FontSizeEmUsesParentAndRootRemUsesInitialFontWithoutFeedback()
    {
        using var border = Border("FontSize=\"calc(1.5em + 2px)\"");
        var root = new DrawingBorder { FontSize = 20, Child = border };
        Assert.AreEqual(32d, border.FontSize);
        root.FontSize = 30; Assert.AreEqual(47d, border.FontSize);
        using var remRoot = Border("FontSize=\"2rem\"");
        Assert.AreEqual(28d, remRoot.FontSize);
    }
    [TestMethod]
    public void InvalidComputedScalarWithdrawsItsContributionAndCanRecover()
    {
        using var border = new DrawingBorder();
        var parent = new DrawingBorder { FontSize = 20, Child = border };
        var assembly = CssPaintAndIndexedBindingContractTests.Compile("DrawingBorder { font-size: calc(2em - 35px); }", extension: ".mxcss");
        var sheet = (DrawingStyleSheet)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
        using var style = sheet.Attach(border);
        Assert.AreEqual(5d, border.FontSize);
        parent.FontSize = 10; Assert.AreEqual(10d, border.FontSize);
        parent.FontSize = 30; Assert.AreEqual(25d, border.FontSize);
    }
    [TestMethod]
    public void GradientCalcResolvesPercentPixelAndFontLengthsAfterResize()
    {
        using var border = Border("FontSize=\"10\" Background=\"linear-gradient(to right, red calc(50% - 2em), blue calc(50% + 10px))\"");
        border.Arrange(new(0, 0, 200, 100));
        var brush = (LinearGradientBrush)border.Background!;
        Assert.AreEqual(.4, brush.GradientStops[1].Offset, 1e-8);
        Assert.AreEqual(.55, brush.GradientStops[2].Offset, 1e-8);
        border.FontSize = 20;
        Assert.AreEqual(.3, ((LinearGradientBrush)border.Background!).GradientStops[1].Offset, 1e-8);
        border.Arrange(new(0, 0, 400, 100));
        Assert.AreEqual(.4, ((LinearGradientBrush)border.Background!).GradientStops[1].Offset, 1e-8);
    }
    [TestMethod]
    public void CalcEdgeOffsetsRetainEveryCoefficient()
    {
        using var border = Border("FontSize=\"10\" Background=\"conic-gradient(at right calc(10% + 1em) bottom 1em, red 0deg 180deg, blue 180deg)\"");
        border.Arrange(new(0, 0, 200, 100));
        var brush = (DrawingSampledGradientBrush)border.Background!;
        Assert.AreEqual(Colors.Red, brush.Sample(new(180, 90)));
        Assert.AreEqual(Colors.Blue, brush.Sample(new(160, 90)));
    }
    [TestMethod]
    public void RadialCalcMayHaveNegativeCoefficientsAndClampsItsResolvedRadius()
    {
        using var border = Border("Background=\"radial-gradient(ellipse calc(100px - 10%) 20px, red, blue)\"");
        border.Arrange(new(0, 0, 200, 100));
        Assert.AreEqual(.4, ((RadialGradientBrush)border.Background!).RadiusX, 1e-8);
        using var zero = Border("Background=\"radial-gradient(circle calc(1em - 100px), red, blue)\"");
        zero.Arrange(new(0, 0, 200, 100));
        Assert.AreEqual(Colors.Blue, ((SolidColorBrush)zero.Background!).Color);
    }
    [TestMethod]
    public void RemovedRelativeLengthConsumerIsCollectableWithoutDisposal()
    {
        var root = new DrawingBorder { FontSize = 20 };
        var weak = Retire(root);
        for (var i = 0; i < 3 && weak.IsAlive; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(weak.IsAlive); root.FontSize = 30; GC.KeepAlive(root);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference Retire(DrawingBorder root)
    {
        var child = new DrawingBorder(); root.Child = child;
        BindableValueSubscription.ApplyLocal(child, DrawingElement.WidthProperty, new DrawingCssLengthValue(new(0, true, 0, 0, 2)));
        root.Child = null;
        return new(child);
    }
    [TestMethod]
    public void HueDirectionsAndPowerlessComponentsUseCssInterpolation()
    {
        Assert.AreEqual(Colors.Magenta, Color.ParseCss("color-mix(in hsl, red, blue)"));
        Assert.AreEqual(Colors.Lime, Color.ParseCss("color-mix(in hsl longer hue, red, blue)"));
        Assert.AreEqual(Colors.Lime, Color.ParseCss("color-mix(in hsl increasing hue, red, blue)"));
        Assert.AreEqual(Colors.Magenta, Color.ParseCss("color-mix(in hsl decreasing hue, red, blue)"));
        Assert.AreEqual(Colors.Magenta, Color.ParseCss("color-mix(in hwb shorter hue, red, blue)"));
        var grayBlue = Color.ParseCss("color-mix(in hsl, gray, blue)");
        Assert.AreEqual(grayBlue.R, grayBlue.G); Assert.IsGreaterThan(grayBlue.R, grayBlue.B);
        var transparent = Color.ParseCss("color-mix(in hsl, rgb(255 0 0 / .25), blue)");
        Assert.AreEqual(159, transparent.A); Assert.AreEqual(Colors.Magenta.R, transparent.R);
        Assert.AreEqual(Colors.Magenta.B, transparent.B);
    }
    [TestMethod]
    public void CompiledGradientAndDynamicMixUseTheSameHueMethod()
    {
        using var border = Border("Background=\"linear-gradient(to right in hsl longer hue, red, blue)\"");
        border.Arrange(new(0, 0, 200, 100));
        Assert.AreEqual(Colors.Lime, ((DrawingSampledGradientBrush)border.Background!).Sample(new(100, 0)));
        using var mix = Border("Background=\"color-mix(in hsl longer hue, currentColor, blue)\"");
        mix.Foreground = Brushes.Red;
        Assert.AreEqual(Colors.Lime, ((SolidColorBrush)mix.Background!).Color);
    }
    [TestMethod]
    [DataRow(ColorInterpolationSpace.Lab, "lab")]
    [DataRow(ColorInterpolationSpace.Lch, "lch")]
    [DataRow(ColorInterpolationSpace.Oklch, "oklch")]
    [DataRow(ColorInterpolationSpace.Hsl, "hsl")]
    [DataRow(ColorInterpolationSpace.Hwb, "hwb")]
    [DataRow(ColorInterpolationSpace.XyzD50, "xyz-d50")]
    [DataRow(ColorInterpolationSpace.XyzD65, "xyz-d65")]
    public void SharedAbsoluteAndPublicMixAgree(ColorInterpolationSpace space, string name)
    {
        Assert.AreEqual(Color.ParseCss($"color-mix(in {name}, red, blue)"), Color.Mix(Colors.Red, Colors.Blue, null, null, space));
        var endpoint = Color.Mix(Colors.Red, Colors.Blue, 1, 0, space);
        Assert.IsTrue(endpoint.R > 253 && endpoint.G < 2 && endpoint.B < 2, endpoint.ToString());
    }
    [TestMethod]
    [DataRow("red, linear-gradient(red, blue)")]
    [DataRow("linear-gradient(red calc(2px * 3px), blue)")]
    [DataRow("linear-gradient(red calc(1em + 2), blue)")]
    [DataRow("linear-gradient(red calc(1em / 0), blue)")]
    [DataRow("linear-gradient(red calc(1em+2px), blue)")]
    [DataRow("linear-gradient(in srgb longer hue, red, blue)")]
    [DataRow("radial-gradient(circle -1em, red, blue)")]
    [DataRow("radial-gradient(ellipse 2em -1rem, red, blue)")]
    public void UnsupportedOrDimensionallyInvalidPaintFailsAtBuildTime(string value)
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("DrawingBorder { background: " + value + "; }", extension: ".mxcss");
        Assert.AreNotEqual(0, result.Code, result.Generated);
    }
}
