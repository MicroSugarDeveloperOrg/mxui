using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingScrollPerformanceContractTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(12)]
    [DataRow(1000)]
    public void OrdinaryScrollMovesValidContentWithoutRelayingOutItsChildrenAndPaintsOnlyViewport(int count)
    {
        using var scene = new DrawingScene(null);
        using var viewer = new DrawingScrollViewer();
        using var content = new CountingStack();
        var rows = Enumerable.Range(0, count).Select(_ => new PaintRow()).ToArray();
        var surface = new Surface(); var renderer = scene.CreateRenderer();
        try
        {
            foreach (var row in rows) content.Children.Add(row);
            viewer.Content = content; scene.Children.Add(viewer);
            renderer.Attach(surface); renderer.Resize(surface.Info);
            viewer.Arrange(new Rect(10, 20, 200, 96));
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); scene.UpdateLayout();
            var measures = content.Measures; var arranges = content.Arranges;
            var childMeasures = rows.Sum(row => row.Measures);
            var notifications = 0; viewer.ScrollChanged += (_, _) => notifications++;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (var index = 0; index < 100; index++)
            {
                surface.Draws = 0;
                viewer.ScrollTo(index % 2 == 0 ? 25 : 49);
                Assert.AreEqual(-viewer.VerticalOffset, content.LayoutRect.Y);
                renderer.Render(new(index + 2, TimeSpan.Zero, TimeSpan.Zero));
                Assert.AreEqual(5, surface.Draws, "Only the partially/fully visible rows may emit ink, even in a full surface frame.");
            }
            watch.Stop();
            Assert.AreEqual(measures, content.Measures);
            Assert.AreEqual(arranges, content.Arranges);
            Assert.AreEqual(childMeasures, rows.Sum(row => row.Measures));
            Assert.AreEqual(100, notifications, "Offsets and public scroll notifications remain synchronous.");
            rows[^1].Height = 30; viewer.ScrollTo(73);
            Assert.IsTrue(content.Arranges > arranges, "A real child invalidation must not be hidden by translation reuse.");
            viewer.ScrollTo(1000000); scene.UpdateLayout();
            Assert.AreEqual(viewer.ScrollableExtent, viewer.VerticalOffset);
            TestContext.WriteLine($"{count} ordinary rows, 100 offset changes/full fake frames={watch.Elapsed.TotalMilliseconds:F2}ms; 5 visible row draws/frame, zero retained child measures/arranges. Work-bound check, not browser FPS.");
        }
        finally
        {
            renderer.Detach();
            foreach (var row in rows) row.Dispose();
        }
    }

    [TestMethod]
    public void TranslationPublishesGeometryAndPreservesReentrantArrangeInvalidation()
    {
        using var element = new CountingStack();
        element.Arrange(new Rect(0, 0, 100, 40));
        var invalidated = false;
        element.Invalidated += (_, _) =>
        {
            if (invalidated) return;
            invalidated = true;
            Assert.AreEqual(20d, element.LayoutRect.X);
            element.InvalidateArrange();
        };
        var arranges = element.Arranges;
        element.Arrange(new Rect(20, 5, 100, 40));
        Assert.AreEqual(arranges, element.Arranges);
        element.UpdateLayout();
        Assert.AreEqual(arranges + 1, element.Arranges);
        Assert.AreEqual(new Rect(20, 5, 100, 40), element.LayoutRect);
    }

    private sealed class CountingStack : DrawingStack
    {
        public int Measures, Arranges;
        protected override Size MeasureOverride(Size constraint) { Measures++; return base.MeasureOverride(constraint); }
        protected override void ArrangeOverride(Size size) { Arranges++; base.ArrangeOverride(size); }
    }
    private sealed class PaintRow : DrawingElement
    {
        public int Measures;
        public PaintRow() { Height = 24; }
        protected override Size MeasureOverride(Size constraint) { Measures++; return new Size(200, Height); }
        protected override void OnDraw(IDrawingContext context) => context.FillRectangle(new Rect(0, 0, 200, Height), Colors.Blue);
    }
    private sealed class Surface : IRenderSurface, IDrawingSurfaceFeature, IDrawingContext
    {
        public int Draws;
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(400, 400), 400, 400, 1, 0);
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw() => new Session(this);
        public IDrawingState Save() => new State();
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void FillRectangle(Rect bounds, Color color) => Draws++;
        public void FillEllipse(Rect bounds, Color color) { }
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
        private sealed class State : IDrawingState { public void Dispose() { } }
        private sealed class Session(Surface owner) : IDrawingSession
        { public IDrawingContext Context => owner; public void Dispose() { } }
    }
}
