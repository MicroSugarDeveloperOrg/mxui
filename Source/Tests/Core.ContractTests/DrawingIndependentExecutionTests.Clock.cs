using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using Layer = MicroSugar.Mxui.ContractTests.DrawingSubtreeSnapshotTests.MutableLayer;

namespace MicroSugar.Mxui.ContractTests;

public sealed partial class DrawingIndependentExecutionTests
{
    [TestMethod]
    public void ClockWithoutActivationKeepsLegacyVisibilityAndGroupStart()
    {
        using var f = new ClockFixture(false);
        // Interleaved scenes reject non-atomic trees. Test the standalone clock fallback directly.
        var feature = ClockScrollFeature.For(f.Scene)!;
        var bounds = new Rect(0, 0, 260, 400);
        using var root = f.Clock.CreateLayer(bounds, _ => { });
        root.SetValue(CompositionVisual.OpacityProperty, 0);
        var request = new IndependentScrollAnimation(default, new Point(0, 500), new Point(0, 200), bounds, new Size(260, 200));
        using var handle = feature.StartScroll(root, request, [new(root, .75)]);
        var layer = f.Clock.Layers.Single();
        Assert.AreEqual(.75, layer.Opacity);
        Assert.AreEqual(1, layer.GroupStarts);
        Assert.AreEqual(0, f.Clock.Activations);
    }

