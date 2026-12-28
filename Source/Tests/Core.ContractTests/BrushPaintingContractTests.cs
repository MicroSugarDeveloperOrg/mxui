using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Public brush painting for custom drawing: native capabilities first, then documented fallbacks.</summary>
[TestClass]
public class BrushPaintingContractTests
{
    private static readonly Rect Box = new(10, 20, 100, 40);
    private static LinearGradientBrush Gradient(double opacity = 1) => new(Point.Zero, new Point(1, 0),
        new[] { new GradientStop(0, Colors.Red), new GradientStop(1, Colors.Blue) }) { Opacity = opacity };
    private static DrawingPath Line() => new DrawingPathBuilder().MoveTo(0, 50).LineTo(100, 50).Build();

    [TestMethod]
    public void BrushCapableContextsReceiveTheBrushForEveryShape()
    {
        var context = new BrushContext(); var brush = Gradient();
        IDrawingContext target = context;
        target.FillRectangle(Box, brush);
        target.FillRoundedRectangle(Box, new CornerRadius(8), brush);
        target.FillEllipse(Box, brush);
        target.FillPath(Line(), Box, brush);
        target.StrokePath(Line(), new DrawingPen(brush, 4));
        CollectionAssert.AreEqual(new[] { "brush-rect", "brush-path", "brush-path", "brush-path", "brush-path" }, context.Calls);
        Assert.IsTrue(context.Brushes.All(item => item is LinearGradientBrush));
    }

    [TestMethod]
    public void PlainContextsFallBackToTheFirstStopAndNeverThrow()
    {
        var context = new PlainContext(); var brush = Gradient();
        context.FillRectangle(Box, brush);
        context.FillRoundedRectangle(Box, new CornerRadius(8), brush);
        context.FillEllipse(Box, brush);
        context.FillPath(Line(), Box, brush);
        context.StrokePath(Line(), new DrawingPen(brush, 4));
        CollectionAssert.AreEqual(new[] { "rect", "path", "path", "path", "path" }, context.Calls);
        Assert.IsTrue(context.Colors.All(color => color == Colors.Red));
    }

    [TestMethod]
    public void ColorsStillUseTheContextsOwnMethods()
    {
        var context = new BrushContext(); IDrawingContext target = context;
        target.FillRectangle(Box, Colors.Green);
        target.FillEllipse(Box, Colors.Green);
        CollectionAssert.AreEqual(new[] { "rect", "ellipse" }, context.Calls);
    }

    [TestMethod]
    public void NonCircularGradientEllipseIsAnEllipse()
    {
        var context = new BrushContext();
        ((IDrawingContext)context).FillEllipse(Box, Gradient());
        var path = context.Paths.Single();
        // Just inside a capsule's corner, clearly outside the inscribed ellipse.
        var point = new Point(Box.X + 12, Box.Y + 6);
        double dx = (point.X - (Box.X + Box.Width / 2)) / (Box.Width / 2), dy = (point.Y - (Box.Y + Box.Height / 2)) / (Box.Height / 2);
        Assert.IsTrue(dx * dx + dy * dy > 1);
        var geometry = path.CreateGeometrySnapshot();
        Assert.IsFalse(geometry.FillContains(point, DrawingFillRule.NonZero));
        Assert.IsTrue(geometry.FillContains(new Point(Box.X + 50, Box.Y + 1), DrawingFillRule.NonZero));
        Assert.IsTrue(geometry.FillContains(new Point(Box.X + 1, Box.Y + 20), DrawingFillRule.NonZero));
    }

    [TestMethod]
    public void SolidStrokeOpacityIsApplied()
    {
        var pen = new DrawingPen(new SolidColorBrush(Colors.Red) { Opacity = .5 }, 4);
        var plain = new PlainContext(); plain.StrokePath(Line(), pen);
        var styled = new StyledContext(); styled.StrokePath(Line(), pen);
        Assert.AreEqual((byte)128, plain.Colors.Single().A); Assert.AreEqual((byte)128, styled.Colors.Single().A);

        var drawing = new StyledContext(); new GeometryDrawing(new DrawingGeometry(Line()), pen: pen).Draw(drawing);
        Assert.AreEqual((byte)128, drawing.Colors.Single().A);

        var invisible = new PlainContext();
        invisible.StrokePath(Line(), new DrawingPen(new SolidColorBrush(Colors.Red) { Opacity = 0 }, 4));
        Assert.AreEqual(0, invisible.Calls.Count);
    }

    [TestMethod]
    [DataRow(1d, 1d)]
    [DataRow(1d, 3d)]
    public void BorderOpacityIsApplied(double left, double top)
    {
        using var scene = new DrawingScene();
        using var border = new DrawingBorder { BorderBrush = new SolidColorBrush(Colors.Red) { Opacity = .5 }, BorderThickness = new Thickness(left, top, left, top) };
        scene.Children.Add(border); scene.Arrange(new Rect(0, 0, 100, 40)); border.Arrange(new Rect(0, 0, 100, 40));
        var context = new PlainContext(); border.Draw(context);
        Assert.IsTrue(context.Colors.Count > 0); Assert.IsTrue(context.Colors.All(color => color.A == 128), string.Join(",", context.Colors));
    }

