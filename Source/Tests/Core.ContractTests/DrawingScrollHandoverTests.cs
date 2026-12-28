using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MutableLayer = MicroSugar.Mxui.ContractTests.DrawingSubtreeSnapshotTests.MutableLayer;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>The display may compose between any two steps of a hand-over, and a commit may overtake the shared frame. So the
/// picture made of the shared frame (the last one or the one before) and the layers is compared after every single write.</summary>
[TestClass]
public sealed class DrawingScrollHandoverTests
{
    public enum Backend { Confirms, Reports, Silent, Atomic }

    [TestMethod]
    [DataRow(Backend.Confirms)]
    [DataRow(Backend.Reports)]
    [DataRow(Backend.Silent)]
    [DataRow(Backend.Atomic)]
    public void TheListIsNeitherMissingNorDrawnTwiceWhenInertiaStarts(Backend backend)
    {
        TestSnapshots.RequireBackend();
        using var f = new Fixture(backend, opaque: false);
        f.Fling();
        Assert.IsTrue(f.Viewer.IsIndependentScrollActive, f.Viewer.IndependentScrollReason);
        Assert.AreEqual(0, f.Clock.Starts, "Something of the shared list would shine through.");
        for (var frame = 0; frame < 6 && f.Clock.Starts == 0; frame++) f.Render();
        Assert.AreEqual(1, f.Clock.Starts, f.Viewer.IndependentScrollReason);
        Assert.IsTrue(f.Checks >= (backend == Backend.Atomic ? 1 : 4), $"Only {f.Checks} pictures were compared.");
        Assert.IsTrue(f.Scene.Decorations.Suppresses(f.Content));
    }

    /// <summary>Over an opaque scene the list moves with its first visible layer, and nothing of the still list below shows.</summary>
    [TestMethod]
    [DataRow(Backend.Confirms)]
    [DataRow(Backend.Reports)]
    [DataRow(Backend.Silent)]
    public void OverAnOpaqueSceneTheListMovesAtOnceWithoutAGhost(Backend backend)
    {
        TestSnapshots.RequireBackend();
        using var f = new Fixture(backend);
        var after = f.PictureAfterScrolling(7);
        f.Clock.Ready = f.Clock.OnScreen = false;
        f.Fling();
        Assert.AreEqual(1, f.Clock.Starts, f.Viewer.IndependentScrollReason); Assert.IsFalse(backend != Backend.Silent && f.Scene.Decorations.Suppresses(f.Content));
        f.Move(7, after);
        f.Render(); f.Render();
        if (backend != Backend.Silent) Assert.IsFalse(f.Scene.Decorations.Suppresses(f.Content), "The layers are not on screen yet.");
        f.Clock.Ready = f.Clock.OnScreen = true; f.Render(); f.Render();
        Assert.IsTrue(f.Scene.Decorations.Suppresses(f.Content));
        f.Clock.Tick?.Invoke(); f.Render(); f.SharedIsCurrent();
        f.Clock.Tick?.Invoke(); f.Clock.Tick?.Invoke(); f.Compare();
        // Without any report nobody knows when; no real backend is that silent.
        if (backend != Backend.Silent) Assert.AreEqual(0d, f.Clock.Layers[0].Opacity, "The live scene is behind the list again.");
        Assert.IsTrue(f.Checks > 8, $"Only {f.Checks} pictures were compared.");
    }

    /// <summary>Backends round such edges differently, but the shared frame below must not matter for a single pixel.</summary>
    [TestMethod]
    public void AListThatEndsBetweenTwoPixelsLeavesNoGhostAtItsEdges()
    {
        TestSnapshots.RequireBackend();
        using var f = new Fixture(Backend.Confirms, shift: .5);
        f.Clock.OnScreen = false; f.Fling(compare: false); Assert.AreEqual(1, f.Clock.Starts, f.Viewer.IndependentScrollReason);
        f.Clock.Moving.Y -= 7; f.Render(); var withList = f.Compose();
        f.Clock.OnScreen = true; f.Render(); f.Render(); Assert.IsTrue(f.Scene.Decorations.Suppresses(f.Content));
        CollectionAssert.AreEqual(withList, f.Compose());
    }

