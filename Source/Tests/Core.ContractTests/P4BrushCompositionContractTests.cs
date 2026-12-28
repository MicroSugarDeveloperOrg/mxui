using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Visual and brush phase 1: Brush.Opacity / Transform / TransformOrigin.</summary>
[TestClass]
public class P4BrushCompositionContractTests
{
    private static readonly Rect Box = new(10, 20, 200, 100);

    [TestMethod]
    public void EqualityAndHashIncludeTheCompositionMembers()
    {
        var plain = new SolidColorBrush(Colors.Red);
        var faded = new SolidColorBrush(Colors.Red) { Opacity = .5 };
        Assert.AreNotEqual<Brush>(plain, faded);
        Assert.AreEqual<Brush>(faded, new SolidColorBrush(Colors.Red) { Opacity = .5 });
        Assert.AreEqual(faded.GetHashCode(), new SolidColorBrush(Colors.Red) { Opacity = .5 }.GetHashCode());
        Assert.AreEqual(new SolidColorBrush(Colors.Red).GetHashCode(), plain.GetHashCode(), "Plain brushes keep their hash.");
        var rotated = new LinearGradientBrush(Colors.Red, Colors.Blue) { Transform = DrawingTransform.Rotation(Math.PI / 4) };
        Assert.AreNotEqual<Brush>(new LinearGradientBrush(Colors.Red, Colors.Blue), rotated);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SolidColorBrush(Colors.Red) { Opacity = 2 });
    }

    [TestMethod]
    public void OpacityFoldsIntoColorsAndStops()
    {
        var solid = (SolidColorBrush)DrawingBrushComposition.Resolve(new SolidColorBrush(Color.FromArgb(200, 1, 2, 3)) { Opacity = .5 }, Box, out var o1, out var t1);
        Assert.AreEqual(100, solid.Color.A); Assert.AreEqual(1d, o1); Assert.IsNull(t1);
        var linear = (LinearGradientBrush)DrawingBrushComposition.Resolve(new LinearGradientBrush(Colors.Red, Colors.Blue) { Opacity = .25 }, Box, out _, out _);
        Assert.IsTrue(linear.GradientStops.All(stop => stop.Color.A == 64));
        Assert.IsFalse(linear.HasComposition, "The resolved brush is plain.");
    }

    [TestMethod]
    public void LinearTransformIsExact()
    {
        // A horizontal gradient rotated 90 degrees about the center runs vertically: t'(p) = t(inverse(M) p).
        var brush = new LinearGradientBrush(new Point(0, .5), new Point(1, .5), new GradientStop(0, Colors.Red), new GradientStop(1, Colors.Blue))
        { Transform = DrawingTransform.Rotation(Math.PI / 2), TransformOrigin = RelativePoint.Center };
        var resolved = (LinearGradientBrush)DrawingBrushComposition.Resolve(brush, Box, out _, out var residual);
        Assert.IsNull(residual);
        static double T(LinearGradientBrush b, Point p)
        {
            var s = new Point(Box.X + b.StartPoint.X * Box.Width, Box.Y + b.StartPoint.Y * Box.Height);
            var e = new Point(Box.X + b.EndPoint.X * Box.Width, Box.Y + b.EndPoint.Y * Box.Height);
            double dx = e.X - s.X, dy = e.Y - s.Y; return ((p.X - s.X) * dx + (p.Y - s.Y) * dy) / (dx * dx + dy * dy);
        }
        var m = DrawingTransform.Translation(110, 70).Concat(DrawingTransform.Rotation(Math.PI / 2)).Concat(DrawingTransform.Translation(-110, -70));
        var inverse = m.Inverse();
        foreach (var p in new[] { new Point(110, 70), new Point(10, 20), new Point(200, 100), new Point(60, 110) })
            Assert.AreEqual(T(brush, inverse.TransformPoint(p)), T(resolved, p), 1e-9);
    }

    [TestMethod]
    public void RadialFoldsScaleAndLeavesSkewAsResidual()
    {
        var radial = new RadialGradientBrush(Colors.White, Colors.Black) { Transform = DrawingTransform.Scaling(.5, 2) };
        var scaled = (RadialGradientBrush)DrawingBrushComposition.Resolve(radial, Box, out _, out var none);
        Assert.IsNull(none);
        Assert.AreEqual(.25, scaled.RadiusX, 1e-9); Assert.AreEqual(1, scaled.RadiusY, 1e-9);
        var skewed = new RadialGradientBrush(Colors.White, Colors.Black) { Transform = DrawingTransform.Skew(.3, 0) };
        DrawingBrushComposition.Resolve(skewed, Box, out _, out var residual);
        Assert.IsNotNull(residual, "A skewed ellipse is drawn by clipping and transforming.");
    }

    [TestMethod]
    public void ResidualTransformClipsAndPushesTheTransform()
    {
        var context = new Recorder();
        var skewed = new RadialGradientBrush(Colors.White, Colors.Black) { Transform = DrawingTransform.Skew(.3, 0) };
        DrawingBrushPainter.FillRectangle(context, Box, skewed);
        Assert.AreEqual(1, context.PathClips); Assert.AreEqual(1, context.Transforms); Assert.AreEqual(1, context.BrushFills);
        Assert.IsFalse(context.LastBrush!.HasComposition);
        var plain = new Recorder();
        DrawingBrushPainter.FillRectangle(plain, Box, new RadialGradientBrush(Colors.White, Colors.Black));
        Assert.AreEqual(0, plain.PathClips + plain.Transforms, "Plain brushes take the direct path.");
    }

    [TestMethod]
    public void XamlCompilesTheCompositionMembers()
    {
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>
        { ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton", DrawingXamlContentKind.None, ["Background"]) };
        var properties = new Dictionary<string, DrawingCssPropertySymbol>
        { ["Background"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.BackgroundProperty", DrawingCssValueKind.Brush) };
        const string xaml = """
            <DrawingButton xmlns="urn:mxui:drawing"><DrawingButton.Background>
              <LinearGradientBrush Opacity="0.5" TransformOrigin="0.5,0.5">
                <LinearGradientBrush.Transform><RotateTransform Angle="90" /></LinearGradientBrush.Transform>
                <GradientStop Offset="0" Color="Red" /><GradientStop Offset="1" Color="Blue" />
              </LinearGradientBrush>
            </DrawingButton.Background></DrawingButton>
            """;
        var code = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "BrushComposition", objects, properties);
        StringAssert.Contains(code, "Opacity = ");
        StringAssert.Contains(code, "TransformOrigin = ");
        StringAssert.Contains(code, ").Value");
    }

    private sealed class Recorder : IBrushDrawingContext, IPathClipDrawingContext, IDrawingContext
    {
        internal int PathClips, Transforms, BrushFills; internal Brush? LastBrush;
        private sealed class State : IDrawingState { public void Dispose() { } }
        public IDrawingState Save() => new State();
        public void ConcatTransform(DrawingTransform transform) => Transforms++;
        public void ClipRectangle(Rect bounds) { }
        public void ClipPath(DrawingPath path, DrawingFillRule rule = DrawingFillRule.NonZero) => PathClips++;
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule rule = DrawingFillRule.NonZero) { }
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void FillRectangle(Rect bounds, Color color) { }
        public void FillRectangle(Rect bounds, Brush brush) { BrushFills++; LastBrush = brush; }
        public void FillPath(DrawingPath path, Rect bounds, Brush brush, DrawingFillRule rule = DrawingFillRule.NonZero) { BrushFills++; LastBrush = brush; }
        public void FillEllipse(Rect bounds, Color color) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
    }
}