    [TestMethod]
    public void StylesSurviveContextsWithoutStyledStrokes()
    {
        var plain = new PlainContext();
        plain.StrokePath(Line(), new DrawingPen(Colors.Red, 4, lineJoin: DrawingLineJoin.Round));
        Assert.AreEqual("stroke", plain.Calls.Single(), "The context's own stroke already draws flat caps and round joins.");

        var dashed = new PlainContext();
        dashed.StrokePath(Line(), new DrawingPen(Colors.Red, 4, dashArray: [10, 10]));
        Assert.AreEqual("path", dashed.Calls.Single());
        var geometry = dashed.Paths.Single().CreateGeometrySnapshot();
        Assert.IsTrue(geometry.FillContains(new Point(5, 50), DrawingFillRule.NonZero)); Assert.IsFalse(geometry.FillContains(new Point(15, 50), DrawingFillRule.NonZero));

        var capped = new PlainContext();
        capped.StrokePath(Line(), new DrawingPen(Colors.Red, 4, DrawingLineCap.Square));
        Assert.IsTrue(capped.Paths.Single().CreateGeometrySnapshot().FillContains(new Point(-1, 50), DrawingFillRule.NonZero));
    }

    [TestMethod]
    public void StrokeBrushCoversTheLineWidthUnlessBoundsAreGiven()
    {
        // A horizontal line has no height of its own: its gradient must still be painted.
        var own = new BrushContext(); ((IDrawingContext)own).StrokePath(Line(), new DrawingPen(Gradient(), 6));
        Assert.AreEqual(47, own.Bounds.Single().Y, .01); Assert.AreEqual(6, own.Bounds.Single().Height, .01);

        var given = new BrushContext(); ((IDrawingContext)given).StrokePath(Line(), new DrawingPen(Gradient(), 6), Box);
        Assert.AreEqual(Box, given.Bounds.Single());

        var drawing = new BrushContext(); new GeometryDrawing(new DrawingGeometry(Line()), pen: new DrawingPen(Gradient(), 6)).Draw(drawing);
        Assert.AreEqual(own.Bounds.Single(), drawing.Bounds.Single());

        var line = new BrushContext(); ((IDrawingContext)line).DrawLine(new Point(0, 50), new Point(100, 50), new DrawingPen(Gradient(), 6));
        Assert.AreEqual(own.Bounds.Single(), line.Bounds.Single());
    }

    [TestMethod]
    public void RepeatedStrokesReuseTheOutline()
    {
        var context = new BrushContext(); var path = Line(); var pen = new DrawingPen(Gradient(), 6);
        ((IDrawingContext)context).StrokePath(path, pen); ((IDrawingContext)context).StrokePath(path, pen);
        Assert.AreSame(context.Paths[0], context.Paths[1]);
    }

    [TestMethod]
    public void MissingArgumentsAreNamed()
    {
        var context = new PlainContext();
        Assert.AreEqual("brush", Assert.ThrowsExactly<ArgumentNullException>(() => context.FillEllipse(Box, (Brush)null!)).ParamName);
        Assert.AreEqual("path", Assert.ThrowsExactly<ArgumentNullException>(() => context.StrokePath(null!, new DrawingPen(Colors.Red))).ParamName);
        Assert.AreEqual("pen", Assert.ThrowsExactly<ArgumentNullException>(() => context.StrokePath(Line(), (DrawingPen)null!)).ParamName);
        Assert.AreEqual(0, context.Calls.Count);
    }

    private class PlainContext : IDrawingContext
    {
        public readonly List<string> Calls = new(); public readonly List<Color> Colors = new(); public readonly List<DrawingPath> Paths = new();
        private void Add(string call, Color color) { Calls.Add(call); Colors.Add(color); }
        public IDrawingState Save() => State.Instance;
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) { Paths.Add((DrawingPath)path); Add("path", color); }
        public void StrokePath(IDrawingPath path, Color color, double width = 1) => Add("stroke", color);
        public void FillRectangle(Rect bounds, Color color) => Add("rect", color);
        public void FillEllipse(Rect bounds, Color color) => Add("ellipse", color);
        public void DrawLine(Point start, Point end, Color color, double width = 1) => Add("line", color);
        private sealed class State : IDrawingState { public static readonly State Instance = new(); public void Dispose() { } }
        protected void AddStyled(Color color) => Add("styled", color);
    }
    private sealed class StyledContext : PlainContext, IStyledStrokeDrawingContext
    {
        public void StrokePath(DrawingPath path, Color color, DrawingStrokeStyle style) => AddStyled(color);
    }
    private sealed class BrushContext : PlainContext, IBrushDrawingContext
    {
        public readonly List<Brush> Brushes = new(); public readonly List<Rect> Bounds = new();
        public void FillRectangle(Rect bounds, Brush brush) { Calls.Add("brush-rect"); Brushes.Add(brush); Bounds.Add(bounds); }
        public void FillPath(DrawingPath path, Rect brushBounds, Brush brush, DrawingFillRule fillRule = DrawingFillRule.NonZero)
        { Calls.Add("brush-path"); Paths.Add(path); Brushes.Add(brush); Bounds.Add(brushBounds); }
    }
}
