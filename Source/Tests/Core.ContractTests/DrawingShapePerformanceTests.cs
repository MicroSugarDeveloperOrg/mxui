using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingShapePerformanceTests
{
    [TestMethod]
    public void SharedPageReentryReusesImmutableCombinationAndRetiresInputTargets()
    {
        using var scene = new DrawingScene(null);
        using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(scene);
        DrawingGeometry? combined = null; var context = new ProbeContext();
        var elapsed = TimeSpan.Zero;
        for (var visit = 0; visit < 5; visit++)
        {
            var clock = Stopwatch.StartNew();
            using (scene.BeginUpdate())
            {
                var page = new RenderSampleShapes(); scene.Children.Add(page);
                page.Arrange(new Rect(0, 0, 700, 1150)); page.Curves.OnPointerEntered(); page.Curves.Draw(context);
                if (combined is null) combined = page.Combined.Data;
                else Assert.AreSame(combined, page.Combined.Data);
                page.Curves.OnPointerExited();
                page.Dispose(); scene.Children.Remove(page);
                Assert.IsTrue(page.Curves.IsDisposed); Assert.IsFalse(page.Curves.ContainsPoint(new Point(50, 50)));
                Assert.IsNull(scene.HitTest(new Point(20, 20)));
            }
            if (visit > 0) elapsed += clock.Elapsed;
        }
        Console.WriteLine($"Shape shared-page warm enter/hover/retire cycle average: {elapsed.TotalMilliseconds / 4:0.###} ms.");
    }
    [TestMethod]
    [DataRow(false, false)] [DataRow(true, false)] [DataRow(false, true)] [DataRow(true, true)]
    public void CompoundStrokeFillMatchesNormalizedMaskIncludingRightTurns(bool bevel, bool dashed)
    {
        var path = DrawingGeometry.Parse("M10 15 L70 15 L70 65 L30 65 L30 35 L55 35 L30 65 M15 75 L65 25").Path;
        var style = new DrawingStrokeStyle(8, join: bevel ? DrawingLineJoin.Bevel : DrawingLineJoin.Round,
            dashPattern: dashed ? new[] { 9d, 4d } : null, dashOffset: 2);
        var fast = path.StrokeToFillPath(style, 0.01).CreateGeometrySnapshot(0.01);
        var normalized = path.StrokeToPath(style, 0.01).CreateGeometrySnapshot(0.01);
        for (var y = 0; y < 85; y++)
            for (var x = 0; x < 85; x++)
            {
                var point = new Point(x + 0.37, y + 0.19);
                Assert.AreEqual(normalized.FillContains(point), fast.FillContains(point), $"{bevel}/{dashed}: {point}");
            }
    }
    [TestMethod]
    public void SourceAndStrokeMaskSurviveFontMeasurePlacementAndBrushChanges()
    {
        using var shape = new CountingShape { Stroke = Gradient(), StrokeThickness = 4 };
        var context = new ProbeContext(); shape.Arrange(new Rect(0, 0, 100, 100)); shape.Draw(context);
        var mask = context.LastFill; Assert.AreEqual(1, shape.Creates);
        shape.FontSize = 22; shape.Arrange(new Rect(0, 0, 100, 100)); shape.Draw(context);
        Assert.AreSame(mask, context.LastFill); Assert.AreEqual(1, shape.Creates);
        shape.Margin = new Thickness(2); shape.Arrange(new Rect(0, 0, 104, 104)); shape.Draw(context);
        Assert.AreSame(mask, context.LastFill); Assert.AreEqual(1, shape.Creates);
        shape.Stroke = Gradient(); shape.Draw(context); Assert.AreSame(mask, context.LastFill);
        var measures = shape.Measures; shape.Arrange(new Rect(0, 0, 104, 104));
        Assert.AreEqual(measures, shape.Measures, "Replacing a painted stroke brush must not force layout.");
        shape.StrokeThickness = 8; shape.Draw(context); Assert.AreNotSame(mask, context.LastFill);
        Assert.AreEqual(1, shape.Creates, "Stroke width must not rebuild the layout-independent source.");
        shape.Shift = 20; shape.Draw(context); Assert.AreEqual(2, shape.Creates);
        shape.ReleaseDrawingResources(); shape.Draw(context); Assert.AreEqual(3, shape.Creates);
    }
    [TestMethod]
    public void RepeatedShapeStatesDoNotRepublishStyleNotifications()
    {
        using var shape = new DrawingRectangle { Fill = Brushes.Blue };
        var notifications = 0; shape.StyleChanged += (_, _) => notifications++;
        shape.OnPointerEntered(); var first = notifications;
        shape.OnPointerEntered(); Assert.AreEqual(first, notifications);
        shape.OnPointerPressed(); var pressed = notifications;
        shape.OnPointerPressed(); Assert.AreEqual(pressed, notifications);
        shape.OnPointerCancelled(); var cancelled = notifications;
        shape.OnPointerCancelled(); Assert.AreEqual(cancelled, notifications);
        shape.OnPointerExited(); var exited = notifications;
        shape.OnPointerExited(); Assert.AreEqual(exited, notifications);
        Assert.IsTrue(first > 0); Assert.AreEqual(4, notifications);
    }
    [TestMethod]
    public void StrokeFillOverlapCompositesAlphaOnlyOnce()
    {
        using var shape = new DrawingPathShape { Data = DrawingGeometry.Parse("M10 10L70 70L10 70L70 10"),
            Stroke = Gradient(128), StrokeThickness = 16, StrokeLineJoin = DrawingLineJoin.Bevel };
        shape.Arrange(new Rect(0, 0, 80, 80));
        var pixels = TestSnapshots.Capture(80, 80, context => shape.Draw(context)).CopyRgba32Pixels();
        Assert.AreEqual(128, pixels[(40 * 80 + 40) * 4 + 3]);
        Assert.IsTrue(shape.ContainsPoint(new Point(40, 40)));
    }
    [TestMethod]
    public void FastStrokeFillRetainsComplexityBudgetsAndEmptySemantics()
    {
        var path = DrawingGeometry.Parse("M0 0L20 0L20 20").Path;
        Assert.ThrowsExactly<ArgumentNullException>(() => path.StrokeToFillPath(null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => path.StrokeToFillPath(new DrawingStrokeStyle(), 0));
        Assert.ThrowsExactly<InvalidOperationException>(() => path.StrokeToFillPath(new DrawingStrokeStyle(), maximumCenterlineSegments: 1));
        Assert.ThrowsExactly<InvalidOperationException>(() => path.StrokeToFillPath(new DrawingStrokeStyle(), maximumPrimitiveSegments: 3));
        Assert.IsNull(DrawingGeometry.Parse("").Path.StrokeToFillPath(new DrawingStrokeStyle()).Bounds);
    }
    private static LinearGradientBrush Gradient(byte alpha = 255) => new(new[]
    { new GradientStop(0, Color.FromArgb(alpha, 255, 0, 0)), new GradientStop(1, Color.FromArgb(alpha, 0, 0, 255)) });
    private sealed class CountingShape : DrawingShape
    {
        public int Creates;
        public int Measures;
        public static readonly BindableProperty<CountingShape, double> ShiftProperty =
            BindableProperty<CountingShape, double>.Create(nameof(Shift), 0, options: BindablePropertyOptions.AffectsMeasure);
        public double Shift { get => GetValue(ShiftProperty); set => SetValue(ShiftProperty, value); }
        protected override DrawingGeometry CreateGeometry(Size size)
        { Creates++; return DrawingGeometry.Rectangle(new Rect(Shift, 0, 70, 70)); }
        protected override Size MeasureOverride(Size constraint) { Measures++; return base.MeasureOverride(constraint); }
    }
    [TestMethod]
    public void SharedPageCreationHoverAndRetirementTiming()
    {
        using var scene = new DrawingScene(null);
        using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(scene);
        var clock = Stopwatch.StartNew();
        var page = new RenderSampleShapes(); scene.Children.Add(page);
        page.Arrange(new Rect(0, 0, 700, 1150));
        var create = clock.Elapsed;
        var context = new ProbeContext();
        clock.Restart(); page.Curves.Draw(context); var cold = clock.Elapsed;
        clock.Restart();
        for (var index = 0; index < 2; index++)
        {
            page.Curves.OnPointerEntered(); page.Curves.Draw(context);
            page.Curves.OnPointerExited(); page.Curves.Draw(context);
        }
        var hover = clock.Elapsed;
        clock.Restart();
        for (var index = 0; index < 1000; index++) page.Curves.ContainsPoint(new Point(index % 340, 50));
        var hit = clock.Elapsed;
        clock.Restart(); page.Dispose(); scene.Children.Remove(page);
        var retire = clock.Elapsed;
        Console.WriteLine($"Shape shared-page Debug timing: create/layout={create.TotalMilliseconds:0.###} ms, " +
            $"cold stroke={cold.TotalMilliseconds:0.###} ms, 4 hover draws={hover.TotalMilliseconds:0.###} ms, " +
            $"1000 hits={hit.TotalMilliseconds:0.###} ms, retire={retire.TotalMilliseconds:0.###} ms.");
        Assert.IsTrue(context.PathFills > 0);
    }
    internal sealed class ProbeContext : IDrawingContext, IStyledStrokeDrawingContext
    {
        public IDrawingPath? LastFill;
        public int PathFills;
        public IDrawingState Save() => State.Instance;
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero)
        { LastFill = path; PathFills++; }
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void StrokePath(DrawingPath path, Color color, DrawingStrokeStyle style) { }
        internal bool PaintedRed;
        public void FillRectangle(Rect bounds, Color color) { if (color.Equals(Colors.Red)) PaintedRed = true; }
        public void FillEllipse(Rect bounds, Color color) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
        private sealed class State : IDrawingState { public static readonly State Instance = new(); public void Dispose() { } }
    }
}