    [TestMethod]
    [DataRow("translucent slot apart from the list")]
    [DataRow("translucent background")]
    [DataRow("no background")]
    [DataRow("background with a hole")]
    public void WithoutKnownOpaquePixelsTheListWaits(string cause)
    {
        TestSnapshots.RequireBackend();
        using var f = new Fixture(Backend.Confirms, opaque: cause != "translucent slot apart from the list");
        if (cause == "translucent background") f.Root.Background = new SolidColorBrush(Color.FromArgb(254, 255, 255, 255));
        if (cause == "no background") f.Root.Background = null;
        if (cause == "background with a hole") f.Root.CornerRadius = new CornerRadius(12);
        f.Render(); f.Clock.OnScreen = false; f.Fling(compare: false);
        Assert.IsTrue(f.Viewer.IsIndependentScrollActive, f.Viewer.IndependentScrollReason);
        Assert.AreEqual(0, f.Clock.Starts);
        f.Clock.OnScreen = true; f.Render(); f.Render(); Assert.AreEqual(1, f.Clock.Starts);
    }

    [TestMethod]
    public void SharedPixelsStayUntilTheStillLayersAreOnScreen()
    {
        TestSnapshots.RequireBackend();
        using var f = new Fixture(Backend.Confirms, opaque: false);
        f.Clock.Ready = f.Clock.OnScreen = false;
        f.Fling();
        Assert.IsTrue(f.Clock.Layers.All(layer => layer.Opacity == 1), "The still layers are shown at once.");
        void StillShared()
        {
            f.Render(); f.Render();
            Assert.IsFalse(f.Scene.Decorations.Suppresses(f.Content)); Assert.AreEqual(0, f.Clock.Starts);
        }
        StillShared();
        f.Clock.Ready = true; StillShared(); // Processed is not on screen yet.
        f.Clock.OnScreen = true; f.Render();
        Assert.IsTrue(f.Scene.Decorations.Suppresses(f.Content)); Assert.AreEqual(0, f.Clock.Starts, "Motion waits for the frame without the list.");
        f.Render(); Assert.AreEqual(1, f.Clock.Starts);
    }

    [TestMethod]
    public void AMissingConfirmationDoesNotHoldTheScrollBackForGood()
    {
        TestSnapshots.RequireBackend();
        using var f = new Fixture(Backend.Confirms, opaque: false);
        f.Clock.OnScreen = false; f.Fling();
        f.Now += TimeSpan.FromMilliseconds(490); f.Render(); f.Render(); Assert.AreEqual(0, f.Clock.Starts);
        f.Now += TimeSpan.FromMilliseconds(20); f.Render(); f.Render(); Assert.AreEqual(1, f.Clock.Starts);
    }

    [TestMethod]
    [DataRow("press")]
    [DataRow("resize")]
    [DataRow("revoke")]
    [DataRow("failed frame")]
    public void AnInterruptionWhileWaitingKeepsTheListAndLeavesNoLayer(string cause)
    {
        TestSnapshots.RequireBackend();
        using var f = new Fixture(Backend.Confirms, opaque: false);
        f.Clock.OnScreen = false; f.Fling(); f.Render();
        var offset = f.Viewer.VerticalOffset;
        f.Expected = null;
        switch (cause)
        {
            case "press": f.Press(); break;
            case "resize": f.Viewer.Width = 90; f.Render(); break;
            case "revoke": using (f.Clock.CreateLayer(new Rect(0, 0, 2, 2), _ => { })) { } break;
            case "failed frame":
                f.Clock.OnScreen = true; f.Render(); Assert.IsTrue(f.Scene.Decorations.Suppresses(f.Content));
                f.FailFrame = true; Assert.ThrowsExactly<InvalidOperationException>(f.Render); f.FailFrame = false; break;
        }
        Assert.IsFalse(f.Viewer.IsIndependentScrollActive); Assert.IsFalse(f.Scene.Decorations.Suppresses(f.Content));
        Assert.AreEqual(0, f.Clock.NativeLayers.ActiveLayerCount); Assert.AreEqual(0, f.Clock.Starts);
        Assert.AreEqual(offset, f.Viewer.VerticalOffset, 1e-9);
        Assert.AreEqual(cause != "press", f.Viewer.IsInertiaActive, "Only the finger stops the list.");
    }

    [TestMethod]
    public void AChangeWhileWaitingIsShownWhenTheScrollStarts()
    {
        TestSnapshots.RequireBackend();
        using var f = new Fixture(Backend.Confirms, opaque: false);
        f.Clock.OnScreen = false; f.Fling(); f.Render(); f.Expected = null;
        ((DrawingBorder)f.Content.Children[3]).Background = Brushes.Lime;
        f.Clock.OnScreen = true; f.Render(); f.Render();
        Assert.AreEqual(1, f.Clock.Starts, f.Viewer.IndependentScrollReason);
        var pixels = f.Clock.Layers[2].Image!.CopyRgba32Pixels();
        Assert.IsTrue(Enumerable.Range(0, pixels.Length / 4).Any(i => pixels[i * 4] == 0 && pixels[i * 4 + 1] == 255 && pixels[i * 4 + 3] == 255));
    }

