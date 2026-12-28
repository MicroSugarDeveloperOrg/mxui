using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class GlassSurfaceTests
{
    private sealed class Probe : IGlassEvaluator
    {
        public readonly List<GlassSample> Samples = new();
        public DisplacementSample Evaluate(in GlassSample sample)
        {
            Samples.Add(sample);
            return sample.DefaultSample;
        }
    }

    [TestMethod]
    public void EllipticalCornersAndOpposingArcsUseNearestBoundary()
    {
        var probe = new Probe();
        using var glass = new GlassSurface { Evaluator = probe, RefractionStrength = 1,
            CornerRadius = new(30, 10, 6, 4, 6, 14, 6, 2) };
        glass.GetMap(new Rect(0, 0, 40, 20), 1);
        foreach (var sample in probe.Samples)
        {
            var x = sample.Position.X;
            var y = sample.Position.Y;
            // Independent support-line oracle sampled every 0.05 degree.
            double expected = double.PositiveInfinity;
            for (int i = 0; i < 7200; i++)
            {
                double a = i * Math.PI / 3600;
                double u = Math.Cos(a), v = Math.Sin(a);
                var (rx, ry) = u > 0 ? (v > 0 ? (6, 6) : (10, 14)) : (v > 0 ? (4, 2) : (30, 6));
                double cx = u > 0 ? 40 - rx : rx, cy = v > 0 ? 20 - ry : ry;
                var gap = (cx - x) * u + (cy - y) * v + Math.Sqrt(rx * rx * u * u + ry * ry * v * v);
                expected = Math.Min(expected, gap);
            }
            Assert.AreEqual(expected, sample.Distance, .00002, sample.Position.ToString());
        }
    }

    private sealed class Stripes : DrawingBorder
    {
        public int Paints { get; private set; }
        protected override void OnDraw(IDrawingContext context)
        {
            Paints++;
            context.FillRectangle(new Rect(0, 0, 32, 32), Colors.Black);
            context.FillRectangle(new Rect(32, 0, 96, 32), Colors.White);
        }
    }

    // Use the same backend to exercise both the layer path and the reduced-resolution
    // independent snapshot path, without introducing a platform-dependent test runner.
    private sealed class SoftwareTarget : IDrawingSnapshotFeature
    {
        private readonly IDrawingSnapshotFeature _backend = TestSnapshots.Create();
        public int Captures { get; private set; }
        public DrawingImage Capture(RenderSurfaceInfo info, Action<IDrawingContext> painter) =>
            _backend.Capture(info, target => painter(new SoftwareContext(target, this)));

        private sealed class SoftwareContext(IDrawingContext target, SoftwareTarget owner)
            : IDrawingContext, IBackdropSnapshotContext, IDrawingSnapshotFeature
        {
            public IDrawingSnapshotFeature BackdropSnapshot => this;
            public DrawingImage Capture(RenderSurfaceInfo info, Action<IDrawingContext> painter)
            {
                owner.Captures++;
                return owner._backend.Capture(info, painter);
            }
            public IDrawingState Save() => target.Save();
            public void ConcatTransform(DrawingTransform transform) => target.ConcatTransform(transform);
            public void ClipRectangle(Rect bounds) => target.ClipRectangle(bounds);
            public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule) => target.FillPath(path, color, fillRule);
            public void StrokePath(IDrawingPath path, Color color, double width) => target.StrokePath(path, color, width);
            public void FillRectangle(Rect bounds, Color color) => target.FillRectangle(bounds, color);
            public void FillEllipse(Rect bounds, Color color) => target.FillEllipse(bounds, color);
            public void DrawLine(Point start, Point end, Color color, double width) => target.DrawLine(start, end, color, width);
            public void DrawImage(DrawingImage image, Rect source, Rect destination) =>
                ((IImageDrawingContext)target).DrawImage(image, source, destination);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void BlurSamplesEarlierContentOnlyWhenEnabled(bool software)
    {
        using var scene = new DrawingScene(null);
        var stripes = new Stripes();
        var glass = new GlassSurface { BlurSigma = 4 };
        var foreground = new DrawingBorder { Background = Brushes.Red, Width = 4, Height = 4, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var grid = new DrawingGrid();
        grid.Children.Add(stripes);
        grid.Children.Add(glass);
        grid.Children.Add(foreground);
        scene.Children.Add(grid);
        var snapshot = new SoftwareTarget();
        IDrawingSnapshotFeature backend = software ? snapshot : TestSnapshots.Create();
        byte[] Render() => scene.RenderToImage(backend, new(new Size(64, 32))).CopyRgba32Pixels();
        int At(int x, int y) => (64 * y + x) * 4;
        var off = Render();
        Assert.AreEqual(off[At(8, 8)], off[At(56, 8)]);
        Assert.AreEqual(1, stripes.Paints);
        glass.IsGlassEnabled = true;
        var on = Render();
        Assert.IsTrue(on[At(8, 8)] < on[At(31, 8)] && on[At(31, 8)] < on[At(56, 8)]);
        Assert.AreEqual(255, on[At(32, 16)]);
        Assert.AreEqual(0, on[At(32, 16) + 1]);
        if (software)
        {
            Assert.AreEqual(1, snapshot.Captures);
            CollectionAssert.AreEqual(on, Render());
            Assert.AreEqual(1, snapshot.Captures, "An unchanged frame should reuse the backdrop.");
            foreground.Background = Brushes.Blue;
            var changed = Render();
            Assert.AreEqual(255, changed[At(32, 16) + 2]);
            Assert.AreEqual(1, snapshot.Captures, "Repainting foreground content does not change the sampled scene.");
            foreground.Background = Brushes.Red;
        }
        scene.EffectsEnabled = false;
        var before = stripes.Paints;
        CollectionAssert.AreEqual(off, Render());
        Assert.AreEqual(before + 1, stripes.Paints);
        scene.EffectsEnabled = true;
        CollectionAssert.AreEqual(on, Render());
        glass.IsGlassEnabled = false;
        before = stripes.Paints;
        CollectionAssert.AreEqual(off, Render());
        Assert.AreEqual(before + 1, stripes.Paints);
        Assert.AreEqual(software ? 2 : 0, snapshot.Captures);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RefractionMovesBackdropEdgeAndKeepsForegroundInPlace(bool software)
    {
        using var scene = new DrawingScene(null);
        var glass = new GlassSurface
        {
            IsGlassEnabled = true, BlurSigma = 1, TintColor = Colors.Transparent,
            Child = new DrawingBorder
            {
                Background = Brushes.Red, Width = 4, Height = 4,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            }
        };
        var layers = new DrawingGrid();
        layers.Children.Add(new Stripes());
        layers.Children.Add(glass);
        scene.Children.Add(layers);
        var snapshot = new SoftwareTarget();
        IDrawingSnapshotFeature backend = software ? snapshot : TestSnapshots.Create();
        byte[] Render() => scene.RenderToImage(backend, new(new Size(128, 32))).CopyRgba32Pixels();
        var frosted = Render();
        glass.RefractionStrength = 1;
        glass.Magnification = 1.24;
        glass.LightDirection = default;
        var lens = Render();
        int edge = (16 * 128 + 28) * 4;
        int foreground = (16 * 128 + 64) * 4;
        Assert.IsTrue(lens[edge] > frosted[edge] + 64, "The backdrop edge should move through the lens.");
        if (software)
        {
            int nearRim = (3 * 128 + 18) * 4;
            int atCenter = (16 * 128 + 18) * 4;
            Assert.IsTrue(lens[nearRim] == lens[atCenter], "Flat top normals must preserve vertical stripes.");
        }
        CollectionAssert.AreEqual(frosted.Skip(foreground).Take(4).ToArray(), lens.Skip(foreground).Take(4).ToArray());
        glass.RefractionStrength = 0;
        CollectionAssert.AreEqual(frosted, Render());
        Assert.AreEqual(software ? 3 : 0, snapshot.Captures);
    }

    private sealed class Counter : IGlassEvaluator
    {
        public int Calls;
        public bool Fail;
        public DisplacementSample Evaluate(in GlassSample sample)
        {
            Calls++;
            if (Fail) throw new InvalidOperationException("Evaluator failed");
            return sample.DefaultSample;
        }
    }

    [TestMethod]
    [DataRow(100, 100, 0, 8)]
    [DataRow(262, 102, 22, 8)]
    [DataRow(1000, 64, 8, 64)]
    [DataRow(32, 256, 16, 32)]
    public void NormalSamplingDoesNotFoldBack(int width, int height, int radius, int thickness)
    {
        var glass = new GlassSurface { RefractionStrength = 1, Thickness = thickness, CornerRadius = new(radius) };
        Assert.AreEqual(1d, glass.Magnification);
        var map = glass.GetMap(new Rect(0, 0, width, height), 1);
        var row = new DisplacementSample[width];
        map.CopyRow(height / 2, row);
        for (int x = 1; x < width; x++)
            Assert.IsTrue(x + row[x].OffsetX > x - 1 + row[x - 1].OffsetX);
        float previous = -1;
        for (int y = 0; y < height; y++)
        {
            map.CopyRow(y, row);
            var current = y + row[width / 2].OffsetY;
            Assert.IsTrue(current > previous);
            previous = current;
            if (y == 0 && width > radius * 2)
                for (var x = radius; x < width - radius; x++)
                    Assert.AreEqual(0f, row[x].OffsetX);
        }
    }

    [TestMethod]
    public void HorizontalSpanDoesNotChangeSideRefraction()
    {
        var glass = new GlassSurface { RefractionStrength = 1 };
        var small = new DisplacementSample[100];
        var large = new DisplacementSample[1000];
        glass.GetMap(new(0, 0, 100, 100), 1).CopyRow(50, small);
        glass.GetMap(new(0, 0, 1000, 100), 1).CopyRow(50, large);
        Assert.IsTrue(small[0].OffsetX > 0);
        for (var x = 0; x < 16; x++) Assert.AreEqual(small[x], large[x]);
        glass.RefractiveIndex = 1;
        glass.GetMap(new(0, 0, 100, 100), 1).CopyRow(50, small);
        Assert.AreEqual(0f, small[0].OffsetX, .00001f);
    }

    [TestMethod]
    public void MapIsImmutableAndOnlyOpticalChangesReevaluate()
    {
        var counter = new Counter();
        var glass = new GlassSurface { Evaluator = counter, RefractionStrength = 1 };
        var bounds = new Rect(0, 0, 262, 102);
        foreach (var scale in new[] { 1, 2 })
        {
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            var map = glass.GetMap(bounds, scale);
            Console.WriteLine($"262x102 @{scale}x first map {System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds:F4} ms");
            Assert.AreEqual(map.Width * map.Height, counter.Calls);
            glass.TintColor = Colors.Red;
            Assert.AreSame(map, glass.GetMap(bounds, scale));
            Assert.AreEqual(map.Width * map.Height, counter.Calls);
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => map.CopyRow(-1, []));
            Assert.ThrowsExactly<ArgumentException>(() => map.CopyRow(0, []));
            counter.Calls = 0;
        }
        glass.CornerRadius = new CornerRadius(5, 10, 12, 8);
        glass.GetMap(bounds, 2);
        Assert.AreEqual(262 * 102 * 4, counter.Calls);
        var replacement = new Counter();
        glass.Evaluator = replacement;
        glass.GetMap(bounds, 2);
        Assert.AreEqual(counter.Calls, replacement.Calls);
    }

    [TestMethod]
    public void FailedRebuildIsNotCachedAndOverBudgetDoesNotCallEvaluator()
    {
        using var scene = new DrawingScene(null);
        var counter = new Counter { Fail = true };
        var glass = new GlassSurface { IsGlassEnabled = true, RefractionStrength = 1, Evaluator = counter };
        scene.Children.Add(new Stripes());
        scene.Children.Add(glass);
        var target = new SoftwareTarget();
        void Paint() => scene.RenderToImage(target, new(new Size(128, 32)));
        scene.LayerBudgetBytes = 128;
        Paint();
        Assert.AreEqual(0, counter.Calls);
        scene.LayerBudgetBytes = 1024 * 1024;
        Assert.ThrowsExactly<InvalidOperationException>(Paint);
        Assert.AreEqual(1, counter.Calls);
        counter.Fail = false;
        Paint();
        Assert.AreEqual(1 + 128 * 32, counter.Calls);
    }
}
