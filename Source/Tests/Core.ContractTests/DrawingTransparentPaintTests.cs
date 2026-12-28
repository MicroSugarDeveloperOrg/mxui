using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTransparentPaintTests
{
    [TestMethod]
    public void TransparentInkSkipsSubmissionButNotSmallAlphaOrComplexBrushes()
    {
        var context = new InkContext(); var bounds = new Rect(0, 0, 100, 40);
        var path = new DrawingPathBuilder().AddRoundedRectangle(bounds, new CornerRadius(6)).Build();
        void Paint(Brush brush)
        {
            DrawingBrushPainter.FillRectangle(context, bounds, brush);
            DrawingBrushPainter.FillRoundedRectangle(context, bounds, new CornerRadius(6), brush);
            DrawingBrushPainter.FillEllipse(context, bounds, brush);
            DrawingBrushPainter.FillPath(context, path, bounds, brush);
        }
        Paint(new SolidColorBrush(new Color(0, 255, 80, 40)));
        Assert.AreEqual(0, context.Ink);
        Paint(new SolidColorBrush(new Color(1, 255, 80, 40)));
        Assert.AreEqual(4, context.Ink, "Even the faintest nonzero ink must reach the backend.");
        Paint(new LinearGradientBrush(Point.Zero, new Point(1, 0),
            new[] { new GradientStop(0, Colors.Transparent), new GradientStop(1, Colors.Red) }));
        Assert.AreEqual(8, context.Ink, "One transparent gradient stop does not make the brush transparent.");
    }

    [TestMethod]
    public void TransparentChromeRetainsHitTestingChildPaintingAndThemeChanges()
    {
        using var scene = new DrawingScene();
        using var border = new DrawingBorder { Background = Brushes.Transparent, BorderBrush = Brushes.Transparent,
            BorderThickness = 1, CornerRadius = new CornerRadius(6) };
        using var child = new DrawingRectangle { Fill = Brushes.Red, Width = 20, Height = 20,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        scene.Children.Add(border); scene.Arrange(new Rect(0, 0, 100, 40));
        border.Child = child;
        border.Arrange(new Rect(0, 0, 100, 40)); child.Arrange(new Rect(10, 10, 20, 20));
        var context = new InkContext(); var surface = new Surface(context); var renderer = scene.CreateRenderer();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            renderer.Render(new RenderFrame(1, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(1, context.Ink, "Transparent chrome must not suppress a visible child.");
            Assert.IsTrue(context.PathClips > 0, "Transparent rounded backgrounds must retain child clipping.");
            var hit = scene.HitTest(new Point(child.LayoutRect.X + child.LayoutRect.Width / 2,
                child.LayoutRect.Y + child.LayoutRect.Height / 2));
            Assert.AreSame(child, hit, $"Transparent chrome must preserve its child's hit testing: border={border.LayoutRect}, child={child.LayoutRect}, hit={hit?.GetType().Name}.");
            border.Background = Brushes.Blue; border.BorderBrush = Brushes.Green;
            context.Ink = 0; renderer.Render(new RenderFrame(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(3, context.Ink, "Changing appearance must immediately restore background and border painting.");
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void TransparentTextKeepsLayoutAvailableForGeometryAndVisibleInk()
    {
        var context = new InkContext();
        using var layout = context.CreateTextLayout(new TextLayoutRequest("text", new FontDescriptor(), new Size(100, 40)));
        DrawingTextBrush.Draw(context, layout, Point.Zero, Brushes.Transparent);
        Assert.AreEqual(0, context.Ink); Assert.IsFalse(layout.IsDisposed);
        Assert.AreEqual(4, layout.Metrics.Lines[0].TextLength);
        DrawingTextBrush.Draw(context, layout, Point.Zero, Brushes.Blue);
        Assert.AreEqual(1, context.Ink);
    }

    private sealed class Surface(InkContext context) : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(100, 40), 200, 80, 2, 2, 1);
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw() => context;
    }
    private sealed class InkContext : ITextLayoutContext, IBrushDrawingContext, IRoundedRectangleDrawingContext, IPathClipDrawingContext, IDrawingSession
    {
        internal int Ink;
        internal int PathClips;
        public IDrawingContext Context => this;
        public void Dispose() { }
        private sealed class State : IDrawingState { public void Dispose() { } }
        private sealed class Layout(TextLayoutRequest request) : TextLayout(request,
            new TextLayoutMetrics(new Size(40, 20), new[] { new TextLineMetrics(0, 4, 0, 0, 40, 20, 16) }))
        { protected override void DisposeCore() { } }
        public TextLayout CreateTextLayout(TextLayoutRequest request) => new Layout(request);
        public void DrawTextLayout(TextLayout layout, Point origin, Color color) => Ink++;
        public IDrawingState Save() => new State();
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void ClipPath(DrawingPath path, DrawingFillRule rule = DrawingFillRule.NonZero) => PathClips++;
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule rule = DrawingFillRule.NonZero) => Ink++;
        public void StrokePath(IDrawingPath path, Color color, double width = 1) => Ink++;
        public void FillRectangle(Rect bounds, Color color) => Ink++;
        public void FillRectangle(Rect bounds, Brush brush) => Ink++;
        public void FillPath(DrawingPath path, Rect bounds, Brush brush, DrawingFillRule rule = DrawingFillRule.NonZero) => Ink++;
        public bool TryFillRoundedRectangle(Rect bounds, CornerRadius corners, Brush brush) { Ink++; return true; }
        public bool TryStrokeRoundedRectangle(Rect bounds, CornerRadius corners, Color color, double width) { Ink++; return true; }
        public void FillEllipse(Rect bounds, Color color) => Ink++;
        public void DrawLine(Point start, Point end, Color color, double width = 1) => Ink++;
    }
}
