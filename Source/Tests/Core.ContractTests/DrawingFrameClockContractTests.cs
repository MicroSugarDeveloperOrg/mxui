using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

public partial class DrawingSceneContractTests
{
    [TestMethod]
    public void FrameClockUsesGenericOwnerAndRunsBeforePaintWithNonnegativeDelta()
    {
        using var scene = Scene(); using var owner = new DrawingPanel(); scene.Children.Add(owner);
        var renderer = scene.CreateRenderer(); var surface = new Surface(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            var calls = 0; var cancellations = 0;
            using var frames = ((IDrawingFrameClock)scene).SubscribeFrames(owner, delta =>
            { Assert.AreEqual(TimeSpan.Zero, delta); Assert.AreEqual(0, surface.Begins); calls++; return false; }, () => cancellations++);
            Assert.IsNotNull(frames); Assert.AreEqual(0, calls);
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.FromSeconds(-1)));
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero)); frames.Dispose();
            Assert.AreEqual(1, calls); Assert.AreEqual(0, cancellations, "Completion is not cancellation.");
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void FrameClockCancellationAndNestedSubscriptionRespectTheFrameSnapshot()
    {
        using var scene = Scene(); using var owner = new DrawingPanel(); scene.Children.Add(owner);
        var calls = new List<int>(); var cancelled = 0; IDisposable? nested = null, peer = null;
        using var first = scene.SubscribeFrames(owner, _ =>
        {
            calls.Add(1); peer!.Dispose();
            nested = scene.SubscribeFrames(owner, _ => { calls.Add(3); return false; }); return false;
        });
        peer = scene.SubscribeFrames(owner, _ => { calls.Add(2); return true; }, () => cancelled++);
        scene.AdvanceFrameParticipants(TimeSpan.Zero); CollectionAssert.AreEqual(new[] { 1 }, calls);
        scene.AdvanceFrameParticipants(TimeSpan.Zero); CollectionAssert.AreEqual(new[] { 1, 3 }, calls);
        peer!.Dispose(); nested!.Dispose(); Assert.AreEqual(1, cancelled);
    }

    [TestMethod]
    public void FrameClockCallbackAndCancellationFailuresDoNotStrandPeers()
    {
        using var scene = Scene(); using var owner = new DrawingPanel(); scene.Children.Add(owner);
        var cancelled = 0; var calls = 0;
        using var bad = scene.SubscribeFrames(owner, _ => throw new InvalidOperationException("advance"),
            () => { cancelled++; throw new ArgumentException("cancel"); });
        using var good = scene.SubscribeFrames(owner, _ => { calls++; return true; });
        var error = Assert.ThrowsExactly<AggregateException>(() => scene.AdvanceFrameParticipants(TimeSpan.Zero));
        Assert.AreEqual(2, error.InnerExceptions.Count); Assert.AreEqual(1, cancelled); Assert.AreEqual(1, calls);
        scene.AdvanceFrameParticipants(TimeSpan.Zero); Assert.AreEqual(2, calls);
        bad!.Dispose(); Assert.AreEqual(1, cancelled);
    }

    [TestMethod]
    public void FrameClockReentryIsRejectedAndTheFollowingFrameStillRuns()
    {
        using var scene = Scene(); using var owner = new DrawingPanel(); scene.Children.Add(owner);
        using var reentry = scene.SubscribeFrames(owner, _ => { scene.AdvanceFrameParticipants(TimeSpan.Zero); return true; });
        Assert.ThrowsExactly<InvalidOperationException>(() => scene.AdvanceFrameParticipants(TimeSpan.Zero));
        var calls = 0; using var next = scene.SubscribeFrames(owner, _ => { calls++; return false; });
        scene.AdvanceFrameParticipants(TimeSpan.Zero); Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public void FrameClockRemovalDisposeUnloadAndRootMoveCancelExactlyOnce()
    {
        using var scene = Scene(); using var other = Scene(); using var wrapper = new DrawingPanel();
        using var owner = new DrawingPanel(); wrapper.Children.Add(owner); scene.Children.Add(wrapper); scene.OnLoaded();
        var cancellations = 0;
        IDisposable Lease() => scene.SubscribeFrames(owner, _ => { Assert.Fail("Cancelled work"); return true; }, () => cancellations++)!;
        var removed = Lease(); scene.Children.Remove(wrapper); removed.Dispose(); Assert.AreEqual(1, cancellations);
        other.Children.Add(wrapper); other.OnLoaded(); Assert.IsNull(scene.SubscribeFrames(owner, _ => true));
        other.Children.Remove(wrapper); scene.Children.Add(wrapper);
        var unloaded = Lease(); scene.OnUnloaded(); unloaded.Dispose(); Assert.AreEqual(2, cancellations);
        scene.OnLoaded(); var disposed = Lease(); owner.Dispose(); disposed.Dispose(); Assert.AreEqual(3, cancellations);
        Assert.IsNull(scene.SubscribeFrames(owner, _ => true));
    }

    [TestMethod]
    public void FrameClockDetachDuringCallbackCancelsTheRemainingSnapshotAndDoesNotPaint()
    {
        using var scene = Scene(); using var owner = new DrawingPanel(); scene.Children.Add(owner);
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        var runs = 0; var cancelled = 0;
        using var first = scene.SubscribeFrames(owner, _ => { renderer.Detach(); return true; }, () => cancelled++);
        using var second = scene.SubscribeFrames(owner, _ => { runs++; return true; }, () => cancelled++);
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual(0, runs); Assert.AreEqual(2, cancelled); Assert.AreEqual(0, surface.Begins);
        renderer.Attach(surface); renderer.Resize(surface.Info);
        try { renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual(0, runs); }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void FrameClockFocusCancellationPreservesBackgroundWorkAndCompletesCleanupOnFailure()
    {
        using var scene = Scene(); using var owner = new DrawingPanel(); scene.Children.Add(owner); scene.OnGotFocus(EventArgs.Empty);
        var cancellations = 0; var background = 0;
        using var bad = scene.SubscribeFrames(owner, _ => true, () => throw new InvalidOperationException("cancel"), DrawingFrameOptions.CancelOnFocusLost);
        using var input = scene.SubscribeFrames(owner, _ => { Assert.Fail("Lost focus"); return true; }, () => cancellations++, DrawingFrameOptions.CancelOnFocusLost);
        using var progress = scene.SubscribeFrames(owner, _ => { background++; return true; });
        Assert.ThrowsExactly<InvalidOperationException>(() => scene.OnLostFocus(EventArgs.Empty));
        Assert.IsFalse(scene.IsFocused); Assert.AreEqual(1, cancellations);
        scene.AdvanceFrameParticipants(TimeSpan.Zero); Assert.AreEqual(1, background);
    }

    [TestMethod]
    public void HiddenAncestorPausesBackgroundFramesWithoutIdleInvalidationsAndCancelsInteractions()
    {
        using var scene = Scene(); using var wrapper = new DrawingStack(); using var owner = new DrawingPanel { Width = 100, Height = 40 };
        wrapper.Children.Add(owner); scene.Content = wrapper;
        var renderer = scene.CreateRenderer(); var surface = new Surface(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            var calls = 0; var cancelled = 0; var invalidations = 0;
            using var frames = scene.SubscribeFrames(owner, _ => { calls++; return true; });
            using var input = scene.SubscribeFrames(owner, _ => true, () => cancelled++, DrawingFrameOptions.CancelWhenHidden);
            wrapper.IsVisible = false; scene.Invalidated += (_, _) => invalidations++;
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(0, calls); Assert.AreEqual(1, cancelled); Assert.AreEqual(0, invalidations);
            wrapper.IsVisible = true; invalidations = 0;
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(1, calls); Assert.IsTrue(invalidations > 0);
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void ProgressClockResumesAfterRendererReattachmentAndAncestorVisibilityChanges()
    {
        using var scene = Scene(); using var wrapper = new DrawingPanel();
        using var progress = new DrawingProgressBar { Theme = null, IsIndeterminate = true };
        scene.Children.Add(wrapper); wrapper.Children.Add(progress); scene.OnLoaded();
        wrapper.Arrange(new(0, 0, 100, 30)); progress.Arrange(new(0, 0, 100, 30));
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        void Frame(int n) => renderer.Render(new(n, TimeSpan.Zero, TimeSpan.FromMilliseconds(30)));
        try
        {
            Frame(1); var phase = progress.IndeterminatePhase; Assert.IsTrue(phase > 0);
            wrapper.IsVisible = false; Frame(2); Assert.AreEqual(phase, progress.IndeterminatePhase);
            wrapper.IsVisible = true; Frame(3); Assert.IsTrue(progress.IndeterminatePhase > phase);
            renderer.Detach(); phase = progress.IndeterminatePhase;
            renderer.Attach(surface); renderer.Resize(surface.Info); Frame(4); Frame(5);
            Assert.IsTrue(progress.IndeterminatePhase > phase, "Cold draw reacquires a cancelled lease even when the root is unchanged.");
            progress.IsIndeterminate = false; phase = progress.IndeterminatePhase; Frame(6); Assert.AreEqual(phase, progress.IndeterminatePhase);
        }
        finally { scene.OnUnloaded(); renderer.Detach(); }
    }

    [TestMethod]
    public void RepeatAndProgressUseAnIndependentClockWithoutKnowingDrawingScene()
    {
        using var root = new IndependentClockRoot(); using var repeat = new DrawingRepeatButton { Theme = null, Delay = 100, Interval = 50 };
        using var progress = new DrawingProgressBar { Theme = null, IsIndeterminate = true };
        root.Children.Add(repeat); root.Children.Add(progress); root.OnLoaded(); repeat.Arrange(new(0, 0, 80, 40));
        var clicks = 0; repeat.Click += (_, _) => clicks++; repeat.OnGotFocus(EventArgs.Empty); repeat.OnKeyDown(new(Key.Space));
        Assert.AreEqual(1, clicks); Assert.AreEqual(2, root.Subscriptions.Count);
        root.Advance(TimeSpan.FromMilliseconds(99)); Assert.AreEqual(1, clicks); Assert.IsTrue(progress.IndeterminatePhase > 0);
        root.Advance(TimeSpan.FromSeconds(30)); Assert.AreEqual(2, clicks, "At most one click per frame.");
        repeat.OnKeyUp(new(Key.Space)); Assert.AreEqual(1, root.Subscriptions.Count);
        root.Children.Remove(progress); Assert.AreEqual(0, root.Subscriptions.Count);
        root.Children.Add(progress); Assert.AreEqual(1, root.Subscriptions.Count);
        repeat.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Touch) { X = 10, Y = 10, PointerId = 2 }); Assert.AreEqual(3, clicks);
        repeat.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Touch) { X = 100, Y = 10, PointerId = 2 }); Assert.AreEqual(1, root.Subscriptions.Count);
        root.Advance(TimeSpan.FromSeconds(1)); Assert.AreEqual(3, clicks);
        repeat.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Touch) { X = 10, Y = 10, PointerId = 2 }); Assert.AreEqual(2, root.Subscriptions.Count);
        root.Advance(TimeSpan.FromSeconds(1)); Assert.AreEqual(4, clicks);
        repeat.ReleaseDrawingResources(); Assert.AreEqual(1, root.Subscriptions.Count); root.OnUnloaded(); Assert.AreEqual(0, root.Subscriptions.Count);
    }

    [TestMethod]
    public void ScrollInertiaUsesIndependentClockAndCancelsWhenRemoved()
    {
        using var root = new IndependentClockRoot(); using var content = new DrawingPanel { Theme = null, Height = 1000 };
        using var viewer = new DrawingScrollViewer { Theme = null, Content = content }; root.Children.Add(viewer); root.OnLoaded();
        viewer.Measure(200, 100); viewer.Arrange(new(0, 0, 200, 100));
        PointerEventArgs Pan(PointerPhase phase, double y, long stamp) => new(phase, PointerDeviceType.Touch) { X = 50, Y = y, PointerId = 1, Timestamp = stamp };
        DrawingInputRoutedEvents.RaisePointer(content, DrawingInputRoutedEvents.PointerPressed, Pan(PointerPhase.Pressed, 80, 100));
        DrawingInputRoutedEvents.RaisePointer(content, DrawingInputRoutedEvents.PointerMoved, Pan(PointerPhase.Moved, 20, 120));
        DrawingInputRoutedEvents.RaisePointer(content, DrawingInputRoutedEvents.PointerReleased, Pan(PointerPhase.Released, 20, 125));
        Assert.IsTrue(viewer.IsInertiaActive); Assert.AreEqual(1, root.Subscriptions.Count); var offset = viewer.VerticalOffset;
        root.Advance(TimeSpan.FromMilliseconds(16)); Assert.IsTrue(viewer.VerticalOffset > offset);
        root.Children.Remove(viewer); Assert.IsFalse(viewer.IsInertiaActive); Assert.AreEqual(0, root.Subscriptions.Count);
    }

    [TestMethod]
    public void FrameClockRejectsInvalidArgumentsAndSceneDisposalDoesNotPermitResubscription()
    {
        using var scene = Scene(); using var owner = new DrawingPanel(); scene.Children.Add(owner);
        Assert.ThrowsExactly<ArgumentNullException>(() => scene.SubscribeFrames(null!, _ => true));
        Assert.ThrowsExactly<ArgumentNullException>(() => scene.SubscribeFrames(owner, null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => scene.SubscribeFrames(owner, _ => true, options: (DrawingFrameOptions)4));
        var calls = 0;
        using var frames = scene.SubscribeFrames(owner, _ => true, () =>
        { calls++; Assert.IsNull(scene.SubscribeFrames(owner, _ => true)); });
        scene.Dispose(); frames!.Dispose(); Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public void TextSelectionAutoScrollUsesIndependentClockAndStopsOnTemplateRemoval()
    {
        using var root = new IndependentClockRoot();
        DrawingControlTemplate EditorTemplate() => new(_ => new DrawingTextBoxPresenter(),
            context => context.RegisterName("PART_TextPresenter", context.Root));
        using var box = new DrawingTextBox { Theme = null, Text = new string('x', 40), CaretIndex = 40, Template = EditorTemplate() };
        root.Children.Add(box); root.OnLoaded(); box.Arrange(new(0, 0, 60, 35)); box.OnGotFocus(EventArgs.Empty);
        var context = new FrameTextSurface();
        void Draw() => box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(context);
        PointerEventArgs Drag(PointerPhase phase, double x) => new(phase, PointerDeviceType.Mouse) { X = x, Y = 7, Button = MouseButton.Left, PointerId = 0 };
        Draw(); box.OnPointerPressed(Drag(PointerPhase.Pressed, 45)); box.OnPointerMoved(Drag(PointerPhase.Moved, -20)); Draw();
        var caret = box.Selection.Start; Assert.AreEqual(1, root.Subscriptions.Count);
        for (var i = 0; i < 20; i++) { root.Advance(TimeSpan.FromMilliseconds(50)); Draw(); }
        Assert.IsTrue(box.Selection.Start < caret);
        box.Template = EditorTemplate(); Assert.AreEqual(0, root.Subscriptions.Count);
        var stopped = box.Selection; root.Advance(TimeSpan.FromSeconds(1)); Draw(); Assert.AreEqual(stopped, box.Selection);
    }

    [TestMethod]
    public void DataGridEdgeDragUsesIndependentClockAndStopsWhenItsPresenterIsDetached()
    {
        using var root = new IndependentClockRoot();
        using var grid = new DrawingDataGrid { Theme = null, ItemsSource = Enumerable.Range(0, 100).ToArray() };
        for (var i = 0; i < 8; i++) grid.Columns.Add(new DrawingDataGridTemplateColumn { Header = "Column", Width = GridLength.Pixels(120),
            CellTemplate = new DrawingDataTemplate(_ => new DrawingPanel { Theme = null }) });
        using var presenter = new DrawingDataGridPresenter { Theme = null };
        root.Children.Add(presenter); presenter.Attach(grid); root.OnLoaded(); presenter.Arrange(new(0, 0, 240, 180));
        var header = DrawingTemplatedControl.EnumerateGeneratedTree(presenter).OfType<DrawingDataGridColumnHeader>().First();
        var firstColumn = grid.Columns[0]; root.CancelNextSubscription = true;
        presenter.PreviewColumnDrop(firstColumn, header, new Point(260, 15), presenterCoordinates: true);
        Assert.AreEqual(0, root.Subscriptions.Count); presenter.CompleteColumnDrop(firstColumn);
        Assert.AreSame(firstColumn, grid.Columns[0], "Synchronous cancellation must not publish a stale drop target.");
        presenter.PreviewColumnDrop(grid.Columns[0], header, new Point(260, 15), presenterCoordinates: true);
        Assert.AreEqual(1, root.Subscriptions.Count);
        root.Advance(TimeSpan.FromMilliseconds(16)); Assert.IsTrue(presenter.HorizontalOffset > 0);
        root.Children.Remove(presenter); Assert.AreEqual(0, root.Subscriptions.Count);
        var offset = presenter.HorizontalOffset; presenter.AdvanceDrag(TimeSpan.FromMilliseconds(16)); Assert.AreEqual(offset, presenter.HorizontalOffset);
    }

    [TestMethod]
    public void RepeatClockIsRetiredByTemplateReplacementAndNoClockHostStillAllowsImmediateActivation()
    {
        using var root = new IndependentClockRoot();
        using var repeat = new DrawingRepeatButton { Theme = null, Delay = 0, Template = new DrawingControlTemplate(_ => new DrawingPanel { Theme = null }) };
        root.Children.Add(repeat); root.OnLoaded(); repeat.Arrange(new(0, 0, 80, 40)); repeat.OnGotFocus(EventArgs.Empty);
        var clicks = 0; repeat.Click += (_, _) => clicks++;
        repeat.OnKeyDown(new(Key.Space)); Assert.AreEqual(1, root.Subscriptions.Count);
        repeat.Template = new DrawingControlTemplate(_ => new DrawingPanel { Theme = null }); Assert.AreEqual(0, root.Subscriptions.Count);
        root.Advance(TimeSpan.FromSeconds(1)); Assert.AreEqual(1, clicks);
        using var plain = new DrawingPanel(); using var noClock = new DrawingRepeatButton { Theme = null }; plain.Children.Add(noClock);
        noClock.Click += (_, _) => clicks++; plain.OnLoaded(); noClock.OnGotFocus(EventArgs.Empty); noClock.OnKeyDown(new(Key.Space));
        Assert.AreEqual(2, clicks, "A clock is optional, not a requirement for normal input."); noClock.OnKeyUp(new(Key.Space));
    }

    [TestMethod]
    public void ProgressTemplateReplacementKeepsExactlyOneClockLease()
    {
        using var root = new IndependentClockRoot();
        using var progress = new DrawingProgressBar { Theme = null, IsIndeterminate = true,
            Template = new DrawingControlTemplate(_ => new DrawingPanel { Theme = null }) };
        root.Children.Add(progress); root.OnLoaded(); Assert.AreEqual(1, root.Subscriptions.Count);
        for (var i = 0; i < 5; i++)
        {
            progress.Template = new DrawingControlTemplate(_ => new DrawingPanel { Theme = null });
            Assert.AreEqual(1, root.Subscriptions.Count); root.Advance(TimeSpan.FromMilliseconds(16));
        }
        progress.Dispose(); Assert.AreEqual(0, root.Subscriptions.Count);
    }

    [TestMethod]
    public void ClockCreationFailureDoesNotStrandARepeatPressAndCanBeRetried()
    {
        using var root = new IndependentClockRoot(); using var repeat = new DrawingRepeatButton { Theme = null, Delay = 0 };
        root.Children.Add(repeat); root.OnLoaded(); repeat.OnGotFocus(EventArgs.Empty);
        var clicks = 0; repeat.Click += (_, _) => clicks++;
        root.ThrowNextSubscription = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => repeat.OnKeyDown(new(Key.Space)));
        repeat.AdvanceRepeat(TimeSpan.FromSeconds(1)); Assert.AreEqual(0, clicks); Assert.AreEqual(0, root.Subscriptions.Count);
        repeat.OnKeyDown(new(Key.Space)); Assert.AreEqual(1, clicks); Assert.AreEqual(1, root.Subscriptions.Count);
        root.Advance(TimeSpan.FromMilliseconds(16)); Assert.AreEqual(2, clicks);
    }

    [TestMethod]
    public void CancellationDuringSubscriptionDoesNotRestoreACancelledLease()
    {
        using var root = new IndependentClockRoot(); using var repeat = new DrawingRepeatButton { Theme = null, Delay = 0 };
        using var progress = new DrawingProgressBar { Theme = null, IsIndeterminate = true };
        root.Children.Add(repeat); root.OnLoaded(); repeat.OnGotFocus(EventArgs.Empty);
        var clicks = 0; repeat.Click += (_, _) => clicks++;
        root.CancelNextSubscription = true; repeat.OnKeyDown(new(Key.Space));
        repeat.AdvanceRepeat(TimeSpan.FromSeconds(1)); Assert.AreEqual(0, clicks); Assert.AreEqual(0, root.Subscriptions.Count);
        root.CancelNextSubscription = true; root.Children.Add(progress); Assert.AreEqual(0, root.Subscriptions.Count);
        progress.Draw(new Context()); Assert.AreEqual(1, root.Subscriptions.Count, "A cold draw retries the cancelled registration.");
        root.Advance(TimeSpan.FromMilliseconds(16)); Assert.IsTrue(progress.IndeterminatePhase > 0);
    }

    // Alternative host, deliberately not IDrawingScene. No native timers or reflection.
    private sealed class IndependentClockRoot : DrawingPanel, IDrawingRoot, IDrawingFrameClock
    {
        public List<ClockLease> Subscriptions { get; } = new();
        public bool ThrowNextSubscription, CancelNextSubscription;
        public IDisposable? SubscribeFrames(IDrawingElement owner, Func<TimeSpan, bool> advance, Action? cancelled = null, DrawingFrameOptions options = DrawingFrameOptions.None)
        {
            if (ThrowNextSubscription) { ThrowNextSubscription = false; throw new InvalidOperationException("subscribe"); }
            var lease = new ClockLease(this, advance, cancelled); Subscriptions.Add(lease);
            if (CancelNextSubscription) { CancelNextSubscription = false; lease.Dispose(); }
            return lease;
        }
        public void Advance(TimeSpan delta) { foreach (var lease in Subscriptions.ToArray()) lease.Advance(delta); }
        public sealed class ClockLease(IndependentClockRoot root, Func<TimeSpan, bool> advance, Action? cancelled) : IDisposable
        {
            private IndependentClockRoot? _root = root;
            private Func<TimeSpan, bool>? _advance = advance;
            private Action? _cancelled = cancelled;
            public void Advance(TimeSpan delta) { if (_root is not null && !_advance!(delta)) Release(); }
            private Action? Release()
            { _root?.Subscriptions.Remove(this); _root = null; _advance = null; var cancel = _cancelled; _cancelled = null; return cancel; }
            public void Dispose() => Release()?.Invoke();
        }
    }
}
