using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingShapeContractTests
{
    private static readonly Brush Blue = new SolidColorBrush(Colors.Blue);
    [TestMethod]
    public void PathMiniLanguageHandlesRelativeRepeatsAndFillRule()
    {
        var geometry = DrawingGeometry.Parse("F1 m10,10 20,0 h10 v30 l-30,0 z");
        Assert.AreEqual(DrawingFillRule.NonZero, geometry.FillRule);
        Assert.AreEqual(new Rect(10, 10, 30, 30), geometry.Bounds);
        Assert.IsTrue(geometry.FillContains(new Point(20, 20)));
        Assert.IsFalse(geometry.FillContains(new Point(0, 0)));
    }
    [TestMethod]
    public void SmoothQuadraticAndCubicCommandsReflectTheirOwnControl()
    {
        var parsed = DrawingGeometry.Parse("M0 0 Q10 20 20 0 T40 0 C50 20 60 20 70 0 S90 -20 100 0");
        var manual = new DrawingPathBuilder().MoveTo(0, 0).QuadraticTo(10, 20, 20, 0)
            .QuadraticTo(30, -20, 40, 0).CubicTo(50, 20, 60, 20, 70, 0).CubicTo(80, -20, 90, -20, 100, 0).Build();
        for (var i = 0; i < manual.Commands.Count; i++)
        { Assert.AreEqual(manual.Commands[i].P1, parsed.Commands[i].P1); Assert.AreEqual(manual.Commands[i].P2, parsed.Commands[i].P2); Assert.AreEqual(manual.Commands[i].P3, parsed.Commands[i].P3); }
    }
    [TestMethod]
    public void EndpointArcProducesReusableCubicAndHandlesDegenerateRadii()
    {
        var arc = DrawingGeometry.Parse("M0 10 A10 10 0 0 1 20 10");
        Assert.IsTrue(arc.Commands.Any(c => c.Kind == DrawingPathCommandKind.CubicTo));
        Assert.AreEqual(20, arc.Commands.Last().P3.X, 1e-8);
        Assert.AreEqual(10, arc.Commands.Last().P3.Y, 1e-8);
        var line = DrawingGeometry.Parse("M0 0 a0 10 0 0 1 20 10");
        Assert.AreEqual(DrawingPathCommandKind.LineTo, line.Commands[1].Kind);
        Assert.AreEqual(new Point(20, 10), line.Commands[1].P1);
    }
    [TestMethod]
    [DataRow("L1 2")][DataRow("M1")][DataRow("M0 0 R2 3")][DataRow("F2 M0 0")]
    [DataRow("M0 0 A10 10 0 2 0 20 20")][DataRow("M0 0 L1e999 2")][DataRow("M0 0 z z")]
    [DataRow("M0 0 A1e-300 1e-300 0 0 1 100 100")]
    public void InvalidPathDataFailsWithoutNativeWork(string value)
        => Assert.ThrowsExactly<FormatException>(() => DrawingGeometry.Parse(value));
    [TestMethod]
    public void GeometryGroupsAndBooleanDifferenceRespectHoles()
    {
        var outer = DrawingGeometry.Rectangle(new Rect(0, 0, 100, 100));
        var inner = DrawingGeometry.Rectangle(new Rect(30, 30, 40, 40));
        foreach (var ring in new[] { DrawingGeometry.Group(new[] { outer, inner }), outer.Combine(inner, DrawingPathBooleanOperation.Difference) })
        { Assert.IsTrue(ring.FillContains(new Point(10, 10))); Assert.IsFalse(ring.FillContains(new Point(50, 50))); }
        Assert.IsFalse(outer.Transform(DrawingTransform.Translation(200, 0)).FillContains(new Point(10, 10)));
        Assert.IsTrue(outer.FillContains(new Point(10, 10)), "Transform must not mutate a shared resource.");
    }
    [TestMethod]
    public void SceneHitTestingFallsThroughGeometryHoleAndEllipseCorner()
    {
        using var scene = new DrawingScene(null); using var under = new DrawingRectangle { Fill = Blue };
        using var ring = new DrawingPathShape { Fill = Blue, Data = DrawingGeometry.Parse("M0 0H100V100H0Z M30 30H70V70H30Z") };
        scene.Children.Add(under); scene.Children.Add(ring); scene.Arrange(new Rect(0, 0, 150, 150));
        under.Arrange(new Rect(0, 0, 100, 100)); ring.Arrange(new Rect(0, 0, 100, 100));
        Assert.AreSame(ring, scene.HitTest(new Point(10, 10))); Assert.AreSame(under, scene.HitTest(new Point(50, 50)));
        using var ellipse = new DrawingEllipse { Fill = Blue }; scene.Children.Add(ellipse); ellipse.Arrange(new Rect(0, 0, 100, 100));
        Assert.AreSame(ring, scene.HitTest(new Point(5, 5))); Assert.AreSame(ellipse, scene.HitTest(new Point(50, 50)));
    }
    [TestMethod]
    public void StretchTransformsGeometryAndKeepsStrokeLogicalThickness()
    {
        using var shape = new DrawingPathShape { Data = DrawingGeometry.Parse("M10 20 H110 V70 H10 Z"),
            Stroke = Blue, StrokeThickness = 4, Stretch = ImageStretch.Fill };
        shape.Arrange(new Rect(0, 0, 200, 100));
        Assert.IsTrue(shape.ContainsPoint(new Point(2, 50)));
        Assert.IsFalse(shape.ContainsPoint(new Point(8, 50)), "Interior is not painted when Fill is null.");
        shape.Fill = new SolidColorBrush(Colors.Transparent);
        Assert.IsTrue(shape.ContainsPoint(new Point(100, 50)), "Transparent fill still opts into geometry hit testing.");
        shape.Stretch = ImageStretch.Uniform; shape.Arrange(new Rect(0, 0, 200, 200));
        Assert.IsFalse(shape.ContainsPoint(new Point(100, 10)));
        Assert.IsTrue(shape.ContainsPoint(new Point(100, 100)));
    }
    [TestMethod]
    public void PointReplacementAndSharedGeometryRemainIndependent()
    {
        var source = new[] { new Point(0, 0), new Point(100, 0), new Point(0, 100) };
        using var polygon = new DrawingPolygon { Fill = Blue, Points = new DrawingPoints(source) };
        polygon.Arrange(new Rect(0, 0, 100, 100)); source[1] = new Point(0, 0);
        Assert.IsTrue(polygon.ContainsPoint(new Point(10, 10)));
        polygon.Points = DrawingPoints.Parse("70,70 100,70 100,100");
        Assert.IsFalse(polygon.ContainsPoint(new Point(10, 10)));
        Assert.IsTrue(polygon.ContainsPoint(new Point(90, 80)));
    }
    [TestMethod]
    public void DashedLineOnlyHitsPaintedRunsAndSquareCapsKeepDiagonalCorners()
    {
        using var line = new DrawingLine { StartPoint = new Point(0, 10), EndPoint = new Point(100, 10), Stroke = Blue,
            StrokeThickness = 4, StrokeDashArray = DrawingDashArray.Parse("10,10") };
        line.Arrange(new Rect(0, 0, 100, 20));
        Assert.IsTrue(line.ContainsPoint(new Point(5, 10))); Assert.IsFalse(line.ContainsPoint(new Point(15, 10)));
        var path = new DrawingPathBuilder().MoveTo(10, 10).LineTo(20, 20).Build();
        var style = new DrawingStrokeStyle(10, DrawingLineCap.Square);
        Assert.IsTrue(path.StrokeContains(new Point(3.1, 10), style));
        Assert.IsTrue(path.CreateGeometrySnapshot().StrokeContains(new Point(3.1, 10), style));
    }
    [TestMethod]
    public void PreciseHitsFollowSceneTransformAndAncestorClip()
    {
        using var scene = new DrawingScene(null); using var panel = new DrawingPanel();
        using var shape = new DrawingEllipse { Fill = Blue, RenderTransform = DrawingTransform.Translation(40, 0) };
        scene.Children.Add(panel); panel.Children.Add(shape); scene.Arrange(new Rect(0, 0, 200, 200));
        panel.Arrange(new Rect(0, 0, 60, 100)); shape.Arrange(new Rect(0, 0, 80, 80));
        Assert.IsNull(scene.HitTest(new Point(100, 40)));
        panel.ClipToBounds = false; Assert.AreSame(shape, scene.HitTest(new Point(100, 40)));
        Assert.IsNull(scene.HitTest(new Point(41, 1)));
    }
    [TestMethod]
    public void EvenOddGradientUsesSameHoleForPixelsAndHitTesting()
    {
        using var shape = new DrawingPathShape { Data = DrawingGeometry.Parse("F0 M0 0H40V40H0Z M10 10H30V30H10Z"),
            Fill = new LinearGradientBrush(new[] { new GradientStop(0, Colors.Red), new GradientStop(1, Colors.Blue) }) };
        shape.Arrange(new Rect(0, 0, 40, 40));
        var image = TestSnapshots.Capture(40, 40, ctx => shape.Draw(ctx)); var pixels = image.CopyRgba32Pixels();
        Assert.AreEqual(0, pixels[(20 * 40 + 20) * 4 + 3]); Assert.AreEqual(255, pixels[(5 * 40 + 5) * 4 + 3]);
        Assert.IsFalse(shape.ContainsPoint(new Point(20, 20)));
    }
    [TestMethod]
    public void SharedXamlCssGalleryConstructsAllShapesAndReleases()
    {
        using var scene = new DrawingScene(null); using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(scene);
        var page = new RenderSampleShapes(); scene.Children.Add(page); page.Arrange(new Rect(0, 0, 700, 900));
        Assert.IsNotNull(page.Ring.Data); Assert.IsNotNull(page.Curves.Data); Assert.IsInstanceOfType<LinearGradientBrush>(page.Curves.Stroke);
        Assert.AreEqual(5d, page.Curves.StrokeThickness); page.Curves.OnPointerEntered(); Assert.AreEqual(8d, page.Curves.StrokeThickness);
        page.Curves.OnPointerExited(); Assert.AreEqual(5d, page.Curves.StrokeThickness);
        scene.Children.Remove(page); page.Dispose(); Assert.IsTrue(page.Ring.IsDisposed);
    }
    [TestMethod]
    public void EmptyInvisibleAndUnpaintedShapesHaveNoHitOrPixel()
    {
        using var empty = new DrawingPathShape { Data = DrawingGeometry.Parse("") };
        empty.Arrange(new Rect(0, 0, 0, 0)); Assert.IsFalse(empty.ContainsPoint(new Point(0, 0)));
        using var ellipse = new DrawingEllipse(); ellipse.Arrange(new Rect(0, 0, 50, 50)); Assert.IsFalse(ellipse.ContainsPoint(new Point(25, 25)));
        ellipse.StrokeThickness = double.NaN; Assert.AreEqual(1d, ellipse.StrokeThickness);
        Assert.ThrowsExactly<FormatException>(() => DrawingPoints.Parse("NaN,1"));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingDashArray(double.MaxValue));
    }

    [TestMethod]
    public void ResourceReleaseRebuildsInkAndGeometryWithoutAnotherArrange()
    {
        using var shape = new DrawingLine { StartPoint = new Point(10, 10), EndPoint = new Point(20, 20),
            Stroke = Blue, StrokeThickness = 10, StrokeLineCap = DrawingLineCap.Square };
        shape.Arrange(new Rect(0, 0, 30, 30)); var ink = shape.LocalInkBounds;
        Assert.IsNotNull(ink); shape.ReleaseDrawingResources(); Assert.IsNull(shape.LocalInkBounds);
        Assert.IsTrue(shape.ContainsPoint(new Point(3.1, 10))); Assert.AreEqual(ink, shape.LocalInkBounds);
        shape.StrokeLineCap = DrawingLineCap.Round;
        shape.StrokeDashArray = DrawingDashArray.Parse("2,1");
        Assert.AreEqual(2, shape.StrokeDashArray.Values.Count, "Round dashed caps are supported.");
    }
}