    [TestMethod]
    public void ClockScrollReleasesOnlyAfterSharedPaint()
    {
        using var f = new ClockFixture(true);
        f.Fling();
        Assert.AreEqual(1, f.Clock.Activations);
        Assert.AreEqual(1, f.Clock.Layers.Sum(l => l.GroupStarts));
        Assert.IsTrue(f.Clock.Layers.All(l => l.Opacity == 1));
        f.Complete();
        Assert.IsTrue(f.Count > 0);
        f.Render();
        Assert.IsTrue(f.Count > 0);
        f.Render();
        Assert.AreEqual(0, f.Count);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ClockScrollSecondFlingKeepsContentVisibleAcrossRetirement(bool painted)
    {
        using var f = new ClockFixture(true);
        f.Fling();
        var old = f.Clock.Layers.ToArray();
        f.Complete();
        Assert.IsTrue(f.Count > 0);
        void CheckFrame() => Assert.IsTrue(f.Paint.PaintedRed ||
            f.Clock.Layers.Any(l => !l.IsDisposed && l.Opacity == 1), "Neither shared content nor a layer was visible.");
        CheckFrame();
        if (painted) { f.Render(); Assert.IsTrue(f.Paint.PaintedRed); CheckFrame(); }
        f.StartFling();
        Assert.AreEqual(painted, f.Viewer.IsIndependentScrollActive, f.Viewer.IndependentScrollReason);
        Assert.IsTrue(old.All(l => l.IsDisposed == painted));
        if (!painted) StringAssert.Contains(f.Viewer.IndependentScrollReason, "first shared paint");
        CheckFrame();
        f.Render();
        CheckFrame();
        if (painted) { f.Render(); CheckFrame(); } // The still layers first.
        Assert.AreEqual(painted ? 2 : 1, f.Clock.Activations);
        f.Render();
        CheckFrame();
        Assert.IsTrue(old.All(l => l.IsDisposed));
    }

    [TestMethod]
    [DataRow("press")]
    [DataRow("content")]
    [DataRow("unload")]
    [DataRow("revoke")]
    public void InterruptedClockScrollReleasesImmediately(string cause)
    {
        using var f = new ClockFixture(true);
        f.Fling();
        var old = f.Clock.Layers.ToArray();
        switch (cause)
        {
            case "press": f.Press(); break;
            case "content": f.Content.Background = Brushes.Blue; break;
            case "unload": f.Scene.OnUnloaded(); break;
            case "revoke":
                using (f.Clock.CreateLayer(new Rect(0, 0, 2, 2), _ => { })) { }
                break;
        }
        Assert.IsFalse(f.Viewer.IsIndependentScrollActive);
        Assert.IsTrue(old.All(l => l.IsDisposed));
        Assert.AreEqual(0, f.Count);
    }

    [TestMethod]
    [DataRow(850, 750.375)]
    [DataRow(512, 512d)]
    [DataRow(400, 400d)]
    [DataRow(399, 0d)]
    public void ViewportBudgetCapsTheFirstWindow(int limit, double expected)
    {
        using var f = new ClockFixture(true);
        f.Clock.MaximumHeight = limit;
        f.StartFling(90, 20);
        Assert.AreEqual(expected > 0, f.Viewer.IsIndependentScrollActive);
        if (expected == 0)
        {
            Assert.AreEqual(0, f.Clock.Layers.Count);
            Assert.IsTrue(f.Viewer.IsInertiaActive);
        }
        else Assert.AreEqual(expected, f.Clock.Layers[2].Bounds.Height, .001);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ClockScrollLossContinuesWithSharedFrames(bool revoke)
    {
        using var f = new ClockFixture(true);
        using var binding = f.Bridge.BindCaret(() => null);
        f.Fling();
        Assert.IsTrue(SpinWait.SpinUntil(() => f.Viewer.VerticalOffset > 31, 1000));
        var submitted = f.Viewer.VerticalOffset;
        foreach (var layer in f.Clock.Layers)
        {
            if (revoke) layer.FailPresentationRead = true;
            else layer.Ready = () => throw new NotSupportedException("Independent GPU target failed.");
        }
        if (revoke) { using var replacement = f.Clock.CreateLayer(new Rect(0, 0, 2, 2), _ => { }); }
        else { f.LoseFeature(); binding.Dispose(); }
        Assert.IsFalse(f.Viewer.IsIndependentScrollActive);
        Assert.IsTrue(f.Viewer.IsInertiaActive);
        Assert.AreEqual(submitted, f.Viewer.VerticalOffset, 1e-8);
        f.Viewer.AdvanceInertia(TimeSpan.FromSeconds(5));
        Assert.AreEqual(30 + (500 - 5) / 8d, f.Viewer.VerticalOffset, 1e-7);
    }

    [TestMethod]
    public void ClockScrollCaretRebindingDoesNotInterruptTheSamePresenter()
    {
        using var f = new ClockFixture(true);
        var binding = f.Bridge.BindCaret(() => null);
        f.Fling();
        binding.Dispose();
        using var replacement = f.Bridge.BindCaret(() => null);
        Assert.IsTrue(f.Viewer.IsIndependentScrollActive);
    }

    [TestMethod]
    public void ClockScrollReplacementDoesNotMoveTheNewContent()
    {
        using var f = new ClockFixture(true);
        f.Fling();
        f.Viewer.Content = new DrawingBorder { Height = 800 };
        Assert.IsFalse(f.Viewer.IsInertiaActive);
    }

    [TestMethod]
    public void ClockScrollDetachStopsBothClocks()
    {
        using var f = new ClockFixture(true);
        f.Fling();
        f.Scene.OnUnloaded();
        Assert.IsFalse(f.Viewer.IsInertiaActive);
    }

    [TestMethod]
    public void ViewportBudgetChecksReplacementBeforePreparingTheNextWindow()
    {
        using var f = new ClockFixture(true);
        var at = new Point(0, 1000);
        Rect Plan(bool replacing) => IndependentScrollWindow.Plan(at, new Point(0, 4000), new Size(260, 200),
            new Size(260, 9600), 8, true, 1.75, 1.75, 0, long.MaxValue, f.Clock, replacing);
        f.Clock.MaximumHeight = 600;
        Assert.AreEqual(600d, Plan(false).Height, .001);
        Assert.AreEqual(400d, Plan(true).Height, .001);
        f.Clock.MaximumHeight = 599;
        Assert.AreEqual(default(Rect), Plan(true));
    }

    private sealed class ClockFixture : IDisposable
    {
        internal readonly DrawingScene Scene = new(null);
        internal readonly DrawingBorder Content = new() { Height = 1200, Background = Brushes.Red };
        internal readonly DrawingScrollViewer Viewer = new() { Width = 260, Height = 200,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        internal readonly DrawingShapePerformanceTests.ProbeContext Paint = new();
        private readonly Host _host;
        private readonly IRenderSurfaceRenderer _renderer;
        internal readonly FakeClock Clock;
        internal int Count => Clock.NativeLayers.ActiveLayerCount;
        private double _stamp;
        internal ClockFixture(bool atomic)
        {
            _host = new(Paint);
            Clock = atomic ? new AtomicClock(_host) : new FakeClock(_host);
            _host.Feature = Clock;
            Viewer.Content = Content;
            DrawingComposition.SetAnimationMode(Viewer, DrawingAnimationMode.Auto);
            DrawingComposition.SetRasterization(Viewer, DrawingAnimationRasterization.CachedPixels);
            Scene.Content = Viewer;
            _renderer = Scene.CreateRenderer();
            _renderer.Attach(_host);
            _renderer.Resize(_host.Info);
            Scene.OnLoaded();
            Render();
        }
        internal void Render() { Paint.PaintedRed = false; _renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); }
        private PointerEventArgs Touch(PointerPhase phase, int y, double ms) =>
            new(phase, PointerDeviceType.Touch) { PointerId = 9, X = 100, Y = y, Timestamp = _stamp + ms };
        internal void Press() => Scene.OnPointerPressed(Touch(PointerPhase.Pressed, 170, 0));
        internal IRenderSurfacePresentedTextInputFeature Bridge => PresentedTextInputFeature.ForHost(_host)!;
        internal void LoseFeature() => _host.Feature = null;
        internal void StartFling(int y = 140, int ms = 60)
        {
            Press();
            Scene.OnPointerMoved(Touch(PointerPhase.Moved, y, ms));
            Scene.OnPointerReleased(Touch(PointerPhase.Released, y, ms + 10));
            _stamp += 1000;
        }
        internal void Fling()
        {
            StartFling();
            Assert.IsTrue(Viewer.IsIndependentScrollActive, Viewer.IndependentScrollReason);
            Render(); // The still layers are shown, then the shared pixels go and the motion starts.
            Render();
            Assert.IsTrue(Viewer.IsIndependentScrollActive, Viewer.IndependentScrollReason);
        }
        internal void Complete()
        {
            Assert.IsTrue(SpinWait.SpinUntil(() =>
            {
                Clock.Tick?.Invoke();
                return !Viewer.IsIndependentScrollActive;
            }, 2000));
            Assert.AreEqual("Independent inertia completed.", Viewer.IndependentScrollReason);
        }
        public void Dispose() { _renderer.Detach(); Scene.Dispose(); _host.Dispose(); }
    }

    // No snapshot engine. Drive only presentation metadata and the real host layer registry.
    private class FakeClock(Host host) : IIndependentScrollBudget, IRenderSurfaceIndependentCompositionFeature,
        IIndependentCompositionCapabilitiesProvider, INativeCompositionLayerRegistryProvider,
        IRenderSurfaceIndependentCompositionTreeFeature, IRenderSurfaceIndependentCompositionContentFeature,
        IRenderSurfacePresentationObserverFeature
    {
        internal readonly List<Layer> Layers = new();
        internal int MaximumHeight = int.MaxValue;
        public bool FitsWindow(long windowBytes, long otherLayerBytes, bool replacing)
            => windowBytes <= 4L * Math.Ceiling(260 * host.Info.ScaleX) * Math.Ceiling((MaximumHeight - (replacing ? 200 : 0)) * host.Info.ScaleY);
        internal int Activations;
        internal Action? Tick;
        public string Backend => "test clock";
        public NativeCompositionLayerRegistry NativeLayers => NativeCompositionLayerRegistry.ForHost(host);
        public IndependentCompositionCapabilities IndependentCapabilities { get; } = new(IndependentCompositionExecution.PlatformClock,
            IndependentCompositionProperties.All, IndependentCompositionAnimationFeatures.All | IndependentCompositionAnimationFeatures.KeyFrames,
            IndependentCompositionEasings.All, IndependentCompositionEasings.All);
        public IIndependentCompositionLayer CreateLayer(Rect bounds, Action<IDrawingContext> painter) => NativeLayers.Publish(hidden =>
        {
            var layer = new Layer(bounds, host.Info, true);
            if (hidden) layer.SetValue(CompositionVisual.OpacityProperty, 0);
            Layers.Add(layer);
            return layer;
        });
        public void SetTree(IndependentCompositionTree tree) { }
        public void UpdateContents(IReadOnlyList<IndependentCompositionContentUpdate> updates) { }
        public IDisposable ObservePresentation(Action changed)
        {
            Tick += changed;
            return new Subscription(() => Tick -= changed);
        }
        private sealed class Subscription(Action remove) : IDisposable { public void Dispose() => remove(); }
    }

    private sealed class AtomicClock(Host host) : FakeClock(host), IRenderSurfaceIndependentCompositionActivationFeature
    {
        public IIndependentCompositionAnimation StartAnimationGroup(IIndependentCompositionLayer root,
            IndependentCompositionAnimationGroup animation, IReadOnlyList<IndependentCompositionInitialValue> values)
        {
            Activations++;
            Assert.IsTrue(values.Count >= 2);
            Assert.IsTrue(Layers.Where(l => !l.IsDisposed).All(l => l.Opacity == 1), "The still layers cover the list before it moves.");
            foreach (var value in values) value.Layer.SetValue(value.Property, value.Value);
            return ((IIndependentCompositionGroupLayer)root).StartAnimationGroup(animation);
        }
        public IIndependentSpringAnimation StartSpring(IIndependentCompositionLayer root, IndependentSpringAnimation animation,
            IReadOnlyList<IndependentCompositionInitialValue> values) => throw new NotSupportedException();
    }
}
