using System.Collections.Concurrent;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.IndependentGpu;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public sealed partial class DrawingIndependentExecutionTests
{
    [TestMethod]
    public void StrictStyleSpringRejectsMissingStateConsumerWithoutSharedAnimation()
    {
        TestSnapshots.Create().Capture(Host.FrameInfo, drawing =>
        {
            using var fixture = new Fixture(drawing); fixture.Host.Feature = null;
            using var target = new DrawingBorder { Width = 100, Height = 70, Background = Brushes.Blue };
            var provider = new object(); target.SetValueFromProvider(DrawingElement.OpacityProperty, 1d, BindableValuePriority.Style, provider);
            target.Transitions = new Transitions { new SpringTransition { Property = DrawingElement.OpacityProperty } };
            DrawingComposition.SetAnimationMode(target, DrawingAnimationMode.IndependentRequired);
            fixture.Scene.Content = target; fixture.Render();
            target.SetValueFromProvider(DrawingElement.OpacityProperty, .3d, BindableValuePriority.Style, provider);
            Assert.AreEqual(DrawingDecorationState.Rejected, DrawingComposition.GetTransitionDispatch(target, DrawingElement.OpacityProperty)!.State);
            Assert.AreEqual(.3, target.Opacity); Assert.IsFalse(fixture.Scene.Animations.HasActiveAnimations);
        });
    }

    [TestMethod]
    public void MovingEditorWithoutActiveNativeImeLeaseStaysShared()
    {
        TestSnapshots.Create().Capture(Host.FrameInfo, drawing =>
        {
            using var fixture = new Fixture(drawing);
            using var editor = new DrawingTextBox { Text = "IME", Width = 180, Height = 70, Margin = new Thickness(20) };
            fixture.Scene.Content = editor; fixture.Render();
            DrawingComposition.SetRasterization(editor, DrawingAnimationRasterization.CachedPixels);
            using var animation = fixture.Scene.Decorations.StartSubtree(editor, new[] { DrawingStyleAnimation.ForTransform(DrawingElement.RenderTransformProperty,
                new(new[] { new DrawingKeyframe<DrawingTransform>(0, DrawingTransform.Identity), new DrawingKeyframe<DrawingTransform>(1, DrawingTransform.Translation(40, 0)) }, TimeSpan.FromSeconds(1))) });
            Assert.AreEqual(DrawingDecorationState.Shared, animation.State); StringAssert.Contains(animation.Reason, "IME");
            Assert.AreEqual(0, fixture.Feature.NativeLayers.ActiveLayerCount);
        });
    }
    [TestMethod]
    public void StyleSpringUsesWorkerRetargetsAndRestoresSharedOnPolicyChange()
    {
        TestSnapshots.Create().Capture(Host.FrameInfo, drawing =>
        {
            using var fixture = new Fixture(drawing);
            using var target = new DrawingBorder { Width = 100, Height = 70, Background = Brushes.Blue, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            var provider = new object(); target.SetValueFromProvider(DrawingElement.OpacityProperty, 1d, BindableValuePriority.Style, provider);
            target.Transitions = new Transitions { new SpringTransition { Property = DrawingElement.OpacityProperty, Duration = TimeSpan.FromSeconds(2) } };
            DrawingComposition.SetAnimationMode(target, DrawingAnimationMode.Auto);
            fixture.Scene.Content = target; fixture.Render();
            target.SetValueFromProvider(DrawingElement.OpacityProperty, .3d, BindableValuePriority.Style, provider);
            fixture.Render();
            Assert.AreEqual(1, fixture.Scene.Decorations.ActiveCount, DrawingComposition.GetTransitionDispatch(target, DrawingElement.OpacityProperty)?.Reason);
            Assert.IsFalse(fixture.Scene.Animations.HasActiveAnimations, "A native spring must not request shared animation frames.");
            fixture.Wait(() => fixture.Gpu.Last.Opacity < .99);
            var layers = fixture.Feature.NativeLayers.ActiveLayerCount;
            target.SetValueFromProvider(DrawingElement.OpacityProperty, .7d, BindableValuePriority.Style, provider);
            Assert.AreEqual(layers, fixture.Feature.NativeLayers.ActiveLayerCount, "Retarget reuses the current pixels and physical spring.");
            Assert.AreEqual(.7d, target.GetValueWithoutAnimation(DrawingElement.OpacityProperty));
            DrawingComposition.SetAnimationMode(target, DrawingAnimationMode.Shared);
            Assert.AreEqual(0, fixture.Feature.NativeLayers.ActiveLayerCount);
            Assert.IsTrue(fixture.Scene.Animations.HasActiveAnimations);
            fixture.Scene.Animations.Tick(TimeSpan.FromSeconds(3));
            Assert.AreEqual(.7d, target.Opacity); Assert.IsFalse(fixture.Scene.Animations.HasActiveAnimations);
        });
    }

    [TestMethod]
    public void StyleSpringThatSettlesEarlyStaysShared()
    {
        TestSnapshots.Create().Capture(Host.FrameInfo, drawing =>
        {
            using var fixture = new Fixture(drawing);
            using var target = new DrawingBorder { Width = 100, Height = 70, Background = Brushes.Blue };
            var provider = new object(); target.SetValueFromProvider(DrawingElement.OpacityProperty, 1d, BindableValuePriority.Style, provider);
            target.Transitions = new Transitions { new SpringTransition { Property = DrawingElement.OpacityProperty, Frequency = 30, DampingRatio = 1 } };
            DrawingComposition.SetAnimationMode(target, DrawingAnimationMode.Auto);
            fixture.Scene.Content = target; fixture.Render();
            target.SetValueFromProvider(DrawingElement.OpacityProperty, .3d, BindableValuePriority.Style, provider); fixture.Render();
            var dispatch = DrawingComposition.GetTransitionDispatch(target, DrawingElement.OpacityProperty)!;
            Assert.AreEqual(DrawingDecorationState.Shared, dispatch.State); StringAssert.Contains(dispatch.Reason, "0.3 seconds");
            Assert.AreEqual(0, fixture.Feature.NativeLayers.ActiveLayerCount);
            Assert.IsTrue(fixture.Scene.Animations.HasActiveAnimations);
            fixture.Scene.Animations.Tick(TimeSpan.FromMilliseconds(300)); Assert.AreEqual(.3d, target.Opacity);
        });
    }

    [TestMethod]
    public void DelayedStyleSpringHandoffConsumesOnlyRemainingNativeDelay()
    {
        TestSnapshots.Create().Capture(Host.FrameInfo, drawing =>
        {
            using var fixture = new Fixture(drawing);
            using var target = new DrawingBorder { Width = 100, Height = 70, Background = Brushes.Blue };
            var provider = new object(); target.SetValueFromProvider(DrawingElement.OpacityProperty, 1d, BindableValuePriority.Style, provider);
            target.Transitions = new Transitions { new SpringTransition { Property = DrawingElement.OpacityProperty, Delay = TimeSpan.FromSeconds(1), Duration = TimeSpan.FromSeconds(2) } };
            DrawingComposition.SetAnimationMode(target, DrawingAnimationMode.Auto);
            fixture.Scene.Content = target; fixture.Render();
            target.SetValueFromProvider(DrawingElement.OpacityProperty, .3d, BindableValuePriority.Style, provider); fixture.Render();
            // The worker confirms the hidden layer first; the next frame hands over.
            for (var i = 0; i < 100 && DrawingComposition.GetTransitionDispatch(target, DrawingElement.OpacityProperty)!.State == DrawingDecorationState.AwaitingPresentation; i++) { Thread.Sleep(5); fixture.Render(); }
            Assert.AreEqual(DrawingDecorationState.Native, DrawingComposition.GetTransitionDispatch(target, DrawingElement.OpacityProperty)!.State);
            // Advance the real worker clock while the UI animation clock remains idle.
            Thread.Sleep(650);
            DrawingComposition.SetAnimationMode(target, DrawingAnimationMode.Shared);
            fixture.Scene.Animations.Tick(TimeSpan.FromMilliseconds(500));
            Assert.IsTrue(target.Opacity < .99, "The already consumed native delay must not be replayed by shared motion.");
            fixture.Scene.Animations.Tick(TimeSpan.FromSeconds(3)); Assert.AreEqual(.3d, target.Opacity);
        });
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void AnimationActivatedBeforeTheFirstLayoutStillRunsIndependently(bool nested)
    {
        TestSnapshots.Create().Capture(Host.FrameInfo, drawing =>
        {
            using var fixture = new Fixture(drawing);
            using var target = new DrawingBorder { Width = 100, Height = 70, Background = Brushes.Blue, IsHitTestVisible = false };
            using var panel = new DrawingGrid();
            using var sheet = new DrawingStyleSheet(new[] { new DrawingStyleRule(DrawingStyleSelector.ForClass("active"),
                Array.Empty<DrawingStyleSetter>(), animations: new[] { DrawingTranslationOffloadTests.Move() }) }).Attach(target);
            DrawingComposition.SetAnimationMode(target, DrawingAnimationMode.Auto); DrawingComposition.SetRasterization(target, DrawingAnimationRasterization.CachedPixels);
            if (nested) { fixture.Scene.Content = panel; fixture.Render(); }
            // The usual order in applications: the class is already there when the element joins the tree.
            target.StyleClasses.Add("active");
            if (nested) panel.Children.Add(target); else fixture.Scene.Content = target;
            for (var i = 0; i < 100 && DrawingComposition.GetStyleAnimationDispatch(target)?.State != DrawingDecorationState.Native; i++) { fixture.Render(); Thread.Sleep(5); }
            var dispatch = DrawingComposition.GetStyleAnimationDispatch(target)!;
            Assert.AreEqual(DrawingDecorationState.Native, dispatch.State, dispatch.Reason);
        });
    }

    [TestMethod]
    public void MovingEditorCaretUsesSubmittedCoordinatesAndRetainsSelection()
    {
        TestSnapshots.Create().Capture(Host.FrameInfo, drawing =>
        {
            using var fixture = new Fixture(drawing, shareOwner: true);
            fixture.Scene.Styles.Add(new MicroSugar.Mxui.DrawControls.Styles.AntDesignTheme());
            using var editor = new DrawingTextBox { Text = "IME geometry", Width = 180, Height = 70, Margin = new Thickness(20), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            fixture.Scene.Content = editor; fixture.Render();
            Assert.IsTrue(fixture.Scene.RestoreLogicalFocus(editor)); fixture.Scene.SelectText(2, 5); fixture.Scene.OnGotFocus(EventArgs.Empty); fixture.Render();
            fixture.Scene.Animations.Tick(TimeSpan.FromSeconds(1)); fixture.Render();
            Assert.IsNotNull(fixture.Scene.CaretBounds);
            var bridge = PresentedTextInputFeature.ForHost(fixture.Host)!;
            using var binding = bridge.BindCaret(() => fixture.Scene.CaretBounds);
            DrawingComposition.SetRasterization(editor, DrawingAnimationRasterization.CachedPixels);
            var declarations = new[] { DrawingStyleAnimation.ForTransform(DrawingElement.RenderTransformProperty,
                new(new[] { new DrawingKeyframe<DrawingTransform>(0, DrawingTransform.Identity), new DrawingKeyframe<DrawingTransform>(1, DrawingTransform.Translation(40, 20)) }, TimeSpan.FromSeconds(1))) };
            using var animation = fixture.Scene.Decorations.StartSubtree(editor, declarations);
            fixture.Render(); fixture.Wait(() => animation.State != DrawingDecorationState.AwaitingPresentation); Assert.AreEqual(DrawingDecorationState.Native, animation.State, animation.Reason);
            var selection = ((ITextEditingStateSource)fixture.Scene).EditingState?.Selection;
            fixture.Wait(() => fixture.Host.CaretWrites > 1);
            animation.Pause();
            fixture.Wait(() =>
            {
                var displayed = fixture.Scene.CaretBounds;
                var native = fixture.Host.Caret;
                if (displayed is null || !Nullable.Equals(displayed, native)) return false;
                Assert.AreEqual(selection, ((ITextEditingStateSource)fixture.Scene).EditingState?.Selection);
                return true;
            });
            var frames = fixture.Feature.PresentedFrames; fixture.Feature.InvalidatePresentation(); fixture.Wait(() => fixture.Feature.PresentedFrames > frames);
            var oldCaret = fixture.Scene.CaretBounds;
            fixture.Gpu.DropFrames = true;
            fixture.Scene.SelectText(0, 0); fixture.Render();
            Assert.AreEqual(oldCaret, fixture.Scene.CaretBounds, "New caret geometry must wait for its image content version to be submitted.");
            fixture.Gpu.DropFrames = false;
            fixture.Wait(() =>
            {
                var displayed = fixture.Scene.CaretBounds;
                var native = fixture.Host.Caret;
                return displayed is not null && !Nullable.Equals(oldCaret, displayed) && Nullable.Equals(displayed, native);
            },
                () => $"{animation.State}; {animation.Reason}; {animation.LastError}; old={oldCaret}; displayed={fixture.Scene.CaretBounds}; source={editor.CaretBounds}; native={fixture.Host.Caret}");
            binding.Dispose(); Assert.AreEqual(DrawingDecorationState.Shared, animation.State);
        });

    }

    [TestMethod]
    public void VirtualizedScrollHandsOffPreparedWindowsAndStopsAtSubmittedPosition()
    {
        TestSnapshots.Create().Capture(Host.FrameInfo, drawing =>
        {
            using var fixture = new Fixture(drawing);
            using var items = new DrawingVirtualizingItemsControl { ItemsSource = Enumerable.Range(0, 400).Select(i => $"Item {i}").ToArray(), ItemTemplate = new DrawingDataTemplate(text => new DrawingTextBlock { Text = (string)text!, Height = 24 }) };
            using var viewer = new DrawingScrollViewer { Width = 260, Height = 200, Items = items, ItemExtent = 24, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            DrawingComposition.SetAnimationMode(viewer, DrawingAnimationMode.Auto);
            DrawingComposition.SetRasterization(viewer, DrawingAnimationRasterization.CachedPixels);
            fixture.Scene.Content = viewer; fixture.Render();
            void Pointer(PointerPhase phase, double y, double stamp)
            {
                var args = new PointerEventArgs(phase, PointerDeviceType.Touch) { PointerId = 9, X = 100, Y = y, Timestamp = stamp };
                if (phase == PointerPhase.Pressed) fixture.Scene.OnPointerPressed(args);
                else if (phase == PointerPhase.Moved) fixture.Scene.OnPointerMoved(args);
                else fixture.Scene.OnPointerReleased(args);
            }
            Pointer(PointerPhase.Pressed, 170, 0); Pointer(PointerPhase.Moved, 90, 20); Pointer(PointerPhase.Released, 90, 30);
            Assert.IsTrue(viewer.IsIndependentScrollActive, viewer.IndependentScrollReason);
            fixture.Render(); var initial = viewer.VerticalOffset;
            fixture.Wait(() => viewer.VerticalOffset > initial + 150, () => $"{viewer.IndependentScrollReason}; offset={viewer.VerticalOffset}; initial={initial}");
            Assert.IsTrue(viewer.IsIndependentScrollActive, viewer.IndependentScrollReason);
            Assert.IsTrue(viewer.GetValue(DrawingScrollViewer.VerticalOffsetProperty) > initial);
            var displayed = viewer.VerticalOffset; viewer.StopInertia();
            Assert.AreEqual(displayed, viewer.GetValue(DrawingScrollViewer.VerticalOffsetProperty), 1e-6);
            Assert.AreEqual(displayed, viewer.VerticalOffset, 1e-6);
            Assert.IsFalse(viewer.IsInertiaActive); Assert.AreEqual(0, fixture.Feature.NativeLayers.ActiveLayerCount);
            Assert.IsNull(items.IndependentDisplayTransform);
            Assert.IsTrue(items.ItemContainers.Count() < 60, "Restoring the normal viewport must not retain the prepared realization window.");
        });
    }

    [TestMethod]
    public void HorizontalVirtualizedListScrollsIndependentlyAlongX()
    {
        TestSnapshots.Create().Capture(Host.FrameInfo, drawing =>
        {
            using var fixture = new Fixture(drawing);
            using var items = new DrawingVirtualizingItemsControl { ItemsSource = Enumerable.Range(0, 400).ToArray(),
                ItemTemplate = new DrawingDataTemplate(item => new DrawingBorder { Width = 40 + (int)item! % 5 * 10, Height = 24 }),
                ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingVirtualizingStackPanel { Orientation = Orientation.Horizontal }) };
            using var viewer = new DrawingScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Width = 260, Height = 40, Items = items, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            DrawingComposition.SetAnimationMode(viewer, DrawingAnimationMode.Auto);
            DrawingComposition.SetRasterization(viewer, DrawingAnimationRasterization.CachedPixels);
            fixture.Scene.Content = viewer; fixture.Render();
            void Pointer(PointerPhase phase, double x, double stamp)
            {
                var args = new PointerEventArgs(phase, PointerDeviceType.Touch) { PointerId = 9, X = x, Y = 20, Timestamp = stamp };
                if (phase == PointerPhase.Pressed) fixture.Scene.OnPointerPressed(args);
                else if (phase == PointerPhase.Moved) fixture.Scene.OnPointerMoved(args);
                else fixture.Scene.OnPointerReleased(args);
            }
            Pointer(PointerPhase.Pressed, 230, 0); Pointer(PointerPhase.Moved, 130, 20); Pointer(PointerPhase.Released, 130, 30);
            Assert.IsTrue(viewer.IsIndependentScrollActive, viewer.IndependentScrollReason);
            fixture.Render(); var initial = viewer.HorizontalOffset;
            fixture.Wait(() => viewer.HorizontalOffset > initial + 150, () => $"{viewer.IndependentScrollReason}; offset={viewer.HorizontalOffset}; initial={initial}");
            Assert.AreEqual(0d, viewer.VerticalOffset);
            Assert.IsTrue(viewer.GetValue(DrawingScrollViewer.HorizontalOffsetProperty) > initial);
            var displayed = viewer.HorizontalOffset; viewer.StopInertia();
            Assert.AreEqual(displayed, viewer.GetValue(DrawingScrollViewer.HorizontalOffsetProperty), 1e-6);
            Assert.AreEqual(displayed, viewer.HorizontalOffset, 1e-6);
            Assert.IsNull(items.IndependentDisplayTransform);
            Assert.IsTrue(items.ItemContainers.Count() < 40, "Restoring the normal viewport must not retain the prepared realization window.");
        });
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly Host Host;
        internal readonly DrawingScene Scene = new(null);
        internal readonly GpuIndependentCompositionFeature Feature;
        internal readonly Presenter Gpu = new();
        private readonly ConcurrentQueue<Action> _callbacks = new();
        private readonly IRenderSurfaceRenderer _renderer;
        private bool _framePending;
        internal Fixture(IDrawingContext drawing, bool shareOwner = false)
        {
            Host = new Host(drawing);
            Feature = new(Host, "directed worker fixture", () => Gpu, (info, paint) =>
            {
                if (shareOwner)
                {
                    using var state = drawing.Save();
                    paint(drawing);
                    return new byte[info.PixelWidth * info.PixelHeight * 4];
                }
                return TestSnapshots.Create().Capture(info, paint).CopyRgba32Pixels();
            }, _callbacks.Enqueue);
            Host.Feature = Feature; Wait(() => Feature.IsReady);
            _renderer = Scene.CreateRenderer(); _renderer.Attach(Host); _renderer.Resize(Host.Info); Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty);
            Scene.Invalidated += (_, _) => _framePending = true;
        }
        internal void Render() { _framePending = false; _renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); }
        internal void Wait(Func<bool> ready, Func<string>? failure = null)
        {
            var deadline = Environment.TickCount64 + 5000;
            while (true)
            {
                // Pump before sampling. Draining callbacks after success can advance to another frame.
                while (_callbacks.TryDequeue(out var action)) action();
                if (ready()) return;
                if (Environment.TickCount64 >= deadline) Assert.Fail(failure?.Invoke() ?? "Independent execution did not reach the expected state.");
                if (_framePending) Render();
                Thread.Sleep(1);
            }
        }
        public void Dispose() { _renderer.Detach(); Scene.Dispose(); Feature.Dispose(); Host.Dispose(); }
    }
    private sealed class Host(IDrawingContext drawing) : IRenderSurfaceHost, IRenderSurface, IDrawingSurfaceFeature, IRenderSurfaceTextInputFeature
    {
        internal IRenderSurfaceIndependentCompositionFeature? Feature;
        internal Rect? Caret; internal int CaretWrites;
        public IRenderSurface Surface => this;
        public IPlatformView PlatformView => null!;
        public bool IsVisible => true;
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info => FrameInfo;
        internal static RenderSurfaceInfo FrameInfo { get; } = new(new Size(1100, 760), 1925, 1330, 1.75, 1);
        public event EventHandler? StateChanged { add { } remove { } }
        public event EventHandler? Frame { add { } remove { } }
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature
            => typeof(T) == typeof(IRenderSurfacePresentedTextInputFeature) ? PresentedTextInputFeature.ForHost(this) as T : Feature as T ?? this as T;
        // The IME case shares its layout owner with the independent layer.
        public IDrawingSession BeginDraw() => new Session(drawing);
        private sealed class Session(IDrawingContext context) : IDrawingSession
        {
            public IDrawingContext Context => context;
            public void Dispose() { }
        }
        public IDisposable BindTextInput(Action<TextInputEventArgs> committed, Action<TextCompositionEventArgs> composing) => new Empty();
        public void SetCaretBounds(Rect? bounds) { Caret = bounds; CaretWrites++; }
        public void RequestFrame() { } public void CancelFrame() { } public void SetFrame(Rect bounds) { } public void Dispose() { }
        private sealed class Empty : IDisposable { public void Dispose() { } }
    }
    private sealed class Presenter : IGpuCompositionPresenter, IGpuCompositionTreePresenter, IGpuCompositionPresentationStatus
    {
        internal volatile bool DropFrames;
        public bool LastFramePresented => !DropFrames;
        private readonly object _gate = new(); private GpuCompositionLayerFrame _last;
        internal GpuCompositionLayerFrame Last { get { lock (_gate) return _last; } }
        public void Initialize(RenderSurfaceInfo info) { } public void Resize(RenderSurfaceInfo info) { }
        public void Upload(int id, int width, int height, byte[] pixels) { } public void Remove(int id) { }
        public void Present(GpuCompositionLayerFrame[] frames, int count, RenderSurfaceInfo info) { if (count > 0) lock (_gate) _last = frames[0]; }
        public void PresentTree(GpuCompositionLayerFrame[] frames, int count, RenderSurfaceInfo info) => Present(frames, count, info);
        public void Dispose() { }
    }
}
