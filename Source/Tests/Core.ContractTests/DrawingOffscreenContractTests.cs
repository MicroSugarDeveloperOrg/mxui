using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed partial class DrawingOffscreenContractTests
{
    [TestMethod]
    public void HeadlessPainterUsesIndependentAxisScalesAndTransparentCeilPadding()
    {
        var backend = TestSnapshots.Create();
        var options = new DrawingSnapshotOptions(new Size(3.2, 2.2), 2, 3);
        var renderer = new DrawingRenderer((context, info, _) => context.FillRectangle(new Rect(info.LogicalSize), Colors.Red));
        var image = DrawingOffscreenRenderer.Render(renderer, backend, options);
        Assert.AreEqual(7, image.PixelWidth); Assert.AreEqual(7, image.PixelHeight);
        var pixels = image.CopyRgba32Pixels(); Assert.AreEqual(255, pixels[3]);
        // Ceil padding must not stretch logical pixels to fit the bitmap.
        Assert.IsTrue(pixels[(6 * 7 + 6) * 4 + 3] < 255);
    }
    [TestMethod]
    public void HeadlessSceneKeepsDataAndThemeAfterExport()
    {
        using var scene = new DrawingScene(null); using var theme = AntDesignStyles.Attach(scene);
        var button = new DrawingButton { Content = "Export", Width = 80, Height = 32 };
        scene.Children.Add(button);
        var backend = TestSnapshots.Create(); var options = new DrawingSnapshotOptions(new Size(100, 40), 2, 2);
        var image = scene.RenderToImage(backend, options);
        Assert.AreEqual(200, image.PixelWidth); Assert.AreEqual(80, image.PixelHeight);
        Assert.IsTrue(image.CopyRgba32Pixels().Where((_, i) => i % 4 == 3).Any(alpha => alpha > 0));
        Assert.IsFalse(scene.IsDisposed); Assert.IsFalse(button.IsDisposed); Assert.AreEqual("Export", button.Content);
        Assert.IsTrue(scene.TryFindResource("antd.primary", out _));
        Assert.AreEqual(200, scene.RenderToImage(backend, options).PixelWidth);
    }
    [TestMethod]
    public void LiveTextCapturePreservesLayoutAndTheNextWindowFrame()
    {
        using var scene = new DrawingScene(null);
        using var label = new DrawingTextBlock { Text = "Snapshot text", Foreground = Brushes.Red, Width = 150, Height = 40 };
        scene.Content = label;
        var backend = TestSnapshots.Create();
        var surface = new RasterSurface(new RenderSurfaceInfo(new Size(160, 48), 160, 48, 1, 7));
        var renderer = scene.CreateRenderer();
        renderer.Attach(surface);
        renderer.Resize(surface.Info);
        scene.Measure(160, 48);
        scene.Arrange(new Rect(0, 0, 160, 48));
        try
        {
            byte[] ink = [];
            // Keep one layout owner for all live frames. Each frame occupies a fresh band.
            var frames = TestSnapshots.Capture(160, 48 * 3, context =>
            {
                surface.Live = context;
                surface.Render(renderer, new(1, TimeSpan.Zero, TimeSpan.Zero));
                surface.Render(renderer, new(2, TimeSpan.Zero, TimeSpan.Zero));
                var bounds = label.LayoutRect;
                var focus = scene.FocusedElement;
                var dirty = scene.HasPendingDamage;
                var damage = scene.PendingDamage;
                const System.Reflection.BindingFlags fields = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var generation = renderer.GetType().GetField("_preparationTreeVersion", fields)!;
                var version = generation.GetValue(renderer);
                var slot = typeof(DrawingTextBlock).GetField("_layout", fields)!;
                var retained = (TextLayout)slot.GetValue(label)!;
                Assert.IsFalse(retained.IsDisposed);
                bool Dirty() => (bool)typeof(DrawingScene).GetField("_preparationDirty", fields)!.GetValue(scene)!;
                var preparation = Dirty();
                var measure = label.IsMeasureValid;
                var prepared = label.IsPreparedClean;
                var requests = 0;
                scene.Compositor!.FrameRequested += (_, _) => requests++;
                var captured = scene.CaptureToImage(backend, new Rect(0, 0, 160, 48), 1, 1);
                ink = captured.CopyRgba32Pixels();
                Assert.AreEqual(preparation, Dirty(), $"layout={bounds}, prepared={prepared}, captured={ink.Max()}");
                Assert.IsTrue(ink.Where((_, i) => i % 4 == 3).Any(alpha => alpha > 0));
                Assert.AreEqual(bounds, label.LayoutRect);
                Assert.AreSame(focus, scene.FocusedElement);
                Assert.AreEqual(dirty, scene.HasPendingDamage);
                Assert.AreEqual(damage, scene.PendingDamage);
                Assert.AreEqual(version, generation.GetValue(renderer));
                Assert.AreSame(retained, slot.GetValue(label));
                Assert.IsFalse(retained.IsDisposed);
                Assert.AreEqual(measure, label.IsMeasureValid);
                Assert.AreEqual(prepared, label.IsPreparedClean);
                Assert.AreEqual(0, requests);
                Assert.AreEqual(2, surface.Submissions);
                surface.Render(renderer, new(3, TimeSpan.Zero, TimeSpan.Zero));
            }).CopyRgba32Pixels();
            var before = frames[ink.Length..(2 * ink.Length)];
            CollectionAssert.AreEqual(before, ink);
            CollectionAssert.AreEqual(before, frames[(2 * ink.Length)..]);
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void LiveCaptureDoesNotResizeDetachOrAdvanceTheHost()
    {
        using var scene = new DrawingScene(null) { Background = Brushes.Red };
        var backend = TestSnapshots.Create();
        var surface = new RasterSurface(new RenderSurfaceInfo(new Size(60, 40), 60, 40, 1, 7));
        var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            surface.Render(renderer, new(1, TimeSpan.Zero, TimeSpan.Zero));
            var layout = scene.LayoutRect; var oldInfo = scene.SurfaceInfo; var submissions = surface.Submissions;
            var image = scene.CaptureToImage(backend, new Rect(5, 6, 10, 12), 2, 3);
            Assert.AreEqual(20, image.PixelWidth); Assert.AreEqual(36, image.PixelHeight);
            Assert.AreEqual(layout, scene.LayoutRect); Assert.AreSame(oldInfo, scene.SurfaceInfo);
            Assert.AreEqual(submissions, surface.Submissions);
            Assert.ThrowsExactly<InvalidOperationException>(() => scene.RenderToImage(backend, new(new Size(1, 1))));
            surface.Render(renderer, new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(submissions + 1, surface.Submissions);
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void CustomControlKeepsItsCachedTextWhileACaptureUsesItsOwnLayout()
    {
        var label = new CachingLabel(); using var scene = new DrawingScene(null) { Content = label };
        var surface = new RasterSurface(new RenderSurfaceInfo(new Size(160, 48), 160, 48, 1, 7));
        var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        scene.Measure(160, 48); scene.Arrange(new Rect(0, 0, 160, 48));
        try
        {
            TestSnapshots.Capture(160, 96, context =>
            {
                surface.Live = context;
                surface.Render(renderer, new(1, TimeSpan.Zero, TimeSpan.Zero));
                var cached = label.Drawn; Assert.IsNotNull(cached); Assert.IsFalse(label.Capturing);
                scene.CaptureToImage(TestSnapshots.Create(), new Rect(0, 0, 160, 48), 2, 2);
                Assert.IsTrue(label.Capturing); Assert.AreNotSame(cached, label.Drawn);
                Assert.IsTrue(label.Drawn!.IsDisposed); Assert.IsFalse(cached.IsDisposed);
                label.InvalidateVisual(); surface.Render(renderer, new(2, TimeSpan.Zero, TimeSpan.Zero));
                Assert.IsFalse(label.Capturing); Assert.AreSame(cached, label.Drawn);
            });
        }
        finally { renderer.Detach(); label.Release(); }
    }
    private sealed class CachingLabel : DrawingElement
    {
        private TextLayout? _cached;
        public TextLayout? Drawn; public bool Capturing;
        public void Release() => _cached?.Dispose();
        protected override void OnDraw(IDrawingContext context)
        {
            var text = (ITextLayoutContext)context; var request = new TextLayoutRequest("Mxui");
            Capturing = DrawingSnapshotText.IsCapturing(text);
            Drawn = DrawingSnapshotText.TryGetLayout(text, request, out var layout) ? layout : _cached ??= text.CreateTextLayout(request);
            text.DrawTextLayout(Drawn, new Point(0, 0), Colors.Black);
        }
    }
    [TestMethod]
    public void FailingCaptureDetachesAndAllowsASecondExport()
    {
        var failing = true;
        var renderer = new DrawingRenderer((context, _, _) => { if (failing) throw new IOException("paint failed"); context.FillRectangle(new Rect(0, 0, 1, 1), Colors.Red); });
        var backend = TestSnapshots.Create(); var options = new DrawingSnapshotOptions(new Size(2, 2));
        Assert.ThrowsExactly<IOException>(() => DrawingOffscreenRenderer.Render(renderer, backend, options));
        failing = false; Assert.AreEqual(2, DrawingOffscreenRenderer.Render(renderer, backend, options).PixelWidth);
    }
    [TestMethod]
    public void PixelBudgetsAndInvalidDimensionsAreRejected()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingSnapshotOptions(new Size(100, 100), maximumPixelBytes: 100));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingSnapshotOptions(new Size(double.MaxValue, 1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingSnapshotOptions(new Size(0, 1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingSnapshotOptions(new Size(1, 1), double.NaN));
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingSnapshotOptions(new Size(50000, 50000), maximumPixelBytes: long.MaxValue));
        TestSnapshots.RequireBackend();
        Assert.ThrowsExactly<InvalidOperationException>(() => TestSnapshots.Create(4).Capture(new(new Size(2, 2), 2, 2, 1, 0), _ => { }));
    }
    private sealed class RasterSurface(RenderSurfaceInfo info) : IRenderSurface, IDrawingSurfaceFeature
    {
        public int Submissions;
        public byte[] Pixels = [];
        public bool IsAvailable => true; public RenderSurfaceInfo Info => info;
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => typeof(TFeature) == typeof(IDrawingSurfaceFeature) ? (TFeature)(object)this : null;
        internal IDrawingContext? Live;
        private IDrawingContext? _context;
        public void Render(IRenderSurfaceRenderer renderer, RenderFrame frame)
        {
            if (Live is { } live)
            {
                using var state = live.Save();
                live.ConcatTransform(DrawingTransform.Translation(0, Submissions * info.PixelHeight));
                live.ClipRectangle(new Rect(info.LogicalSize));
                _context = live;
                try { renderer.Render(frame); }
                finally { _context = null; }
                return;
            }
            var previous = Submissions;
            var image = TestSnapshots.Create().Capture(info, context =>
            {
                _context = context;
                try { renderer.Render(frame); }
                finally { _context = null; }
            });
            if (Submissions != previous) Pixels = image.CopyRgba32Pixels();
        }
        public IDrawingSession BeginDraw() => new SnapshotSession(_context!, () => Submissions++);
    }
}
