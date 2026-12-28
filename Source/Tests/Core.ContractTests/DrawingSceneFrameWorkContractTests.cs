using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

// Reuse the deterministic drawing surface; no platform event loop or runtime is initialized.
public partial class DrawingSceneContractTests
{
    [TestMethod]
    public void GenericFrameWorkRunsBeforePaintAndNestedWorkWaitsForAnotherFrame()
    {
        using var scene = Scene(); var renderer = scene.CreateRenderer(); var surface = new Surface();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            var calls = new List<int>(); var cancelled = 0;
            using var lease = ((IDrawingFrameScheduler)scene).ScheduleBeforeRender(() =>
            {
                Assert.AreEqual(0, surface.Begins); calls.Add(1);
                scene.ScheduleBeforeRender(() => calls.Add(2));
            }, () => cancelled++);
            Assert.IsNotNull(lease); Assert.AreEqual(0, calls.Count);
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); CollectionAssert.AreEqual(new[] { 1 }, calls);
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero)); CollectionAssert.AreEqual(new[] { 1, 2 }, calls);
            lease.Dispose(); Assert.AreEqual(0, cancelled);
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void PendingLayoutRetestsTheStationaryPointerOnceBeforePaint()
    {
        using var scene = Scene();
        var stack = new DrawingStack();
        var first = new DrawingButton { Height = 20, Cursor = CursorShape.Hand };
        var second = new DrawingButton { Height = 20, Cursor = CursorShape.Cross };
        stack.Children.Add(first);
        stack.Children.Add(second);
        for (var i = 0; i < 30; i++) stack.Children.Add(new DrawingButton { Height = 20 });
        scene.Content = stack;
        var renderer = scene.CreateRenderer();
        var surface = new Surface();
        renderer.Attach(surface);
        try
        {
            renderer.Resize(surface.Info);
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 10, Y = 25, PointerId = 0 });
            Assert.AreEqual(CursorShape.Cross, scene.CurrentCursor);
            var preparationCount = 0;
            using var observer = RenderPerformanceDiagnostics.Subscribe(sample =>
            {
                if (sample.Stage == "Scene.Input.PrepareHitTest") preparationCount++;
            });
            foreach (var child in stack.Children) { ((DrawingButton)child).Width = 120; ((DrawingButton)child).HorizontalAlignment = HorizontalAlignment.Left; }
            first.Height = 40;
            Assert.AreEqual(0, preparationCount);

            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(CursorShape.Hand, scene.CurrentCursor);
            Assert.IsTrue(first.IsPointerOver);
            Assert.IsFalse(second.IsPointerOver);
            Assert.IsTrue(preparationCount <= 3, $"One layout flush should retest the pointer, saw {preparationCount} preparations.");
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void GenericFrameWorkWithoutRendererUsesSynchronousFallbackAndRejectsNullCallbacks()
    {
        using var scene = Scene();
        Assert.IsNull(scene.ScheduleBeforeRender(() => Assert.Fail("No renderer")));
        Assert.ThrowsExactly<ArgumentNullException>(() => scene.ScheduleBeforeRender(null!));
    }
    [TestMethod]
    public void CancellingAndDetachingReleaseCallbacksOnceAndDoNotReplayAfterReattach()
    {
        using var scene = Scene(); var renderer = scene.CreateRenderer(); var surface = new Surface();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        var runs = 0; var cancellations = 0;
        var lease = scene.ScheduleBeforeRender(() => runs++, () => cancellations++)!;
        lease.Dispose(); lease.Dispose(); Assert.AreEqual(1, cancellations);
        var detached = scene.ScheduleBeforeRender(() => runs++, () => cancellations++)!;
        renderer.Detach(); detached.Dispose(); Assert.AreEqual(2, cancellations);
        renderer.Attach(surface); renderer.Resize(surface.Info);
        try { renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual(0, runs); }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void FrameCallbackFailureDoesNotStrandOtherTasksOrPreventTheNextFrame()
    {
        using var scene = Scene(); var renderer = scene.CreateRenderer(); var surface = new Surface();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            var calls = 0; scene.ScheduleBeforeRender(() => throw new InvalidOperationException("task"));
            scene.ScheduleBeforeRender(() => calls++);
            Assert.Throws<Exception>(() => renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)));
            Assert.AreEqual(1, calls);
            scene.ScheduleBeforeRender(() => calls++); renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual(2, calls);
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void DetachDuringFrameWorkCancelsTheRemainingSnapshot()
    {
        using var scene = Scene(); var renderer = scene.CreateRenderer(); var surface = new Surface();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        var runs = 0; var cancellations = 0;
        scene.ScheduleBeforeRender(renderer.Detach);
        scene.ScheduleBeforeRender(() => runs++, () => cancellations++);
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(0, runs); Assert.AreEqual(1, cancellations);
        Assert.AreEqual(0, surface.Begins, "Do not start paint on a detached host.");
    }
    [TestMethod]
    public void ThrowingCancellationStillReleasesTheOtherTasksAndSceneChildren()
    {
        var scene = Scene(); var renderer = scene.CreateRenderer(); var surface = new Surface();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        var cancelled = 0; using var child = new DrawingPanel(); scene.Children.Add(child);
        scene.ScheduleBeforeRender(() => Assert.Fail(), () => throw new InvalidOperationException("cancel"));
        scene.ScheduleBeforeRender(() => Assert.Fail(), () => cancelled++);
        Assert.Throws<Exception>(scene.Dispose); Assert.AreEqual(1, cancelled); Assert.IsNull(child.VisualParent);
        Assert.IsNull(scene.ScheduleBeforeRender(() => Assert.Fail())); renderer.Detach();
    }
    private static DrawingSpatialItemsControl SpatialCells() => new()
    {
        Layout = DrawingSpatialLayout.UniformGrid, Columns = 100, ItemWidth = 120, ItemHeight = 36,
        ItemsSource = Enumerable.Range(0, 100000).ToArray(), RealizationDiagnostics = new(),
        ItemTemplate = new DrawingDataTemplate(_ => new DrawingPanel())
    };
    private static PointerEventArgs WheelAtViewport(double dy, double dx = 0, ModifierKeys modifiers = ModifierKeys.None) =>
        new(PointerPhase.WheelChanged, PointerDeviceType.Mouse) { X = 20, Y = 20, DeltaY = dy, DeltaX = dx, Modifiers = modifiers };
    [TestMethod]
    public void SpatialWheelBurstPublishesLogicalOffsetsThenRealizesOnlyTheLastViewport()
    {
        using var scene = Scene(); using var cells = SpatialCells(); using var viewer = new DrawingScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = cells, Height = 90, Width = 240 };
        scene.Children.Add(viewer); var renderer = scene.CreateRenderer(); var surface = new Surface(); renderer.Attach(surface); renderer.Resize(surface.Info); scene.OnLoaded();
        try
        {
            viewer.Arrange(new Rect(0, 0, 240, 90)); scene.UpdateLayout(); renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            cells.RealizationDiagnostics!.Reset();
            for (var i = 0; i < 10; i++)
            { var wheel = WheelAtViewport(-120); scene.OnPointerWheelChanged(wheel); Assert.IsTrue(wheel.Handled); }
            Assert.AreEqual(1200d, viewer.VerticalOffset); Assert.AreEqual(0d, cells.Viewport.Y);
            Assert.AreEqual(0L, cells.RealizationDiagnostics.RealizationUpdates);
            Assert.AreEqual(1200d, viewer.VerticalScrollBar!.Value);
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(1200d, cells.Viewport.Y); Assert.AreEqual(1L, cells.RealizationDiagnostics.RealizationUpdates);
            Assert.IsTrue(cells.ItemContainers.Count < 40);
            var horizontal = WheelAtViewport(-120, modifiers: ModifierKeys.Ctrl); scene.OnPointerWheelChanged(horizontal);
            Assert.AreEqual(120d, viewer.HorizontalOffset); Assert.AreEqual(0d, cells.Viewport.X);
            renderer.Render(new(3, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual(120d, cells.Viewport.X);
        }
        finally { scene.OnUnloaded(); renderer.Detach(); }
    }
    [TestMethod]
    public void ExplicitScrollAndRefreshStaySynchronousAndOverridePendingInput()
    {
        using var scene = Scene(); using var cells = SpatialCells(); using var viewer = new DrawingScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = cells, Height = 90, Width = 240 };
        scene.Children.Add(viewer); var renderer = scene.CreateRenderer(); var surface = new Surface(); renderer.Attach(surface); renderer.Resize(surface.Info); scene.OnLoaded();
        try
        {
            viewer.Arrange(new Rect(0, 0, 240, 90)); scene.UpdateLayout();
            scene.OnPointerWheelChanged(WheelAtViewport(-120)); viewer.ScrollTo(50, 200);
            Assert.AreEqual(50d, cells.Viewport.X); Assert.AreEqual(200d, cells.Viewport.Y);
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual(200d, cells.Viewport.Y);
            scene.OnPointerWheelChanged(WheelAtViewport(-120)); viewer.RefreshViewport(); Assert.AreEqual(320d, cells.Viewport.Y);
            viewer.BringIntoView(new Rect(0, 0, 20, 20)); Assert.AreEqual(0d, cells.Viewport.Y); Assert.AreEqual(0d, cells.Viewport.X);
        }
        finally { scene.OnUnloaded(); renderer.Detach(); }
    }
    [TestMethod]
    public void ViewportRemovalAndContentReplacementCancelWorkWithoutRevivingOldContent()
    {
        using var scene = Scene(); using var cells = SpatialCells(); using var replacement = SpatialCells();
        using var viewer = new DrawingScrollViewer { Content = cells, Height = 90, Width = 240 };
        scene.Children.Add(viewer); var renderer = scene.CreateRenderer(); var surface = new Surface(); renderer.Attach(surface); renderer.Resize(surface.Info); scene.OnLoaded();
        try
        {
            viewer.Arrange(new Rect(0, 0, 240, 90)); scene.UpdateLayout();
            scene.OnPointerWheelChanged(WheelAtViewport(-120)); scene.Children.Remove(viewer);
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual(0d, cells.Viewport.Y);
            scene.Children.Add(viewer); viewer.Arrange(new Rect(0, 0, 240, 90)); scene.UpdateLayout(); Assert.AreEqual(120d, cells.Viewport.Y);
            scene.OnPointerWheelChanged(WheelAtViewport(-120)); viewer.Content = replacement; scene.UpdateLayout();
            var old = cells.Viewport; renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(old, cells.Viewport); Assert.AreEqual(0d, replacement.Viewport.Y); Assert.IsNull(cells.VisualParent);
        }
        finally { scene.OnUnloaded(); renderer.Detach(); }
    }
    [TestMethod]
    public void SpatialWithoutRendererRemainsSynchronousAndDisabledAxisDoesNotConsumeInput()
    {
        using var scene = Scene(); using var cells = SpatialCells(); using var viewer = new DrawingScrollViewer { Content = cells, Height = 90, Width = 240 };
        scene.Children.Add(viewer); viewer.Arrange(new Rect(0, 0, 240, 90)); scene.UpdateLayout();
        scene.OnPointerWheelChanged(WheelAtViewport(-120)); Assert.AreEqual(120d, cells.Viewport.Y); Assert.AreEqual(120d, viewer.VerticalScrollBar!.Value);
        viewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        var wheel = WheelAtViewport(-120, modifiers: ModifierKeys.Ctrl); scene.OnPointerWheelChanged(wheel);
        Assert.IsFalse(wheel.Handled); Assert.AreEqual(120d, viewer.VerticalOffset);
    }

    [TestMethod]
    [DataRow(10000)] [DataRow(100000)]
    public void ThemedSpatialViewportCoalescesInputWithHoverAndRetainsBoundedRealization(int count)
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var cells = SpatialCells(); cells.ItemsSource = Enumerable.Range(0, count).ToArray(); cells.ContainerRecycleLimit = 128;
        cells.ItemTemplate = new DrawingRecyclingDataTemplate(item => new DrawingButton { Content = "Cell " + item, Height = 34 },
            (root, item) => ((DrawingButton)root).Content = "Cell " + item, root => ((DrawingButton)root).Content = "");
        using var viewer = new DrawingScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = cells, Width = 640, Height = 180 };
        scene.Children.Add(viewer); var renderer = scene.CreateRenderer(); var surface = new FrameTextSurface();
        renderer.Attach(surface); renderer.Resize(surface.Info); scene.OnLoaded();
        try
        {
            viewer.Arrange(new(0, 0, 640, 180)); scene.UpdateLayout();
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            scene.OnPointerEntered(new(PointerPhase.Entered, PointerDeviceType.Mouse) { X = 50, Y = 20 });
            // Prime reveal/layout and recycling before comparing identical transitions.
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero)); viewer.ScrollTo(36); viewer.ScrollTo(0); scene.UpdateLayout();
            cells.RealizationDiagnostics!.Reset();
            for (var i = 0; i < 10; i++) scene.OnPointerWheelChanged(WheelAtViewport(-120));
            Assert.AreEqual(0d, cells.Viewport.Y); Assert.AreEqual(0L, cells.RealizationDiagnostics.RealizationUpdates);
            renderer.Render(new(3, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(1200d, cells.Viewport.Y); Assert.AreEqual(1L, cells.RealizationDiagnostics.RealizationUpdates);
            Assert.IsTrue(cells.ItemContainers.Count <= 56); Assert.IsTrue(cells.RecycledContainerCount <= 128);
            for (var i = 0; i < 10; i++) scene.OnPointerWheelChanged(WheelAtViewport(-120, modifiers: ModifierKeys.Ctrl));
            var x = cells.Viewport.X; Assert.AreEqual(0d, x);
            renderer.Render(new(4, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual(1200d, cells.Viewport.X);
            Assert.IsTrue(cells.ItemContainers.Count <= 64);
            Assert.AreEqual(2L, cells.RealizationDiagnostics.RealizationUpdates);
        }
        finally { scene.OnUnloaded(); renderer.Detach(); }
    }

    [TestMethod]
    public void HiddenAndUnmountedViewportsRetainAcceptedOffsetsButDisposedContentDoesNotReplay()
    {
        using var scene = Scene(); using var cells = SpatialCells(); using var viewer = new DrawingScrollViewer { Content = cells, Width = 240, Height = 90 };
        scene.Children.Add(viewer); var renderer = scene.CreateRenderer(); var surface = new Surface(); renderer.Attach(surface); renderer.Resize(surface.Info); scene.OnLoaded();
        try
        {
            viewer.Arrange(new(0, 0, 240, 90)); scene.UpdateLayout(); scene.OnPointerWheelChanged(WheelAtViewport(-120)); viewer.IsVisible = false;
            // Cancellation keeps the accepted offset. An explicit renderer layout is
            // still allowed to apply it, even while this viewport is hidden.
            Assert.AreEqual(120d, viewer.VerticalOffset); renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            viewer.IsVisible = true; scene.UpdateLayout(); Assert.AreEqual(120d, cells.Viewport.Y);
            scene.OnPointerWheelChanged(WheelAtViewport(-120)); scene.OnUnloaded();
            Assert.AreEqual(120d, cells.Viewport.Y); scene.OnLoaded(); scene.UpdateLayout(); Assert.AreEqual(240d, cells.Viewport.Y);
            scene.OnPointerWheelChanged(WheelAtViewport(-120)); viewer.Dispose(); var old = cells.Viewport;
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual(old, cells.Viewport); Assert.IsNull(cells.VisualParent);
        }
        finally { scene.OnUnloaded(); renderer.Detach(); }
    }

    [TestMethod]
    public void ThirdPartyViewportAndSchedulerWorkWithoutSceneOrConcreteSpatialControl()
    {
        using var root = new IndependentFrameRoot(); using var cells = new IndependentViewport();
        using var viewer = new DrawingScrollViewer { Content = cells, Width = 240, Height = 90 };
        root.Children.Add(viewer); root.Arrange(new(0, 0, 240, 90)); viewer.Arrange(new(0, 0, 240, 90)); root.OnLoaded(); root.UpdateLayout();
        try
        {
            for (var i = 0; i < 5; i++) DrawingInputRoutedEvents.RaisePointer(viewer, DrawingInputRoutedEvents.PointerWheelChanged, WheelAtViewport(-120));
            Assert.AreEqual(600d, viewer.VerticalOffset); Assert.AreEqual(0d, cells.Viewport.Y); Assert.AreEqual(1, root.Pending.Count);
            root.Flush(); Assert.AreEqual(600d, cells.Viewport.Y); Assert.AreEqual(0, root.Pending.Count);
            DrawingInputRoutedEvents.RaisePointer(viewer, DrawingInputRoutedEvents.PointerWheelChanged, WheelAtViewport(-120)); root.Children.Remove(viewer);
            Assert.AreEqual(0, root.Pending.Count); root.Flush(); Assert.AreEqual(600d, cells.Viewport.Y);
        }
        finally { root.OnUnloaded(); }
    }

    [TestMethod]
    public void BringPresentedElementIntoViewDoesNotMistakePendingOffsetForItsContentCoordinates()
    {
        using var scene = Scene(); using var cells = SpatialCells(); using var viewer = new DrawingScrollViewer { Content = cells, Width = 240, Height = 90 };
        scene.Children.Add(viewer); var renderer = scene.CreateRenderer(); var surface = new Surface(); renderer.Attach(surface); renderer.Resize(surface.Info); scene.OnLoaded();
        try
        {
            viewer.Arrange(new(0, 0, 240, 90)); scene.UpdateLayout(); var first = cells.ItemContainers[0];
            scene.OnPointerWheelChanged(WheelAtViewport(-120)); Assert.AreEqual(120d, viewer.VerticalOffset);
            viewer.BringIntoView(first); Assert.AreEqual(0d, viewer.VerticalOffset); Assert.AreEqual(0d, cells.Viewport.Y);
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual(0d, cells.Viewport.Y);
            scene.OnPointerWheelChanged(WheelAtViewport(-120)); viewer.BringIntoView(new Rect(10, 130, 20, 20));
            Assert.AreEqual(120d, cells.Viewport.Y, "An already logically visible request still commits pending input synchronously.");
        }
        finally { scene.OnUnloaded(); renderer.Detach(); }
    }

    [TestMethod]
    public void SpatialTouchMovesCoalesceAndReleaseCommitsBeforeStartingInertia()
    {
        using var scene = Scene(); using var cells = SpatialCells(); using var viewer = new DrawingScrollViewer { Content = cells, Width = 240, Height = 90 };
        scene.Children.Add(viewer); var renderer = scene.CreateRenderer(); var surface = new Surface(); renderer.Attach(surface); renderer.Resize(surface.Info); scene.OnLoaded();
        PointerEventArgs Touch(PointerPhase phase, double y, long stamp) => new(phase, PointerDeviceType.Touch) { X = 20, Y = y, PointerId = 5, Timestamp = stamp };
        try
        {
            viewer.Arrange(new(0, 0, 240, 90)); scene.UpdateLayout();
            scene.OnPointerPressed(Touch(PointerPhase.Pressed, 70, 100));
            scene.OnPointerMoved(Touch(PointerPhase.Moved, 40, 120)); scene.OnPointerMoved(Touch(PointerPhase.Moved, 10, 140));
            Assert.AreEqual(60d, viewer.VerticalOffset); Assert.AreEqual(0d, cells.Viewport.Y);
            scene.OnPointerReleased(Touch(PointerPhase.Released, 10, 145));
            Assert.AreEqual(60d, cells.Viewport.Y); Assert.IsTrue(viewer.IsInertiaActive);
            viewer.StopInertia(); renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual(60d, cells.Viewport.Y);
        }
        finally { scene.OnUnloaded(); renderer.Detach(); }
    }

    [TestMethod]
    public void DataGridUsesIndependentSchedulerAndCancelsPendingWorkOnTemplateReplacement()
    {
        using var root = new IndependentFrameRoot();
        using var grid = new DrawingDataGrid { Theme = null, Width = 240, Height = 180, ItemsSource = Enumerable.Range(0, 10000).ToArray(),
            Template = new DrawingControlTemplate(_ => new DrawingDataGridPresenter { Theme = null },
                context => context.RegisterName("PART_DataGridPresenter", context.Root)) };
        grid.Columns.Add(new DrawingDataGridTemplateColumn { Width = GridLength.Pixels(120),
            CellTemplate = new DrawingDataTemplate(_ => new DrawingPanel { Theme = null }) });
        root.Children.Add(grid); grid.ApplyTemplate(); root.Arrange(new(0, 0, 240, 180)); grid.Arrange(new(0, 0, 240, 180)); root.OnLoaded(); root.UpdateLayout();
        try
        {
            var part = grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter");
            var originalRows = part.RealizedRows.Select(row => row.ItemIndex).ToArray(); Assert.IsTrue(originalRows.Length > 0);
            for (var i = 0; i < 10; i++) DrawingInputRoutedEvents.RaisePointer(part, DrawingInputRoutedEvents.PointerWheelChanged, WheelAtViewport(-120));
            Assert.AreEqual(1200d, part.VerticalOffset); Assert.AreEqual(1, root.Pending.Count);
            CollectionAssert.AreEqual(originalRows, part.RealizedRows.Select(row => row.ItemIndex).ToArray());
            root.Flush(); Assert.IsTrue(part.RealizedRows.All(row => row.ItemIndex > 0));
            DrawingInputRoutedEvents.RaisePointer(part, DrawingInputRoutedEvents.PointerWheelChanged, WheelAtViewport(-120)); Assert.AreEqual(1, root.Pending.Count);
            var before = part.RealizedRows.Min(row => row.ItemIndex); root.Children.Remove(grid); Assert.AreEqual(0, root.Pending.Count);
            root.Children.Add(grid); root.UpdateLayout(); Assert.IsTrue(part.RealizedRows.Min(row => row.ItemIndex) > before);
            DrawingInputRoutedEvents.RaisePointer(part, DrawingInputRoutedEvents.PointerWheelChanged, WheelAtViewport(-120)); Assert.AreEqual(1, root.Pending.Count);
            grid.Template = new DrawingControlTemplate(_ => new DrawingDataGridPresenter { Theme = null },
                context => context.RegisterName("PART_DataGridPresenter", context.Root));
            grid.ApplyTemplate(); Assert.AreEqual(0, root.Pending.Count); Assert.IsTrue(part.IsDisposed);
            root.Flush(); Assert.AreEqual(0, part.RealizedRows.Count);
        }
        finally { root.OnUnloaded(); }
    }

    private sealed class IndependentViewport : DrawingItemsControl, IDrawingSpatialItemsControl
    {
        public Size Extent => new(12000, 36000);
        public Rect Viewport { get; private set; }
        public int CurrentIndex => -1;
        public void SetViewport(Rect viewport) => Viewport = viewport;
        public Rect GetItemBounds(int index) => new(0, index * 36, 120, 36);
        public int GetNeighbor(int index, Key direction) => -1;
        public bool FocusItem(int index) => false;
        protected override Size MeasureOverride(Size constraint) => constraint;
    }
    private sealed class IndependentFrameRoot : DrawingPanel, IDrawingRoot, IDrawingFrameScheduler
    {
        public readonly List<Work> Pending = new();
        public IDisposable? ScheduleBeforeRender(Action callback, Action? cancelled = null)
        { var work = new Work(this, callback, cancelled); Pending.Add(work); return work; }
        public void Flush() { foreach (var work in Pending.ToArray()) work.Run(); }
        public sealed class Work(IndependentFrameRoot owner, Action callback, Action? cancelled) : IDisposable
        {
            private bool _done;
            public void Run() { if (_done) return; _done = true; owner.Pending.Remove(this); callback(); }
            public void Dispose() { if (_done) return; _done = true; owner.Pending.Remove(this); cancelled?.Invoke(); }
        }
    }
    private sealed class FrameTextSurface : IRenderSurface, IDrawingSurfaceFeature, ITextLayoutContext
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(640, 180), 640, 180, 1, 1);
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw() => new Session(this);
        private sealed class Session(FrameTextSurface owner) : IDrawingSession
        { public IDrawingContext Context => owner; public void Dispose() { } }
        public TextLayout CreateTextLayout(TextLayoutRequest request) => new Layout(request);
        public void DrawTextLayout(TextLayout layout, Point origin, Color color) { }
        private sealed class Layout(TextLayoutRequest request) : TextLayout(request,
            new TextLayoutMetrics(new Size(Math.Min(request.Constraint.Width, request.Text.Length * 8), Math.Min(request.Constraint.Height, 18)), Array.Empty<TextLineMetrics>()))
        { protected override void DisposeCore() { } }
        public IDrawingState Save() => new State();
        private sealed class State : IDrawingState { public void Dispose() { } }
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void FillRectangle(Rect bounds, Color color) { }
        public void FillEllipse(Rect bounds, Color color) { }
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
    }
}
