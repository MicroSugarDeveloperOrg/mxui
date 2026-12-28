using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Visual and brush phase 1: Drawing objects, DrawingBrush tiling, DrawingVisualBrush basics.</summary>
[TestClass]
public class P4DrawingBrushContractTests
{
    private static readonly Rect Box = new(10, 20, 200, 100);
    private static GeometryDrawing Square(Color color) =>
        new(new DrawingGeometry(DrawingRoundedRectangle.GetPath(new Rect(0, 0, 10, 10), default)), new SolidColorBrush(color));

    [TestMethod]
    public void DrawingGroupBoundsAndDrawing()
    {
        var group = new DrawingGroup(Square(Colors.Red), new GeometryDrawing(new DrawingGeometry(DrawingRoundedRectangle.GetPath(new Rect(20, 0, 10, 5), default)), null,
            new DrawingPen(new SolidColorBrush(Colors.Blue), 2))) { Transform = DrawingTransform.Translation(5, 5), Opacity = .5 };
        var bounds = group.Bounds;
        Assert.AreEqual(5, bounds.X, 1e-9); Assert.AreEqual(5 + 30 + 10, bounds.Right, 1e-9, "A mitered stroke widens the bounds by thickness / 2 x MiterLimit.");
        var recorder = new Recorder();
        group.Draw(recorder);
        Assert.AreEqual(1, recorder.Opacities); Assert.AreEqual(1, recorder.Transforms.Count);
        Assert.AreEqual(2, recorder.SolidFills, "The fill, and the mitered stroke as an outline: this recorder has no styled strokes.");
        Assert.AreEqual(0, recorder.Strokes);
    }

    [TestMethod]
    public void FillStretchMapsTheContentOntoTheShape()
    {
        var recorder = new Recorder();
        DrawingBrushPainter.FillRectangle(recorder, Box, new DrawingBrush(Square(Colors.Red)) { Stretch = ImageStretch.Fill });
        Assert.AreEqual(1, recorder.SolidFills);
        var m = recorder.Transforms.Single();
        var topLeft = m.TransformPoint(new Point(0, 0)); var bottomRight = m.TransformPoint(new Point(10, 10));
        Assert.AreEqual(Box.X, topLeft.X, 1e-9); Assert.AreEqual(Box.Y, topLeft.Y, 1e-9);
        Assert.AreEqual(Box.Right, bottomRight.X, 1e-9); Assert.AreEqual(Box.Bottom, bottomRight.Y, 1e-9);

        var uniform = new Recorder();
        DrawingBrushPainter.FillRectangle(uniform, Box, new DrawingBrush(Square(Colors.Red)));
        var u = uniform.Transforms.Single();
        Assert.AreEqual(Box.X + 50, u.TransformPoint(new Point(0, 0)).X, 1e-9, "Uniform (default) centers a 100x100 square in 200x100.");
    }

    [TestMethod]
    public void TilingRepeatsAndFlips()
    {
        var recorder = new Recorder();
        var brush = new DrawingBrush(Square(Colors.Red))
        { Stretch = ImageStretch.Fill, TileMode = DrawingTileMode.FlipX, DestinationRect = new RelativeRect(0, 0, 50, 50, RelativeUnit.Absolute) };
        DrawingBrushPainter.FillRectangle(recorder, Box, brush);
        Assert.AreEqual(15, recorder.SolidFills, "Columns 0..4 x rows 0..2 cover (10,20)-(210,120).");
        Assert.IsTrue(recorder.Transforms.Any(t => t.M11 < 0), "Odd columns are mirrored.");
        Assert.IsTrue(recorder.Transforms.Any(t => t.M11 > 0));
    }

    [TestMethod]
    public void TileBrushOpacityUsesALayerWithoutRecursion()
    {
        var recorder = new Recorder();
        DrawingBrushPainter.FillRectangle(recorder, Box, new DrawingBrush(Square(Colors.Red)) { Opacity = .5 });
        Assert.AreEqual(1, recorder.Opacities); Assert.AreEqual(1, recorder.SolidFills);
    }

    [TestMethod]
    public void VisualBrushOutsideASceneDrawsNothingAndEqualityIsByReference()
    {
        using var target = new DrawingBorder { Width = 20, Height = 20 };
        var recorder = new Recorder();
        DrawingBrushPainter.FillRectangle(recorder, Box, new DrawingVisualBrush(target));
        Assert.AreEqual(0, recorder.SolidFills);
        Assert.AreEqual<Brush>(new DrawingVisualBrush(target), new DrawingVisualBrush(target));
        Assert.AreNotEqual<Brush>(new DrawingVisualBrush(target), new DrawingVisualBrush(target) { TileMode = DrawingTileMode.Tile });
    }