    [TestMethod]
    public void OnceMovingTheLiveSceneIsBehindTheListAndTheSlotsAreTheirOwn()
    {
        TestSnapshots.RequireBackend();
        using var f = new Fixture(Backend.Reports, opaque: false);
        f.Fling(); f.Render(); f.Render(); Assert.AreEqual(1, f.Clock.Starts);
        Assert.AreEqual(1d, f.Clock.Layers[0].Opacity, "The shared frame without the list may not be on screen yet.");
        f.SharedIsCurrent(); f.Clock.Tick?.Invoke(); f.Clock.Tick?.Invoke();
        Assert.AreEqual(0d, f.Clock.Layers[0].Opacity);
        Assert.AreEqual(.5, f.Clock.Layers[^1].Opacity, "A slot is painted without its opacity, which belongs to its layer.");
    }

    private sealed class Fixture : IRenderSurfaceHost, IRenderSurface, IDrawingSurfaceFeature, IDisposable
    {
        internal readonly DrawingScene Scene = new(null);
        internal readonly DrawingStack Content = new();
        internal readonly DrawingScrollViewer Viewer = new() { Width = 100, Height = 80, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        internal readonly Clock Clock;
        internal TimeSpan Now;
        internal byte[]? Expected; internal int Checks; internal bool FailFrame;
        private readonly Backend _backend; private readonly IRenderSurfaceRenderer _renderer;
        private byte[] _shared = [], _before = []; private IDrawingContext? _drawing; private bool _rendering;
        internal readonly DrawingGrid Root;
        /// <summary>One of the slots is apart from the list. With an opacity of its own it cannot carry the scene behind it.</summary>
        internal Fixture(Backend backend, bool opaque = true, double shift = 0)
        {
            Viewer.Margin = new Thickness(shift, 0, 0, 0);
            _backend = backend; Clock = new(this, backend);
            // Everything that scrolls is translucent: drawn twice it is darker, left out it is gone.
            for (var i = 0; i < 60; i++) Content.Children.Add(new DrawingBorder { Height = 10, Background = new SolidColorBrush(Color.FromArgb(128, (byte)(i % 5 * 60), 0, (byte)(i % 3 * 100))) });
            Viewer.Content = Content;
            DrawingComposition.SetAnimationMode(Viewer, DrawingAnimationMode.Auto); DrawingComposition.SetRasterization(Viewer, DrawingAnimationRasterization.CachedPixels);
            DrawingBorder Slot(double x, double y, double opacity) => new() { Width = 30, Height = 20, Margin = new Thickness(x, y, 0, 0), Opacity = opacity, IsHitTestVisible = false,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Background = new SolidColorBrush(Color.FromArgb(128, 0, 128, 0)) };
            var root = Root = new DrawingGrid { Background = Brushes.White };
            root.Children.Add(Viewer); root.Children.Add(Slot(80, 20, 1)); root.Children.Add(Slot(120, 90, opaque ? 1 : .5)); // Across the edge of the list, and apart from it.
            Scene.Content = root; Scene.Decorations.Now = () => Now;
            _renderer = Scene.CreateRenderer(); _renderer.Attach(this); _renderer.Resize(Info); Scene.OnLoaded(); Render();
        }
        private PointerEventArgs Touch(PointerPhase phase, int y, double ms) => new(phase, PointerDeviceType.Touch) { PointerId = 9, X = 40, Y = y, Timestamp = ms };
        internal void Press() => Scene.OnPointerPressed(Touch(PointerPhase.Pressed, 70, 5000));
        internal void Fling(bool compare = true)
        {
            Scene.OnPointerPressed(Touch(PointerPhase.Pressed, 70, 0)); Scene.OnPointerMoved(Touch(PointerPhase.Moved, 35, 20));
            Render(); Render(); Expected = compare ? _shared : null;
            Assert.IsTrue(Enumerable.Range(0, 80).Any(y => _shared[(y * 160 + 40) * 4] != 255), "The list must be visible.");
            Scene.OnPointerReleased(Touch(PointerPhase.Released, 35, 30));
        }
        internal void Render()
        {
            var painted = false; _rendering = true;
            try
            {
                var image = TestSnapshots.Create().Capture(Info, drawing =>
                {
                    _drawing = drawing; try { _renderer.Render(new(1, Now, TimeSpan.Zero)); } finally { painted = _drawing is null; _drawing = null; }
                });
                if (!painted) return;
                // Layers written inside the frame were compared with the frame before; now also with this one.
                _before = _shared; _shared = image.CopyRgba32Pixels();
            }
            finally { _rendering = false; }
            Compare();
        }
        private int _writing;
        internal void Commit(Action action) { _writing++; try { action(); } finally { _writing--; } Compare(); }
        /// <summary>One host transaction publishes the scene and the layers together: only finished frames are ever visible.</summary>
        internal void Compare()
        {
            if (_writing != 0 || Expected is not { } expected || _rendering && _backend == Backend.Atomic) return;
            if (_backend != Backend.Atomic) Same(expected, Compose(_before), "with the previous shared frame");
            if (!_rendering) Same(expected, Compose(_shared), "with the new shared frame");
        }
        internal byte[] PictureAfterScrolling(double distance)
        {
            // The same drag as Fling, without a release.
            Scene.OnPointerPressed(Touch(PointerPhase.Pressed, 70, 0)); Scene.OnPointerMoved(Touch(PointerPhase.Moved, 35, 20));
            Scene.OnPointerCancelled(Touch(PointerPhase.Cancelled, 35, 30)); var start = Viewer.VerticalOffset;
            Viewer.ScrollTo(0, start + distance); Render(); var picture = _shared; Viewer.ScrollTo(0, 0); Render(); return picture;
        }
        /// <summary>The motion of the backend, seen a moment later.</summary>
        internal void Move(double distance, byte[] expected)
        { Expected = null; Clock.Moving.Y -= distance; Expected = expected; Compare(); }
        internal void SharedIsCurrent() => _before = _shared;
        private void Same(byte[] expected, byte[] actual, string which)
        {
            Checks++;
            for (var i = 0; i < expected.Length; i++)
                if (Math.Abs(expected[i] - actual[i]) > 3)
                    Assert.Fail($"The picture changed at {i / 4 % 160},{i / 4 / 160} {which}: {expected[i]} became {actual[i]}; removed {Scene.Decorations.Suppresses(Content)}, layers {string.Join(" ", Clock.Layers.Select(layer => layer.Opacity))}.");
        }
        internal byte[] Compose() => Compose(_shared);
        private byte[] Compose(byte[] shared)
        {
            var result = (byte[])shared.Clone();
            void Draw(MutableLayer layer, double x, double y, double opacity, Rect clip)
            {
                if (layer.IsDisposed || opacity == 0) return;
                var pixels = layer.Image!.CopyRgba32Pixels(); var (width, height) = (layer.Image.PixelWidth, layer.Image.PixelHeight);
                double Overlap(int at, double from, double to) => Math.Max(0, Math.Min(at + 1, to) - Math.Max(at, from));
                for (var sy = 0; sy < 120; sy++)
                    for (var sx = 0; sx < 160; sx++)
                    {
                        // An edge between two pixels covers part of one.
                        var covered = Overlap(sx, Math.Max(x, clip.Left), Math.Min(x + layer.Bounds.Width, clip.Right)) * Overlap(sy, Math.Max(y, clip.Top), Math.Min(y + layer.Bounds.Height, clip.Bottom));
                        if (covered <= 0) continue;
                        var from = (Math.Clamp((int)Math.Floor(sy + .5 - y), 0, height - 1) * width + Math.Clamp((int)Math.Floor(sx + .5 - x), 0, width - 1)) * 4;
                        var to = (sy * 160 + sx) * 4; var alpha = pixels[from + 3] / 255d * opacity * covered;
                        for (var c = 0; c < 3; c++) result[to + c] = (byte)Math.Round(pixels[from + c] * alpha + result[to + c] * (1 - alpha));
                    }
            }
            Rect Area(MutableLayer layer, Rect? clip) => clip is { } part ? part.Offset(layer.Bounds.X, layer.Bounds.Y) : layer.Bounds;
            foreach (var (layer, parent, clip) in Clock.Tree)
            {
                var origin = parent is null ? default : new Point(parent.Bounds.X, parent.Bounds.Y);
                var area = parent is null ? Area(layer, clip) : Area(parent, Clock.Tree.Single(node => node.Layer == parent).Clip);
                Draw(layer, origin.X + layer.Bounds.X + layer.X, origin.Y + layer.Bounds.Y + layer.Y, layer.Opacity * (parent?.Opacity ?? 1), area);
            }
            return result;
        }
        public IRenderSurface Surface => this; public IPlatformView PlatformView => null!; public bool IsVisible => true; public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(160, 120), 160, 120, 1, 1, 1);
        public event EventHandler? StateChanged { add { } remove { } }
        public event EventHandler? Frame { add { } remove { } }
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature
            => typeof(T) == typeof(AtomicScenePresentation) ? _backend == Backend.Atomic ? AtomicScenePresentation.Instance as T : null : Clock as T ?? this as T;
        public IDrawingSession BeginDraw() => new SnapshotSession(_drawing!, () => { _drawing = null; if (FailFrame) throw new InvalidOperationException("submit"); });
        public void RequestFrame() { } public void CancelFrame() { } public void SetFrame(Rect bounds) { }
        public void Dispose() { _renderer.Detach(); Scene.Dispose(); }
    }

