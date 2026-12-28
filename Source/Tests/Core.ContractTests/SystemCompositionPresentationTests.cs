using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.CompositionTestSupport;
using Runtime = MicroSugar.Mxui.CompositionTestSupport.AppleNativeDoubleRuntime;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public sealed class SystemCompositionPresentationTests
{
    [TestMethod]
    public void ApplePresentationUsesNativeGeometryAndTheImageActuallyInThePresentationTree()
    {
        Runtime.Reset();
        using var fixture = new AppleCompositionFixture();
        using var layer = fixture.Create();
        var source = (IIndependentCompositionPresentationLayer)layer;
        var versions = (IIndependentCompositionContentVersionLayer)layer;
        Assert.IsTrue(source.TryGetPresentation(out var original));
        Assert.AreEqual(IndependentCompositionSampleSource.NativePresentationTree, original.Source);
        Assert.AreEqual(1L, versions.ContentVersion);
        using var old = fixture.Pixels.PresentationLayer!;
        fixture.Pixels.PresentedOverride = old;
        fixture.Feature.UpdateContents(new[] { new IndependentCompositionContentUpdate(layer, _ => { }) });
        Assert.AreEqual(2L, versions.ContentVersion);
        Assert.IsTrue(source.TryGetPresentation(out var pending)); Assert.AreEqual(1L, pending.ContentVersion);
        fixture.Pixels.PresentedOverride = null;
        Assert.IsTrue(source.TryGetPresentation(out var committed)); Assert.AreEqual(2L, committed.ContentVersion);
        using var motion = ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(new(new[] { new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, 40, TimeSpan.FromSeconds(1), holdFinalValue: true) },
            new[] { new IndependentCompositionBaseline(CompositionVisual.OffsetXProperty, 0) }));
        Runtime.Now += .5;
        Assert.IsTrue(source.TryGetPresentation(out var moving));
        Assert.AreEqual(original.Transform.OffsetX + 20, moving.Transform.OffsetX, .001);
        motion.Pause(); var paused = moving.Transform; Runtime.Now += 10;
        Assert.IsTrue(source.TryGetPresentation(out moving)); Assert.AreEqual(paused, moving.Transform);
        fixture.ChangeDpi(2); Assert.ThrowsExactly<ObjectDisposedException>(() => source.TryGetPresentation(out _));
    }

    [TestMethod]
    public void AppleMissingPresentationDoesNotInventFirstFrameOrPromoteFailedContent()
    {
        Runtime.Reset(); using var fixture = new AppleCompositionFixture(); using var layer = fixture.Create();
        var source = (IIndependentCompositionPresentationLayer)layer;
        fixture.Pixels.PresentationMissing = true; Assert.IsFalse(source.TryGetPresentation(out _));
        fixture.Pixels.PresentationMissing = false; Assert.IsTrue(source.TryGetPresentation(out var original));
        Assert.ThrowsExactly<FormatException>(() => fixture.Feature.UpdateContents(new[] { new IndependentCompositionContentUpdate(layer, _ => throw new FormatException("paint")) }));
        Assert.AreEqual(original.ContentVersion, ((IIndependentCompositionContentVersionLayer)layer).ContentVersion);
        fixture.Pixels.PresentationMissing = true; Assert.IsFalse(source.TryGetPresentation(out _), "Loss of an established presentation must withdraw, not keep ghost input geometry.");
    }

    [TestMethod]
    public void AppleIdleObservationWaitsForDelayedNativeContentAndThenStops()
    {
        TestSnapshots.Capture(1925, 1330, drawing =>
        {
            Runtime.Reset(); using var host = new EditorHost(drawing);
            using var layer = host.Feature.CreateLayer(new Rect(20, 20, 80, 40), _ => { });
            var source = (IIndependentCompositionPresentationLayer)layer;
            Assert.IsTrue(source.TryGetPresentation(out _));
            var pixels = host.Root.Sublayers.Single().Sublayers.Single();
            using var old = pixels.PresentationLayer!; pixels.PresentedOverride = old;
            using var observer = host.Feature.ObservePresentation(() => source.TryGetPresentation(out _));
            host.Feature.UpdateContents(new[] { new IndependentCompositionContentUpdate(layer, _ => { }) });
            host.Pump(); host.Pump();
            Assert.IsTrue(host.HasFrameWork, "A late native transaction cannot be forgotten after a fixed two-frame delay.");
            Assert.IsTrue(source.TryGetPresentation(out var pending)); Assert.AreEqual(1L, pending.ContentVersion);
            pixels.PresentedOverride = null; host.Pump(); host.Pump();
            Assert.IsTrue(source.TryGetPresentation(out var shown)); Assert.AreEqual(2L, shown.ContentVersion);
            Assert.IsFalse(host.HasFrameWork, "Idle metadata observation stops after the native content catches up.");
        }, 1.75);

    }

    [TestMethod]
    public void ObservationUsesDisplayFramesAndStopsAfterWithdrawalWithoutSceneInvalidation()
    {
        using var host = new Host(); var queue = new Queue<Action>(); var moving = false;
        using var source = new CompositionPresentationObserver(host, queue.Enqueue, () => moving);
        var calls = 0; using var first = source.Observe(() => calls++);
        void Drain() { while (queue.TryDequeue(out var work)) work(); }
        Drain(); Assert.AreEqual(1, host.Requests);
        for (var i = 0; i < 5; i++) { host.Fire(); Drain(); }
        var stopped = host.Requests; Assert.IsTrue(stopped < 5);
        moving = true; source.Invalidate(); Drain(); host.Fire(); Drain(); Assert.IsTrue(host.Requests > stopped);
        first.Dispose(); var previous = calls; host.Fire(); Drain(); Assert.AreEqual(previous, calls);
        using var throwing = source.Observe(() => throw new FormatException("observer"));
        using var last = source.Observe(() => calls++); Drain(); host.Fire();
        Assert.IsInstanceOfType<FormatException>(source.LastError); Assert.IsTrue(calls > previous);
        source.Dispose(); Drain(); Assert.AreEqual(0, host.Listeners);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void MovingAppleEditorCoordinatesImeWithTheCommittedImageAndKeepsSelection(bool retireNative)
    {
        TestSnapshots.Capture(1925, 1330, drawing =>
        {
            Runtime.Reset(); using var host = new EditorHost(drawing); using var scene = new DrawingScene(null);
            scene.Styles.Add(new MicroSugar.Mxui.DrawControls.Styles.AntDesignTheme());
            using var editor = new DrawingTextBox { Text = "Native IME", Width = 180, Height = 70, Margin = new Thickness(20), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            scene.Content = editor;
            var renderer = scene.CreateRenderer(); renderer.Attach(host); renderer.Resize(host.Info); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
            void Render() => renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            try
            {
                Render(); Assert.IsTrue(scene.RestoreLogicalFocus(editor)); scene.SelectText(2, 5); scene.OnGotFocus(EventArgs.Empty); Render();
                scene.Animations.Tick(TimeSpan.FromSeconds(1)); Render();
                using var binding = PresentedTextInputFeature.ForHost(host)!.BindCaret(() => scene.CaretBounds);
                DrawingComposition.SetRasterization(editor, DrawingAnimationRasterization.CachedPixels);
                using var animation = scene.Decorations.StartSubtree(editor, new[] { DrawingStyleAnimation.ForTransform(DrawingElement.RenderTransformProperty,
                    new(new[] { new DrawingKeyframe<DrawingTransform>(0, DrawingTransform.Identity), new DrawingKeyframe<DrawingTransform>(1, DrawingTransform.Translation(40, 20)) }, TimeSpan.FromSeconds(2))) });
                // The layer replaces the shared pixels over a few frames; the motion starts after that hand-over.
                for (var frame = 0; frame < 6 && animation.State != DrawingDecorationState.Native; frame++) { Render(); host.Pump(); }
                Assert.AreEqual(DrawingDecorationState.Native, animation.State, animation.Reason);
                var selection = ((ITextEditingStateSource)scene).EditingState!.Selection;
                Runtime.Now += .5; host.Pump();
                Assert.AreEqual(selection, ((ITextEditingStateSource)scene).EditingState!.Selection);
                Assert.AreEqual(scene.CaretBounds, host.Caret);
                var before = scene.CaretBounds; Assert.IsNotNull(before);
                var pixels = host.Root.Sublayers.Single().Sublayers.Single();
                using var old = pixels.PresentationLayer!;
                // Freeze both the old native geometry and image while the editor publishes a new selection.
                pixels.PresentedOverride = old; host.Pump(); var frozen = scene.CaretBounds;
                scene.SelectText(0, 0); Render(); Assert.AreEqual(frozen, scene.CaretBounds);
                pixels.PresentedOverride = null; host.Pump();
                Assert.AreNotEqual(frozen, scene.CaretBounds); Assert.AreEqual(scene.CaretBounds, host.Caret);
                if (retireNative) { host.Feature.Dispose(); _ = scene.CaretBounds; Assert.AreEqual(DrawingDecorationState.Shared, animation.State); }
                binding.Dispose(); Assert.AreEqual(DrawingDecorationState.Shared, animation.State);
            }
            finally { renderer.Detach(); }
        }, 1.75);

    }

    private sealed class EditorHost : IRenderSurfaceHost, IRenderSurface, IDrawingSurfaceFeature, IRenderSurfaceTextInputFeature
    {
        internal readonly CoreAnimation.CALayer Root = new();
        internal readonly MicroSugar.Mxui.macOS.Rendering.AppleIndependentComposition Feature;
        private readonly Queue<Action> _queue = new(); private bool _pending;
        internal Rect? Caret;
        internal bool HasFrameWork => _pending || _queue.Count != 0;
        private readonly IDrawingContext _drawing;
        internal EditorHost(IDrawingContext drawing) { _drawing = drawing; Feature = new(this, Root, (info, publish) => new SnapshotSession(drawing, () => { using var image = new CoreGraphics.CGImage(); publish(image); }), _queue.Enqueue); }
        public IRenderSurface Surface => this; public IPlatformView PlatformView => null!;
        public bool IsAvailable => true; public bool IsVisible => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(1100, 760), 1925, 1330, 1.75, 1);
        public event EventHandler? StateChanged { add { } remove { } }
        public event EventHandler? Frame;
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => typeof(T) == typeof(IRenderSurfacePresentedTextInputFeature) ? PresentedTextInputFeature.ForHost(this) as T : Feature as T ?? this as T;
        public IDrawingSession BeginDraw() => new SnapshotSession(_drawing);
        public void RequestFrame() { _pending = true; } public void CancelFrame() { _pending = false; } public void SetFrame(Rect rect) { }
        internal void Pump() { for (var i = 0; i < 3; i++) { while (_queue.TryDequeue(out var action)) action(); if (_pending) { _pending = false; Frame?.Invoke(this, EventArgs.Empty); } } }
        public IDisposable BindTextInput(Action<TextInputEventArgs> committed, Action<TextCompositionEventArgs> composing) => new Empty();
        public void SetCaretBounds(Rect? rect) { Caret = rect; }
        public void Dispose() { Feature.Dispose(); Root.Dispose(); Frame = null; _queue.Clear(); }
        private sealed class Empty : IDisposable { public void Dispose() { } }
    }

    private sealed class Host : IRenderSurfaceHost, IRenderSurface
    {
        public IRenderSurface Surface => this; public IPlatformView PlatformView => null!;
        public bool IsAvailable => true; public bool IsVisible => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(1100, 760), 1925, 1330, 1.75, 1);
        public event EventHandler? StateChanged { add { } remove { } }
        private EventHandler? _frame;
        public event EventHandler? Frame { add { _frame += value;  } remove { _frame -= value;  } }
        internal int Requests; internal int Listeners => _frame?.GetInvocationList().Length ?? 0;
        internal void Fire() => _frame?.Invoke(this, EventArgs.Empty);
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => null;
        public void RequestFrame() { Requests++; } public void CancelFrame() { } public void SetFrame(Rect bounds) { } public void Dispose() { }
    }
}
