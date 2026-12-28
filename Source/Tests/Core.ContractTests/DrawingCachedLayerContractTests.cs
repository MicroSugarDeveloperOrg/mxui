using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingCachedLayerContractTests
{
    [TestMethod]
    [DataRow(35d)]
    [DataRow(-35d)]
    public void ProjectedCacheKeepsFullSourceBoundsWhileAnglesReuseItsContent(double angle)
    {
        using var scene = new DrawingScene();
        var flip = new Rotate3DTransform { AngleY = angle, Depth = 400 };
        using var card = new DrawingBorder
        {
            Width = 200, Height = 110, Background = new SolidColorBrush(Colors.Red),
            CacheMode = new BitmapCache(), RenderTransformSource = flip,
            RenderTransformOrigin = RelativePoint.Center,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
        };
        scene.Arrange(new Rect(0, 0, 400, 200)); scene.Children.Add(card); scene.OnLoaded();
        var surface = new Surface(); var renderer = scene.CreateRenderer();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        card.Arrange(new Rect(0, 0, 200, 110));
        try
        {
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(new Rect(0, 0, 200, 110), surface.Context.RecordedBounds,
                "The retained bitmap must capture the full local source before perspective changes its extent.");
            var fills = surface.Context.Fills;
            flip.AngleY = -angle;
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(new Rect(0, 0, 200, 110), surface.Context.ReplayBounds);
            Assert.AreEqual(1, surface.Context.Records);
            Assert.AreEqual(1, surface.Context.Hits);
            Assert.AreEqual(fills, surface.Context.Fills, "Changing only the projection reuses the source pixels.");
            Assert.AreEqual(0, surface.Context.Depth);
        }
        finally { renderer.Detach(); scene.OnUnloaded(); }
    }

    private sealed class Surface : IRenderSurface, IDrawingSurfaceFeature
    {
        internal readonly Context Context = new();
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(400, 200), 400, 200, 1, 0);
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw() => new Session(this);
        private sealed class Session(Surface surface) : IDrawingSession
        { public IDrawingContext Context => surface.Context; public void Dispose() { } }
    }
    private sealed class Context : ICachedLayerDrawingContext, IProjectiveDrawingContext
    {
        internal Rect RecordedBounds, ReplayBounds;
        internal int Records, Hits, Fills, Depth;
        private EffectLayerKey _key;
        public bool TryDrawCachedLayer(EffectLayerKey key, Rect bounds, double renderAtScale)
        {
            ReplayBounds = bounds;
            if (key.Element != _key.Element || key.Epoch != _key.Epoch || key.Slot != _key.Slot) return false;
            Hits++; return true;
        }
        public IDrawingState PushCachedLayer(EffectLayerKey key, Rect bounds, double renderAtScale, long budgetBytes)
        { _key = key; RecordedBounds = bounds; Records++; return Save(); }
        public IDrawingState PushProjection(DrawingProjectiveTransform transform, Rect? sourceBounds, long budgetBytes, EffectLayerKey key) => Save();
        public IDrawingState Save() { Depth++; return new State(this); }
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void FillRectangle(Rect bounds, Color color) => Fills++;
        public void FillEllipse(Rect bounds, Color color) { }
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
        private sealed class State(Context owner) : IDrawingState { public void Dispose() => owner.Depth--; }
    }
}