    private sealed class Clock(Fixture host, Backend backend) : IRenderSurfaceIndependentCompositionFeature, IIndependentCompositionCapabilitiesProvider,
        INativeCompositionLayerRegistryProvider, IRenderSurfaceIndependentCompositionTreeFeature, IRenderSurfaceIndependentCompositionContentFeature,
        IRenderSurfacePresentationObserverFeature, IRenderSurfaceIndependentCompositionActivationFeature
    {
        internal readonly List<MutableLayer> Layers = new();
        internal (MutableLayer Layer, MutableLayer? Parent, Rect? Clip)[] Tree = [];
        internal MutableLayer Moving = null!;
        internal bool Ready = true, OnScreen = true; internal int Starts; internal Action? Tick;
        public string Backend => "hand-over fixture";
        public NativeCompositionLayerRegistry NativeLayers => NativeCompositionLayerRegistry.ForHost(host);
        public IndependentCompositionCapabilities IndependentCapabilities { get; } = new(IndependentCompositionExecution.PlatformClock, IndependentCompositionProperties.All,
            IndependentCompositionAnimationFeatures.All | IndependentCompositionAnimationFeatures.KeyFrames, IndependentCompositionEasings.All, IndependentCompositionEasings.All);
        public IIndependentCompositionLayer CreateLayer(Rect bounds, Action<IDrawingContext> painter) => NativeLayers.Publish(hidden =>
        {
            var layer = new MutableLayer(bounds, host.Info, backend != DrawingScrollHandoverTests.Backend.Silent)
            { Ready = () => Ready, OnScreen = () => OnScreen, ConfirmsVisibility = backend == DrawingScrollHandoverTests.Backend.Confirms };
            if (hidden) layer.SetValue(CompositionVisual.OpacityProperty, 0);
            layer.RasterizeContent(new(1, 1), painter); layer.OnValue = _ => host.Compare(); layer.Transaction = host.Commit; Layers.Add(layer); return layer;
        });
        public void SetTree(IndependentCompositionTree tree)
            => Tree = tree.Nodes.Select(node => ((MutableLayer)NativeLayers.Resolve(node.Layer), node.Parent is null ? null : (MutableLayer)NativeLayers.Resolve(node.Parent), node.Clip)).ToArray();
        public void UpdateContents(IReadOnlyList<IndependentCompositionContentUpdate> updates)
        { foreach (var update in updates) ((MutableLayer)NativeLayers.Resolve(update.Layer)).UpdateContent(update.Painter); host.Compare(); }
        public IDisposable ObservePresentation(Action changed) { Tick += changed; return new Subscription(() => Tick -= changed); }
        // One transaction: the values and the first position of the motion.
        public IIndependentCompositionAnimation StartAnimationGroup(IIndependentCompositionLayer root, IndependentCompositionAnimationGroup animation, IReadOnlyList<IndependentCompositionInitialValue> values)
        {
            foreach (var layer in Layers) layer.OnValue = null;
            foreach (var value in values) value.Layer.SetValue(value.Property, value.Value);
            foreach (var baseline in animation.Baselines) root.SetValue(baseline.Property, baseline.Value);
            foreach (var layer in Layers) layer.OnValue = _ => host.Compare();
            Moving = (MutableLayer)NativeLayers.Resolve(root); Starts++; host.Compare();
            return ((IIndependentCompositionGroupLayer)root).StartAnimationGroup(animation);
        }
        public IIndependentSpringAnimation StartSpring(IIndependentCompositionLayer root, IndependentSpringAnimation animation, IReadOnlyList<IndependentCompositionInitialValue> values) => throw new NotSupportedException();
        private sealed class Subscription(Action remove) : IDisposable { public void Dispose() => remove(); }
    }
}