    [TestMethod]
    public void XamlCompilesDrawingBrushContent()
    {
        var objects = new Dictionary<string, MicroSugar.Mxui.Drawing.Css.Compiler.DrawingXamlObjectSymbol>
        { ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton", MicroSugar.Mxui.Drawing.Css.Compiler.DrawingXamlContentKind.None, ["Background"]) };
        var properties = new Dictionary<string, MicroSugar.Mxui.Drawing.Css.Compiler.DrawingCssPropertySymbol>
        { ["Background"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.BackgroundProperty", MicroSugar.Mxui.Drawing.Css.Compiler.DrawingCssValueKind.Brush) };
        const string xaml = """
            <DrawingButton xmlns="urn:mxui:drawing"><DrawingButton.Background>
              <DrawingBrush TileMode="FlipX" Stretch="Fill" DestinationRect="0,0,20,20" Opacity="0.5">
                <DrawingGroup Opacity="0.8">
                  <GeometryDrawing Brush="Red" Geometry="M0,0 L10,0 L10,10 Z">
                    <GeometryDrawing.Pen><Pen Brush="Blue" Thickness="2" LineJoin="Round" /></GeometryDrawing.Pen>
                  </GeometryDrawing>
                  <GeometryDrawing Brush="Lime"><GeometryDrawing.Geometry><EllipseGeometry Rect="0,0,10,10" /></GeometryDrawing.Geometry></GeometryDrawing>
                </DrawingGroup>
              </DrawingBrush>
            </DrawingButton.Background></DrawingButton>
            """;
        var code = MicroSugar.Mxui.Drawing.Css.Compiler.DrawingXamlObjectCompiler.Compile(xaml, "Generated", "DrawingBrushXaml", objects, properties);
        StringAssert.Contains(code, "new global::MicroSugar.Mxui.DrawControls.DrawingBrush(new global::MicroSugar.Mxui.DrawControls.DrawingGroup(");
        StringAssert.Contains(code, "new global::MicroSugar.Mxui.DrawControls.DrawingPen(");
        StringAssert.Contains(code, "TileMode = global::MicroSugar.Mxui.DrawControls.DrawingTileMode.FlipX");
        StringAssert.Contains(code, "RelativeUnit.Absolute");
        StringAssert.Contains(code, "Opacity = ");
    }

    [TestMethod]
    public void XamlVisualBrushNeedsANamedElementOfThePage()
    {
        var objects = new Dictionary<string, MicroSugar.Mxui.Drawing.Css.Compiler.DrawingXamlObjectSymbol>
        { ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton", MicroSugar.Mxui.Drawing.Css.Compiler.DrawingXamlContentKind.None, ["Background"]) };
        var properties = new Dictionary<string, MicroSugar.Mxui.Drawing.Css.Compiler.DrawingCssPropertySymbol>
        { ["Background"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.BackgroundProperty", MicroSugar.Mxui.Drawing.Css.Compiler.DrawingCssValueKind.Brush) };
        const string xaml = """
            <DrawingButton xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:Name="self"><DrawingButton.Background>
              <VisualBrush Visual="{x:Reference missing}" />
            </DrawingButton.Background></DrawingButton>
            """;
        var error = Assert.ThrowsExactly<FormatException>(() => MicroSugar.Mxui.Drawing.Css.Compiler.DrawingXamlObjectCompiler.Compile(xaml, "Generated", "MissingVisual", objects, properties));
        StringAssert.Contains(error.Message, "is not a named element");
        var ok = MicroSugar.Mxui.Drawing.Css.Compiler.DrawingXamlObjectCompiler.Compile(xaml.Replace("missing", "self"), "Generated", "SelfVisual", objects, properties);
        StringAssert.Contains(ok, "DrawingVisualBrush((global::MicroSugar.Mxui.DrawControls.DrawingElement)");
    }

    private sealed class Recorder : IBrushDrawingContext, IPathClipDrawingContext, IOpacityLayerDrawingContext, IDrawingContext
    {
        internal int SolidFills, Strokes, Opacities; internal readonly List<DrawingTransform> Transforms = new();
        private readonly Stack<DrawingTransform> _saved = new(); private DrawingTransform _current = DrawingTransform.Identity;
        private sealed class State(Action restore) : IDrawingState { public void Dispose() => restore(); }
        public IDrawingState Save() { _saved.Push(_current); return new State(() => _current = _saved.Pop()); }
        public IDrawingState PushOpacity(double opacity) { Opacities++; return new State(() => { }); }
        public void ConcatTransform(DrawingTransform transform) { _current = _current.Concat(transform); Transforms.Add(_current); }
        public void ClipRectangle(Rect bounds) { }
        public void ClipPath(DrawingPath path, DrawingFillRule rule = DrawingFillRule.NonZero) { }
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule rule = DrawingFillRule.NonZero) => SolidFills++;
        public void StrokePath(IDrawingPath path, Color color, double width = 1) => Strokes++;
        public void FillRectangle(Rect bounds, Color color) => SolidFills++;
        public void FillRectangle(Rect bounds, Brush brush) { }
        public void FillPath(DrawingPath path, Rect bounds, Brush brush, DrawingFillRule rule = DrawingFillRule.NonZero) { }
        public void FillEllipse(Rect bounds, Color color) => SolidFills++;
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
    }
}
