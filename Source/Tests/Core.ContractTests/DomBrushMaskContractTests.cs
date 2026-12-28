using System.Diagnostics;
using System.Globalization;
using System.Xml.Linq;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DomBrushMaskContractTests
{
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";
    private static XElement Parse(string image)
    {
        const string prefix = "url(\"data:image/svg+xml,";
        StringAssert.StartsWith(image, prefix);
        return XElement.Parse(Uri.UnescapeDataString(image.Substring(prefix.Length, image.Length - prefix.Length - 2)));
    }
    private static XElement Image(Brush brush, Rect bounds)
    { Assert.IsTrue(DomBrushMaskPaint.TryCreate(brush, bounds, out var image)); return Parse(image); }

    [TestMethod]
    public void SolidMasksUseAlphaNotLuminanceAndFoldBrushOpacity()
    {
        var bounds = new Rect(0, 0, 100, 80);
        var black = Image(new SolidColorBrush(Colors.Black) { Opacity = .5 }, bounds);
        var white = Image(new SolidColorBrush(Colors.White) { Opacity = .5 }, bounds);
        Assert.AreEqual(black.ToString(), white.ToString());
        var rect = black.Element(Svg + "rect")!;
        Assert.AreEqual("white", (string?)rect.Attribute("fill"));
        Assert.AreEqual(128d / 255d, (double)rect.Attribute("fill-opacity")!);
    }

    [TestMethod]
    public void LinearMasksKeepEndpointsHardStopsAndAffineTransform()
    {
        var bounds = new Rect(10, 20, 200, 100);
        var brush = new LinearGradientBrush(new Point(.2, .4), new Point(.6, .8),
            new GradientStop(0, Colors.Black), new GradientStop(.5, Colors.Black),
            new GradientStop(.5, Colors.Transparent), new GradientStop(1, Colors.Transparent))
        { Transform = DrawingTransform.Rotation(Math.PI / 2), TransformOrigin = RelativePoint.Center };
        var gradient = Image(brush, bounds).Element(Svg + "defs")!.Element(Svg + "linearGradient")!;
        Assert.AreEqual(50d, (double)gradient.Attribute("x1")!); Assert.AreEqual(60d, (double)gradient.Attribute("y1")!);
        Assert.AreEqual(130d, (double)gradient.Attribute("x2")!); Assert.AreEqual(100d, (double)gradient.Attribute("y2")!);
        CollectionAssert.AreEqual(new[] { 0d, .5, .5, 1d }, gradient.Elements().Select(e => (double)e.Attribute("offset")!).ToArray());
        var m = Matrix(gradient); var origin = new Point(110, 70);
        var transformed = m.TransformPoint(origin); Assert.AreEqual(origin.X, transformed.X, 1e-9); Assert.AreEqual(origin.Y, transformed.Y, 1e-9);
        var p = m.TransformPoint(new Point(120, 70)); Assert.AreEqual(110d, p.X, 1e-9); Assert.AreEqual(80d, p.Y, 1e-9);
    }

    [TestMethod]
    public void RadialMasksKeepEllipticalRadiiAndOffCenterFocus()
    {
        var brush = new RadialGradientBrush(new Point(.25, .5), .5, .25, new Point(.1, .4),
            new GradientStop(0, Colors.Black), new GradientStop(1, Colors.Transparent));
        var gradient = Image(brush, new Rect(0, 0, 200, 80)).Element(Svg + "defs")!.Element(Svg + "radialGradient")!;
        Assert.AreEqual(-.3, (double)gradient.Attribute("fx")!, 1e-9);
        Assert.AreEqual(-.4, (double)gradient.Attribute("fy")!, 1e-9);
        var m = Matrix(gradient);
        Assert.AreEqual(new Point(50, 40), m.TransformPoint(new Point(0, 0)));
        Assert.AreEqual(new Point(150, 60), m.TransformPoint(new Point(1, 1)));
    }
    private static DrawingTransform Matrix(XElement gradient)
    {
        var values = ((string)gradient.Attribute("gradientTransform")!)[7..^1].Split(' ').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
        return new DrawingTransform(values[0], values[1], values[2], values[3], values[4], values[5]);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void UnsupportedBrushDeclinesAndHotMaskQueriesReuseTheEncodedPaint()
    {
        var bounds = new Rect(0, 0, 90, 80);
        Assert.IsFalse(DomBrushMaskPaint.TryCreate(new ForeignBrush(), bounds, out _));
        Assert.IsFalse(DomBrushMaskPaint.TryCreate(Brushes.Black, Rect.Zero, out _));
        var brush = new LinearGradientBrush(Colors.Black, Colors.Transparent);
        Assert.IsTrue(DomBrushMaskPaint.TryCreate(brush, bounds, out var first));
        for (var i = 0; i < 64; i++) DomBrushMaskPaint.TryCreate(brush, bounds, out _);
        var bytes = GC.GetAllocatedBytesForCurrentThread(); var clock = Stopwatch.StartNew(); var same = true;
        for (var i = 0; i < 10000; i++)
        { same &= DomBrushMaskPaint.TryCreate(brush, bounds, out var next) && ReferenceEquals(first, next); }
        clock.Stop(); bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Assert.IsTrue(same); Assert.IsLessThan(8192L, bytes, "Hot masks must not regenerate SVG or URI strings.");
        Console.WriteLine($"10000 hot mask queries: {clock.Elapsed.TotalMilliseconds:F3} ms, {bytes} allocated bytes (CPU contract).");
        Assert.IsTrue(DomBrushMaskPaint.TryCreate(brush, new Rect(0, 0, 120, 80), out var resized));
        Assert.AreNotEqual(first, resized);
    }
    private sealed class ForeignBrush : Brush
    {
        protected override bool EqualsCore(Brush other) => ReferenceEquals(this, other);
        protected override int GetHashCodeCore() => 0;
    }
}
