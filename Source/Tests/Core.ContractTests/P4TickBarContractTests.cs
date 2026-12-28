using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4 structural parts: standard TickBar.</summary>
[TestClass]
public class P4TickBarContractTests
{
    [TestMethod]
    public void TickValuesIncludeTheEndsAndExplicitTicks()
    {
        using var bar = new DrawingTickBar { Minimum = 0, Maximum = 100, TickFrequency = 25 };
        CollectionAssert.AreEqual(new[] { 0d, 25, 50, 75, 100 }, bar.TickValues().ToArray());
        bar.Ticks = new DoubleCollection { 10, 90, 150 };
        CollectionAssert.AreEqual(new[] { 0d, 10, 90, 100 }, bar.TickValues().ToArray(), "Explicit ticks replace the grid; out-of-range ones are ignored.");
        bar.Maximum = 0;
        Assert.AreEqual(0, bar.TickValues().Count);
    }

    [TestMethod]
    public void TicksAreDrawnInsideTheReservedSpace()
    {
        using var scene = new DrawingScene();
        using var bar = new DrawingTickBar { Placement = TickBarPlacement.Top, Minimum = 0, Maximum = 100, TickFrequency = 25, Fill = new SolidColorBrush(Colors.Red), ReservedSpace = new Rect(0, 0, 10, 10) };
        scene.Children.Add(bar); scene.Arrange(new Rect(0, 0, 210, 10)); bar.Arrange(new Rect(0, 0, 210, 10)); scene.OnLoaded();
        var pixels = TestSnapshots.Capture(210, 10, ctx => bar.Draw(ctx)).CopyRgba32Pixels();
        bool Red(int x) { var i = (5 * 210 + x) * 4; return pixels[i] > 150 && pixels[i + 3] > 100; }
        foreach (var x in new[] { 5, 55, 105, 155, 204 }) Assert.IsTrue(Red(x), $"tick at {x}");
        foreach (var x in new[] { 30, 80, 130, 180 }) Assert.IsFalse(Red(x), $"no tick at {x}");
    }

    [TestMethod]
    public void TickBarCompilesFromXaml()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingTickBar xmlns="urn:mxui:drawing" Placement="Bottom" Minimum="0" Maximum="10" TickFrequency="2" Fill="#888888" ReservedSpace="0,0,14,14" Height="4" />
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
    }
}
