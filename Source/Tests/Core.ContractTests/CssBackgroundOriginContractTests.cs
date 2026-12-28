using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class CssBackgroundOriginContractTests
{
    private IMxuiApplication? _previous;
    [TestInitialize] public void Isolate() { _previous = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!; }
    [TestCleanup] public void Restore() => MxuiApplication.SharedApplication = _previous!;
    private sealed class Fixture : IDisposable
    {
        internal readonly DrawingScene Scene = new(null) { FontSize = 10 };
        internal readonly DrawingBorder Target = new() { Theme = null, FontSize = 20, Width = 100, Height = 40 };
        internal Fixture() { Scene.Children.Add(Target); Scene.OnLoaded(); Layout(); }
        internal void Layout() { Target.Measure(400, 200); Target.Arrange(new(0, 0, 400, 200)); }
        internal void Advance(double milliseconds) => Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(milliseconds));
        internal IDisposable Attach(string css) => DrawingCssMotionContractTests.Compile(css).Attach(Target);
        internal Recording Paint() { var recording = new Recording(); if (Target.Background is { } brush) DrawingBrushPainter.FillRectangle(recording, new(0, 0, Target.LayoutRect.Width, Target.LayoutRect.Height), brush); return recording; }
        public void Dispose() => Scene.Dispose();
    }
    [TestMethod]
    public void BackgroundLonghandsMergeAndShorthandResetsAllComponentsWithLocalPriority()
    {
        using var f = new Fixture();
        using var styles = f.Attach("""
            DrawingBorder { background:linear-gradient(to right, red, blue) right 1em bottom 1rem / 40px 20px no-repeat white; }
            DrawingBorder.centered { background-position:center; background-color:green; }
            DrawingBorder.reset { background:gold; }
            """);
        var paint = f.Paint(); Assert.AreEqual(2, paint.Fills.Count);
        Assert.AreEqual(new Rect(40, 10, 40, 20), paint.Fills[1].Bounds);
        f.Target.StyleClasses.Add("centered"); Assert.AreEqual(new Rect(30, 10, 40, 20), f.Paint().Fills[1].Bounds);
        Assert.AreEqual(Colors.Green, ((SolidColorBrush)((DrawingLayeredBrush)f.Target.Background!).Layers[^1]).Color);
        f.Target.StyleClasses.Add("reset"); Assert.AreEqual(Brushes.Gold, f.Target.Background);
        Assert.IsNull(f.Target.BackgroundSize[0].Width); Assert.AreEqual(DrawingBrushRepeatMode.Repeat, f.Target.BackgroundRepeat[0].X);
        f.Target.StyleClasses.Remove("reset"); Assert.AreEqual(new Rect(30, 10, 40, 20), f.Paint().Fills[1].Bounds);
        f.Target.Background = Brushes.Purple; f.Target.StyleClasses.Clear(); Assert.AreEqual(Brushes.Purple, f.Target.Background);
        f.Target.ClearValue(DrawingElement.BackgroundProperty); Assert.AreEqual(new Rect(40, 10, 40, 20), f.Paint().Fills[1].Bounds);
    }
    [TestMethod]
    public void LonghandBeforeShorthandResetsAndLonghandAfterShorthandWins()
    {
        using var f = new Fixture();
        using var before = f.Attach("DrawingBorder { background-size:20px; background-repeat:no-repeat; background-position:right; background:linear-gradient(red, blue); }");
        Assert.IsNull(f.Target.BackgroundSize[0].Width); Assert.AreEqual(0d, f.Target.BackgroundPosition[0].X.Resolve(100));
        using var after = f.Attach("DrawingBorder { background:linear-gradient(red, blue); background-size:20px 10px; background-repeat:no-repeat; background-position:right bottom; }");
        Assert.AreEqual(new Rect(80, 30, 20, 10), f.Paint().Fills.Single().Bounds);
    }
    [TestMethod]
    public void RepeatedBackgroundDeclarationsUseTheLastDeclarationWithoutChangingOtherLonghands()
    {
        using var f = new Fixture(); using var styles = f.Attach("DrawingBorder { background:red; background-size:5px; background:linear-gradient(red,blue); background-size:10px; background-size:20px 10px; background-repeat:repeat; background-repeat:no-repeat; }");
        Assert.AreEqual(new Rect(0,0,20,10), f.Paint().Fills.Single().Bounds);
    }
    [TestMethod]
    [DataRow("repeat", 12)] [DataRow("repeat-x", 3)] [DataRow("repeat-y", 4)]
    [DataRow("space no-repeat", 2)] [DataRow("round no-repeat", 3)] [DataRow("no-repeat", 1)]
    public void RepeatSpaceRoundAndAxisAliasesUseVisibleTiles(string repeat, int count)
    {
        using var f = new Fixture(); using var styles = f.Attach("DrawingBorder { background:linear-gradient(red,blue); background-size:40px 10px; background-repeat:" + repeat + "; }");
        var fills = f.Paint().Fills; Assert.AreEqual(count, fills.Count);
        if (repeat == "space no-repeat") Assert.AreEqual(60d, fills[1].Bounds.X);
        if (repeat == "round no-repeat") Assert.AreEqual(100d / 3, fills[0].Bounds.Width, 1e-8);
    }
    [TestMethod]
    public void ShortListsCycleAcrossNoneLayersAndPreserveFrontToBackPaintOrder()
    {
        using var f = new Fixture(); using var styles = f.Attach("""
            DrawingBorder { background-image:linear-gradient(red,red), none, linear-gradient(blue,blue);
                background-size:20px 10px, 30px 15px; background-position:left top,right bottom; background-repeat:no-repeat; }
            """);
        var fills = f.Paint().Fills;
        Assert.AreEqual(new Rect(0, 0, 20, 10), fills[0].Bounds);
        Assert.AreEqual(Colors.Blue, ((LinearGradientBrush)fills[0].Brush).GradientStops[0].Color);
        Assert.AreEqual(Colors.Red, ((LinearGradientBrush)fills[^1].Brush).GradientStops[0].Color);
        Assert.AreEqual(new Rect(0, 0, 20, 10), fills[^1].Bounds);
    }
    [TestMethod]
    public void PositionAndSizeFontLengthsFollowRootFontAndResizeWithoutChangingGradientSpace()
    {
        using var f = new Fixture(); var styles = f.Attach("DrawingBorder { background:linear-gradient(45deg,red 0px,blue 20px); background-size:calc(50% - 1em) 1rem; background-position:100% 100%; background-repeat:no-repeat; }");
        Assert.AreEqual(new Rect(70, 30, 30, 10), f.Paint().Fills.Single().Bounds);
        f.Scene.FontSize = 15; f.Target.FontSize = 30; f.Target.Width = 200; f.Layout();
        var fill = f.Paint().Fills.Single(); Assert.AreEqual(new Rect(130, 25, 70, 15), fill.Bounds);
        var gradient = (LinearGradientBrush)fill.Brush;
        Assert.AreEqual(20 / ((70 + 15) / Math.Sqrt(2)), gradient.GradientStops.First(stop => stop.Color == Colors.Blue).Offset, 1e-7, "Pixel stops resolve against tile geometry, not the host box.");
        styles.Dispose(); Assert.IsNull(f.Target.Background); Assert.IsNull(f.Target.BackgroundSize[0].Width);
    }
    [TestMethod]
    public void ZeroBackgroundSizePaintsNothingAndTinyTileBudgetsFailBeforeIteration()
    {
        using var f = new Fixture();
        using var zero = f.Attach("DrawingBorder { background:linear-gradient(red,blue) 0 0 / 0px 10px; }");
        Assert.AreEqual(0, f.Paint().Fills.Count);
        using var tiny = f.Attach("DrawingBorder { background-size:.0001px .0001px; }");
        Assert.ThrowsExactly<InvalidOperationException>(() => f.Paint());
    }
    [TestMethod]
    public void DecodedImageResourcesKeepIntrinsicRatioCoverContainAndRoundAutoAxis()
    {
        using var f = new Fixture();
        f.Target.Resources["tile"] = new DrawingImageBrush(DrawingImage.FromRgba32(20, 10, new byte[800]));
        using var styles = f.Attach("DrawingBorder { background-image:resource(tile); background-size:contain; background-position:center; background-repeat:no-repeat; }");
        Assert.IsNotNull(f.Target.Background);
        // Geometry is shared by immediate drawing and compiled gradient tile sizing.
        var source = (DrawingImageBrush)f.Target.Resources["tile"]!;
        Assert.AreEqual(new Size(80, 40), DrawingBrushGeometry.TileSize(new(100,40), new(null,null,DrawingBrushSizeMode.Contain), default, source));
        Assert.AreEqual(new Size(100,50), DrawingBrushGeometry.TileSize(new(100,40), new(null,null,DrawingBrushSizeMode.Cover), default, source));
        Assert.AreEqual(new Size(100d/3,50d/3), DrawingBrushGeometry.TileSize(new(100,40), new(new DrawingLength(40),null), new(DrawingBrushRepeatMode.Round, DrawingBrushRepeatMode.NoRepeat), source));
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference RetirePage(DrawingScene scene)
    {
        var page = new DrawingBorder { Theme = null, Width = 100, Height = 40 };
        page.Styles.Add(DrawingCssMotionContractTests.Compile("""
            @keyframes pivot { to { transform-origin:calc(100% + 1em) 1rem; } }
            DrawingBorder { background:linear-gradient(red,blue) right 1em bottom 1rem / 2em 1rem no-repeat;
                animation:pivot 1s linear infinite; }
            """));
        scene.Content = page; page.Measure(400,200); page.Arrange(new(0,0,400,200)); scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(500));
        var weak = new WeakReference(page); scene.Content = new DrawingPanel(); return weak;
    }
    [TestMethod]
    public void BackgroundAndOriginObserversAreCollectedAfterOrdinaryPageReplacement()
    {
        using var scene = new DrawingScene(null); scene.OnLoaded(); var weak = RetirePage(scene);
        for (var i=0; i<3 && weak.IsAlive; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(weak.IsAlive); scene.FontSize = 30; GC.KeepAlive(scene);
    }
    [TestMethod]
    public void OriginSupportsKeywordsMixedAxesAndRelativeFontsAndWithdraws()
    {
        using var f = new Fixture(); var styles = f.Attach("DrawingBorder { transform-origin:calc(50% + 1em) calc(100% - 1rem); }");
        Assert.AreEqual(new Point(70, 30), f.Target.RenderTransformOrigin.ToPixels(new(100, 40)));
        f.Target.Width = 200; f.Target.FontSize = 30; f.Scene.FontSize = 20; f.Layout();
        Assert.AreEqual(new Point(130, 20), f.Target.RenderTransformOrigin.ToPixels(new(200, 40)));
        f.Target.RenderTransformOrigin = RelativePoint.Center; f.Target.Width = 100; f.Layout();
        Assert.AreEqual(new Point(50, 20), f.Target.RenderTransformOrigin.ToPixels(new(100, 40)));
        f.Target.ClearValue(DrawingElement.RenderTransformOriginProperty); Assert.AreEqual(80d, f.Target.RenderTransformOrigin.X);
        styles.Dispose(); Assert.AreEqual(RelativePoint.TopLeft, f.Target.RenderTransformOrigin);
    }
    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void OriginAnimationAndTransitionsRetainPhaseAndObserveResizeFontsAndGlobalPolicy(bool keyframes)
    {
        using var f = new Fixture();
        using var styles = f.Attach(keyframes ? """
            @keyframes pivot { from { transform-origin:0% 0%; } to { transform-origin:calc(100% + 1em) 1rem; } }
            DrawingBorder { animation:pivot 1s linear forwards; }
            """ : "DrawingBorder { transform-origin:0% 0%; transition:transform-origin 1s linear; } DrawingBorder.active { transform-origin:calc(100% + 1em) 1rem; }");
        if (!keyframes) f.Target.StyleClasses.Add("active");
        f.Advance(500); Assert.AreEqual(new Point(60, 5), f.Target.RenderTransformOrigin.ToPixels(new(100, 40)));
        f.Target.Width = 200; f.Target.FontSize = 30; f.Scene.FontSize = 20; f.Layout();
        Assert.AreEqual(new Point(115, 10), f.Target.RenderTransformOrigin.ToPixels(new(200, 40)));
        f.Scene.AnimationsEnabled = false; Assert.AreEqual(230d, f.Target.RenderTransformOrigin.X);
    }
    [TestMethod]
    [DataRow(DrawingAnimationMode.Shared)]
    [DataRow(DrawingAnimationMode.Auto)]
    [DataRow(DrawingAnimationMode.IndependentRequired)]
    public void RelativeOriginRespectsTheMergedAnimationSchedulingPolicy(DrawingAnimationMode mode)
    {
        using var f = new Fixture(); DrawingComposition.SetAnimationMode(f.Target, mode);
        using var styles = f.Attach("""
            @keyframes pivot { from { transform-origin:0% 0%; } to { transform-origin:calc(100% + 1em) 1rem; } }
            DrawingBorder { transform-origin:0% 0%; animation:pivot 1s linear forwards; }
            """);
        f.Advance(500);
        if (mode == DrawingAnimationMode.IndependentRequired)
        {
            Assert.AreEqual(0d, f.Target.RenderTransformOrigin.X);
            Assert.AreNotEqual(ValueSource.Animation, f.Target.GetValueSource(DrawingElement.RenderTransformOriginProperty),
                "A context-dependent origin must not silently acquire shared playback in strict independent mode.");
        }
        else
        {
            Assert.AreEqual(new Point(60, 5), f.Target.RenderTransformOrigin.ToPixels(new(100, 40)));
            Assert.AreEqual(ValueSource.Animation, f.Target.GetValueSource(DrawingElement.RenderTransformOriginProperty));
        }
    }
    [TestMethod]
    [DataRow("background-position:left right")]
    [DataRow("background-size:-1em 20px")]
    [DataRow("background-size:cover 20px")]
    [DataRow("background-repeat:repeat-x round")]
    [DataRow("background:linear-gradient(red,blue) / 20px")]
    [DataRow("background:linear-gradient(red,blue) left /")]
    [DataRow("transform-origin:right 2em bottom 1em")]
    [DataRow("transform-origin:center center 1em")]
    public void InvalidDeclarationsFailAtBuildTime(string declaration)
    { Assert.AreNotEqual(0, BuiltInCompilerMetadataContractTests.Compile("DrawingBorder { " + declaration + "; }", extension: ".mxcss").Code); }
    private sealed class Recording : IDrawingContext, IBrushDrawingContext, IPathClipDrawingContext
    {
        internal List<(Rect Bounds, Brush Brush)> Fills { get; } = new();
        public IDrawingState Save() => new State();
        public void ClipPath(DrawingPath path, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void FillRectangle(Rect bounds, Brush brush) => Fills.Add((bounds, brush));
        public void FillPath(DrawingPath path, Rect bounds, Brush brush, DrawingFillRule fillRule = DrawingFillRule.NonZero) => Fills.Add((bounds, brush));
        public void FillRectangle(Rect bounds, Color color) => Fills.Add((bounds, new SolidColorBrush(color)));
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void FillEllipse(Rect bounds, Color color) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
        private sealed class State : IDrawingState { public void Dispose() { } }
    }
}
