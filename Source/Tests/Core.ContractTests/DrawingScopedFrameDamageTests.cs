using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingScopedFrameDamageTests
{
    [TestMethod]
    public void ZeroOpacityAnimationKeepsContinuingWithoutDamageAndReturnsToIdleAfterCompletion()
    {
        using var scene=new DrawingScene(); using var part=new DrawingBorder { Background=Brushes.Blue };
        scene.Children.Add(part); var surface=new Surface(); var renderer=scene.CreateRenderer();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            Paint(renderer); Paint(renderer);
            using var animation=scene.Animations.Start(part,DrawingElement.OpacityProperty,
                new DrawingDoubleTimeline(0,1,TimeSpan.FromMilliseconds(100)));
            var requests=0; scene.Invalidated+=(_,_)=>requests++;
            Paint(renderer); Assert.IsTrue(requests>0,"Zero current ink must not suppress the next animation frame.");
            requests=0;
            renderer.Render(new(2,TimeSpan.FromMilliseconds(50),TimeSpan.FromMilliseconds(50)));
            Assert.IsTrue(part.Opacity>0 && part.Opacity<1); Assert.IsTrue(requests>0);
            requests=0;
            renderer.Render(new(3,TimeSpan.FromMilliseconds(100),TimeSpan.FromMilliseconds(50)));
            Assert.IsFalse(scene.Animations.HasActiveAnimations); Assert.AreEqual(1d,part.Opacity);
            Assert.AreEqual(0,requests,"The final animation frame must not leave an unnecessary continuation.");
            using var frames=scene.SubscribeFrames(part,_=>true);
            Paint(renderer); // Consume the initial request.
            requests=0; Paint(renderer); Assert.IsTrue(requests>0,"Frame participants also own future work independently of current pixel damage.");
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void BatchReparentingPreservesPixelsFromTheOldBranch()
    {
        using var scene = new DrawingScene(); using var root = new DrawingPanel();
        using var left = new ContainedPanel(); using var right = new ContainedPanel(); using var child = new DrawingBorder();
        scene.Children.Add(root); root.Children.Add(left); root.Children.Add(right); right.Children.Add(child);
        scene.Arrange(new Rect(0, 0, 400, 200)); root.Arrange(new Rect(0, 0, 400, 200));
        left.Arrange(new Rect(0, 0, 100, 100)); right.Arrange(new Rect(250, 0, 100, 100)); child.Arrange(new Rect(0, 0, 20, 20));
        var tracker = new DrawingDamageTracker(); tracker.Capture(scene, tracker.Version);
        using (tracker.BeginUpdate(scene, root))
        {
            tracker.Record(scene, child); right.Children.Remove(child); left.Children.Add(child);
            tracker.Record(scene, left);
        }
        Assert.IsNotNull(tracker.Pending);
        Assert.IsTrue(tracker.Pending!.Value.Left <= 0 && tracker.Pending.Value.Right >= 270,
            "A new ancestor must not prune a child's old pixels in the previous branch.");
    }
    private sealed class ContainedPanel : DrawingPanel, IDrawingContainer
    {
        protected override bool ContainsChildMeasureInvalidation => true;
        protected override bool ContainsChildArrangeInvalidation => true;
        internal int Reads;
        IDrawingElementCollection IDrawingContainer.Children { get { Reads++; return Children; } }
    }
    [TestMethod]
    public void SeparateVisualChangesKeepTheirUnionInsteadOfAncestorInk()
    {
        using var scene = new DrawingScene(); using var parent = new DrawingPanel();
        using var left = new DrawingBorder(); using var right = new DrawingBorder();
        scene.Children.Add(parent); parent.Children.Add(left); parent.Children.Add(right);
        scene.Arrange(new Rect(0, 0, 400, 200)); parent.Arrange(new Rect(0, 0, 400, 200));
        left.Arrange(new Rect(10, 10, 20, 20)); right.Arrange(new Rect(60, 10, 20, 20));
        var tracker = new DrawingDamageTracker(); tracker.Capture(scene, tracker.Version);
        using (tracker.BeginUpdate(scene, scene))
        {
            tracker.Record(scene, left); tracker.Record(scene, right); tracker.Record(scene, left);
        }
        Assert.AreEqual(new Rect(10, 10, 70, 20), tracker.Pending, "Multiple selections must not invalidate a large document or scene background.");
    }
    [TestMethod]
    public void ListSelectionDamagesChangedRowsAndPublishesOffscreenSelection()
    {
        TestAppContext.EnsureInitialized();
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var list = new DrawingListBox
        {
            ItemsSource = Enumerable.Range(0, 50).ToArray(),
            ItemExtent = 24,
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingBorder())
        };
        scene.Styles.Add(new AntDesignTheme());
        scene.Content = list;
        var surface = new Surface();
        var renderer = scene.CreateRenderer();
        renderer.Attach(surface);
        try
        {
            renderer.Resize(surface.Info);
            scene.OnLoaded();
            Paint(renderer); Paint(renderer);
            var semantics = (IDrawingSemanticInvalidationSource)scene;
            semantics.ConsumeSemanticInvalidation();

            list.SelectedIndex = 40;
            Assert.IsTrue(semantics.ConsumeSemanticInvalidation());
            Assert.IsFalse(scene.HasPendingDamage, "Changing virtual selection must publish semantics without repainting the whole list.");
            list.Select(1);
            Paint(renderer, scene.PendingDamage);
            list.Select(3);
            Assert.IsNotNull(scene.PendingDamage);
            Assert.IsLessThan(100d, scene.PendingDamage.Value.Height, "Only the old and new realized rows should contribute damage.");
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void AntDesignGridCellFocusDoesNotChangeItsLayout()
    {
        TestAppContext.EnsureInitialized();
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var cell = new DrawingDataGridCell { Width = 160, Height = 36 };
        scene.Styles.Add(new AntDesignTheme());
        scene.Content = cell;
        var surface = new Surface();
        var renderer = scene.CreateRenderer();
        renderer.Attach(surface);
        try
        {
            renderer.Resize(surface.Info);
            scene.OnLoaded();
            Paint(renderer); Paint(renderer);
            Assert.IsTrue(cell.IsMeasureValid);
            Assert.AreEqual(Thickness.Zero, cell.BorderThickness);
            var bounds = cell.LayoutRect;
            var presenter = (DrawingDataGridCellPresenter)cell.TemplateRoot!;
            Assert.IsTrue(presenter.IsMeasureValid);

            cell.IsCurrent = true;
            Assert.IsTrue(cell.IsMeasureValid);
            Assert.IsTrue(presenter.IsMeasureValid);
            Assert.AreEqual(new Thickness(1), cell.BorderThickness);
            Assert.IsNotNull(cell.BorderBrush);
            Assert.AreEqual(bounds, cell.LayoutRect);
            Assert.IsNotNull(scene.PendingDamage);
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void EmptyBatchesDoNotRecordDamageOrAdvanceEffectEpochs()
    {
        using var scene = new DrawingScene(); using var parent = new DrawingPanel(); scene.Children.Add(parent);
        scene.Arrange(new Rect(0, 0, 400, 200)); parent.Arrange(new Rect(10, 10, 100, 50));
        parent.Effects = new DrawingEffectChain(new DrawingBlurEffect(1));
        var tracker = new DrawingDamageTracker(); tracker.Capture(scene, tracker.Version);
        var version = tracker.Version; var epoch = ((IDrawingRenderRevision)parent).EffectEpoch;
        using (tracker.BeginUpdate(scene, parent)) { }
        Assert.AreEqual(version, tracker.Version); Assert.AreEqual(epoch, ((IDrawingRenderRevision)parent).EffectEpoch);
        Assert.IsFalse(tracker.HasPending);
    }
    [TestMethod]
    public void PreparationWithinLayoutBoundaryKeepsVisualOnlyDamageLocal()
    {
        using var scene = new DrawingScene(); using var parent = new ContainedPanel(); using var part = new PreparingPart();
        scene.Children.Add(parent); parent.Children.Add(part);
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            parent.Arrange(new Rect(0, 0, 200, 100)); part.Arrange(new Rect(10, 10, 30, 20)); Paint(renderer); Paint(renderer);
            part.Preparing = () => { part.Preparing = null; part.Background = Brushes.Blue; };
            part.InvalidateVisual(); var damage = scene.PendingDamage;
            Assert.IsNotNull(damage); Assert.IsTrue(damage!.Value.Right < 100);
            var notifications = 0; scene.Invalidated += (_, _) => notifications++;
            Paint(renderer, damage); Assert.AreEqual(0, notifications, "Visual-only preparation must not widen damage to the whole viewport.");
            parent.Reads = 0;
            var prior = RenderPerformanceDiagnostics.Sink; var records = 0;
            try
            {
                RenderPerformanceDiagnostics.Sink = (stage, _, _) => { if (stage == "Scene.Damage.Record") records++; };
                Paint(renderer); Assert.AreEqual(0, records, "Stable preparation should not manufacture damage.");
            }
            finally { RenderPerformanceDiagnostics.Sink = prior; }
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void PreparationMetricsWithinBoundaryCaptureOneFinalSubtree()
    {
        using var scene = new DrawingScene(); using var parent = new ContainedPanel();
        var parts = Enumerable.Range(0, 20).Select(_ => new PreparingPart()).ToArray();
        scene.Children.Add(parent); foreach (var part in parts) parent.Children.Add(part);
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            parent.Arrange(new Rect(0, 0, 200, 100)); foreach (var part in parts) part.Arrange(new Rect(0, 0, 20, 20));
            Paint(renderer); Paint(renderer);
            foreach (var part in parts) part.Preparing = () => { part.Preparing = null; part.InvalidateMeasure(); };
            parent.Reads = 0; Paint(renderer);
            Assert.IsTrue(parent.Reads < 10, $"Capture final metrics as one subtree, rather than rescanning for each of 20 participants. Reads={parent.Reads}.");
        }
        finally { renderer.Detach(); foreach (var part in parts) part.Dispose(); }
    }
    private sealed class DerivedPresenter : DrawingDataGridPresenter { }
    [TestMethod]
    public void FullRepaintStillAdvancesEveryEnclosingEffectEpoch()
    {
        using var scene = new DrawingScene(); using var outer = new DrawingPanel();
        using var inner = new DrawingBorder(); using var child = new DrawingBorder();
        scene.Children.Add(outer); outer.Children.Add(inner); inner.Child = child;
        outer.Effects = new DrawingEffectChain(new DrawingBlurEffect(1));
        inner.Effects = new DrawingEffectChain(new DrawingBlurEffect(2));
        var tracker = new DrawingDamageTracker();
        var outerEpoch = ((IDrawingRenderRevision)outer).EffectEpoch;
        var innerEpoch = ((IDrawingRenderRevision)inner).EffectEpoch;
        tracker.Record(scene, child);
        Assert.AreNotEqual(outerEpoch, ((IDrawingRenderRevision)outer).EffectEpoch);
        Assert.AreNotEqual(innerEpoch, ((IDrawingRenderRevision)inner).EffectEpoch);
        Assert.IsNull(tracker.Pending); Assert.IsTrue(tracker.HasPending);
    }

    [TestMethod]
    public void NestedBatchesPreserveEffectEpochsAndUnrelatedDamage()
    {
        using var scene = new DrawingScene(); using var parent = new DrawingPanel();
        using var child = new DrawingBorder(); using var outside = new DrawingBorder();
        scene.Children.Add(parent); parent.Children.Add(child); scene.Children.Add(outside);
        scene.Arrange(new Rect(0, 0, 400, 200)); parent.Arrange(new Rect(20, 30, 100, 50));
        child.Arrange(new Rect(4, 5, 20, 20)); outside.Arrange(new Rect(300, 10, 20, 20));
        parent.Effects = new DrawingEffectChain(new DrawingBlurEffect(1));
        var tracker = new DrawingDamageTracker(); tracker.Capture(scene, tracker.Version);
        using (tracker.BeginUpdate(scene, parent))
        using (tracker.BeginUpdate(scene, child))
        {
            var epoch = ((IDrawingRenderRevision)parent).EffectEpoch;
            tracker.Record(scene, child); Assert.AreNotEqual(epoch, ((IDrawingRenderRevision)parent).EffectEpoch);
            outside.RenderTransform = DrawingTransform.Translation(20, 0); tracker.Record(scene, outside);
            Assert.IsTrue(tracker.Pending!.Value.Right >= 340, "An unrelated branch is never suppressed by a virtualizer batch.");
        }
        Assert.IsNotNull(tracker.Pending); tracker.Capture(scene, tracker.Version); Assert.IsFalse(tracker.HasPending);
    }
    [TestMethod]
    public void HiddenRecycledDescendantsUseAncestorOldInkThenRemainClean()
    {
        using var scene = new DrawingScene(); using var parent = new DrawingPanel(); using var child = new DrawingBorder();
        scene.Children.Add(parent); parent.Children.Add(child); scene.Arrange(new Rect(0, 0, 400, 200));
        parent.Arrange(new Rect(20, 30, 100, 50)); child.Arrange(new Rect(4, 5, 20, 20));
        var tracker = new DrawingDamageTracker(); tracker.Capture(scene, tracker.Version);
        parent.IsVisible = false; tracker.Record(scene, child);
        Assert.IsNotNull(tracker.Pending); Assert.IsTrue(tracker.Pending!.Value.Right >= 120, "Old ancestor ink still needs erasing.");
        tracker.Capture(scene, tracker.Version); tracker.Record(scene, child);
        Assert.IsFalse(tracker.HasPending, "An already hidden template has neither old nor new pixels.");
    }
    [TestMethod, DataRow(false), DataRow(true)]
    public void OnlyBuiltInGridViewportContainsChildLayoutInvalidation(bool derived)
    {
        using var parent = new DrawingPanel();
        using var viewport = derived ? new DerivedPresenter() : new DrawingDataGridPresenter();
        using var child = new DrawingBorder(); parent.Children.Add(viewport); viewport.Children.Add(child);
        void Layout() { parent.Measure(400, 200); parent.Arrange(new Rect(0, 0, 400, 200)); viewport.Measure(100, 100); viewport.Arrange(new Rect(0, 0, 100, 100)); }
        Layout(); Assert.IsTrue(parent.IsMeasureValid); child.InvalidateMeasure();
        Assert.AreEqual(!derived, parent.IsMeasureValid);
        Layout(); child.InvalidateArrange(); Assert.AreEqual(!derived, parent.IsLayoutValidFor(new Rect(0, 0, 400, 200)));
        Layout(); viewport.InvalidateMeasure(); Assert.IsFalse(parent.IsMeasureValid, "Direct viewport changes always propagate.");
    }
    private sealed class CountingPanel : DrawingPanel, IDrawingContainer
    {
        public int Reads;
        public override Type? ChildClipStateOwner => typeof(CountingPanel);
        IDrawingElementCollection IDrawingContainer.Children { get { Reads++; return Children; } }
    }
    [TestMethod]
    public void VirtualizerBatchCapturesOldAndFinalInkWithoutWalkingTransientTemplates()
    {
        using var scene = new DrawingScene(); using var parent = new CountingPanel();
        scene.Children.Add(parent); scene.Arrange(new Rect(0, 0, 400, 200)); parent.Arrange(new Rect(20, 30, 100, 50));
        var tracker = new DrawingDamageTracker(); tracker.Capture(scene, tracker.Version);
        using (tracker.BeginUpdate(scene, parent))
        {
            parent.Reads = 0;
            parent.RenderTransform = DrawingTransform.Translation(180, 0);
            for (var i = 0; i < 10; i++) tracker.Record(scene, parent);
            Assert.AreEqual(0, parent.Reads, "Transient template mutations are captured at the end of the synchronous batch.");
        }
        Assert.IsTrue(parent.Reads > 0); Assert.IsTrue(tracker.Pending!.Value.Right >= 300);
        tracker.Capture(scene, tracker.Version);
        using var unknown = new DrawingPanel { ClipToBounds = false };
        var batch = tracker.BeginUpdate(scene, parent);
        parent.Children.Add(unknown); unknown.Arrange(new Rect(0, 0, 20, 20)); tracker.Record(scene, unknown);
        batch.Dispose(); batch.Dispose();
        Assert.AreEqual(new Rect(200, 30, 100, 50), tracker.Pending, "The completed tree bounds unknown ink by the actual ancestor clip.");
    }
    private sealed class PreparingPart : DrawingElement, IDrawingRenderPreparation
    {
        internal Action? Preparing, Painting;
        internal bool KeepPreparing;
        public bool PrepareRender(IDrawingContext context) { Preparing?.Invoke(); return KeepPreparing; }
        protected override void OnDraw(IDrawingContext context) => Painting?.Invoke();
    }
    [TestMethod]
    public void NonConvergingPreparationRetainsItsFollowUpFrame()
    {
        using var scene = new DrawingScene(); using var part = new PreparingPart(); scene.Children.Add(part);
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            part.Arrange(new Rect(10, 10, 40, 30)); Paint(renderer); Paint(renderer);
            part.KeepPreparing = true; var changes = 0;
            part.Preparing = () => part.Background = ++changes % 2 == 0 ? Brushes.Blue : Brushes.Red;
            part.InvalidateVisual(); var notifications = 0; scene.Invalidated += (_, _) => notifications++;
            Paint(renderer); Assert.AreEqual(3, changes); Assert.IsTrue(notifications > 0); Assert.IsNull(scene.PendingDamage);
        }
        finally { renderer.Detach(); }
    }
    [TestMethod, DataRow(false), DataRow(true)]
    public void CoveredPreparationIsConsumedButPaintMutationStillRequestsRepair(bool partial)
    {
        using var scene = new DrawingScene(); using var part = new PreparingPart(); scene.Children.Add(part);
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            part.Arrange(new Rect(10, 10, 50, 30)); Paint(renderer); Paint(renderer);
            part.Preparing = () => { part.Preparing = null; part.Background = Brushes.Blue; };
            part.InvalidateVisual(); var damage = partial ? scene.PendingDamage : null;
            var notifications = 0; scene.Invalidated += (_, _) => notifications++;
            Paint(renderer, damage); Assert.AreEqual(0, notifications, "Covered preparation is already presented.");
            part.InvalidateVisual(); Assert.IsNotNull(scene.PendingDamage);
            part.Painting = () => { part.Painting = null; part.Background = Brushes.Red; };
            notifications = 0; Paint(renderer, scene.PendingDamage);
            Assert.IsTrue(notifications > 0); Assert.IsNull(scene.PendingDamage, "OnDraw mutations must keep their follow-up frame.");
        }
        finally { renderer.Detach(); }
    }
    [TestMethod, DataRow(false), DataRow(true)]
    public void WorkOrPreparationEscapingAcquiredDamageRequiresFullRepair(bool preparation)
    {
        using var scene = new DrawingScene(); using var left = new PreparingPart(); using var right = new DrawingBorder();
        scene.Children.Add(left); scene.Children.Add(right);
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            left.Arrange(new Rect(10, 10, 40, 30)); right.Arrange(new Rect(250, 100, 40, 30)); Paint(renderer); Paint(renderer);
            if (preparation) { left.Preparing = () => { left.Preparing = null; right.Background = Brushes.Blue; }; left.InvalidateVisual(); }
            else scene.ScheduleBeforeRender(left, () => right.Background = Brushes.Blue);
            var acquired = scene.PendingDamage; Assert.IsNotNull(acquired); Assert.IsTrue(acquired!.Value.Right < 100);
            var notifications = 0; scene.Invalidated += (_, _) => notifications++;
            Paint(renderer, acquired);
            Assert.IsNull(scene.PendingDamage); Assert.IsTrue(notifications > 0, "Pixels outside the acquired target must not be acknowledged.");
            Paint(renderer); right.InvalidateVisual(); Assert.IsNotNull(scene.PendingDamage);
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RetainedSurfaceRepairsPreparationBoundsUnlessPaintingAlsoMutates(bool mutateDuringPaint)
    {
        using var scene = new DrawingScene();
        using var left = new PreparingPart();
        using var right = new DrawingBorder();
        scene.Children.Add(left);
        scene.Children.Add(right);
        var surface = new Surface(new RetainedDamage());
        var renderer = scene.CreateRenderer();
        renderer.Attach(surface);
        renderer.Resize(surface.Info);
        try
        {
            left.Arrange(new Rect(10, 10, 40, 30));
            right.Arrange(new Rect(250, 100, 40, 30));
            Paint(renderer);
            Paint(renderer);
            left.Preparing = () => { left.Preparing = null; right.Background = Brushes.Blue; };
            if (mutateDuringPaint)
                left.Painting = () => { left.Painting = null; left.Background = Brushes.Red; };
            left.InvalidateVisual();
            Assert.IsTrue(scene.PendingDamage is { Right: < 100 });

            Paint(renderer, scene.PendingDamage);

            Assert.IsTrue(scene.HasPendingDamage, "The first clip did not cover the changed right-hand element.");
            if (mutateDuringPaint)
                Assert.IsNull(scene.PendingDamage, "OnDraw changed the captured version and still needs a full repair.");
            else
                Assert.AreEqual(new Rect(10, 10, 280, 120), scene.PendingDamage);
            Paint(renderer, scene.PendingDamage);
            Assert.IsFalse(scene.HasPendingDamage);
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void RetainedSurfaceExpandsDeferredDamageBeforeAcquiringTarget()
    {
        using var scene = new DrawingScene();
        using var left = new DrawingBorder();
        using var right = new DrawingBorder();
        scene.Children.Add(left);
        scene.Children.Add(right);
        var surface = new Surface(new RetainedDamage());
        var renderer = scene.CreateRenderer();
        renderer.Attach(surface);
        renderer.Resize(surface.Info);
        try
        {
            left.Arrange(new Rect(10, 10, 40, 30));
            right.Arrange(new Rect(250, 100, 40, 30));
            Paint(renderer);
            Paint(renderer);
            scene.ScheduleBeforeRender(left, () => right.Background = Brushes.Blue);
            var scheduled = scene.PendingDamage;
            Assert.IsTrue(scheduled is { Right: < 100 });

            Paint(renderer, scheduled);

            Assert.IsTrue(surface.AcquiredDamage is { Left: <= 10, Right: >= 290 },
                "The host must receive both regions before it locks the bitmap.");
            Assert.IsFalse(scene.HasPendingDamage);

            scene.InvalidateSubtreeReplacement();
            Paint(renderer, scheduled);
            Assert.IsNull(surface.AcquiredDamage, "A subtree replacement must override a previously bounded request.");
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void ScopedWorkIsDeferredCancelledAndKeepsLegacyUnscopedSemantics()
    {
        using var scene = new DrawingScene(); using var part = new PreparingPart(); scene.Children.Add(part);
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            part.Arrange(new Rect(10, 10, 40, 30)); Paint(renderer); Paint(renderer);
            var calls = 0; var cancels = 0;
            using var work = scene.ScheduleBeforeRender(part, () => calls++, () => cancels++);
            Assert.AreEqual(0, calls); Assert.IsNotNull(scene.PendingDamage); Assert.IsTrue(scene.PendingDamage!.Value.Right < 100);
            Paint(renderer, scene.PendingDamage); Assert.AreEqual(1, calls); Assert.AreEqual(0, cancels);
            var cancelled = scene.ScheduleBeforeRender(part, () => calls++, () => cancels++); cancelled!.Dispose(); cancelled.Dispose();
            Assert.AreEqual(1, cancels);
            using var unscoped = scene.ScheduleBeforeRender(() => calls++); Assert.IsNull(scene.PendingDamage);
            renderer.Detach(); Assert.AreEqual(1, calls);
            Assert.IsNull(scene.ScheduleBeforeRender(part, () => calls++));
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void NewBoundedChildrenUseRetainedAncestorButUnknownInkRemainsConservative()
    {
        using var scene = new DrawingScene(); using var parent = new DrawingPanel { ClipToBounds = false, LocalInkBounds = new Rect(0, 0, 100, 50) };
        scene.Children.Add(parent); scene.Arrange(new Rect(0, 0, 400, 200)); parent.Arrange(new Rect(20, 30, 100, 50));
        var tracker = new DrawingDamageTracker(); tracker.Capture(scene, tracker.Version);
        using var child = new DrawingBorder(); parent.Children.Add(child); child.Arrange(new Rect(110, 0, 20, 20));
        tracker.Record(scene, child); Assert.IsNotNull(tracker.Pending); Assert.IsTrue(tracker.Pending!.Value.Right >= 150);
        tracker.Capture(scene, tracker.Version);
        using var unknown = new DrawingPanel { ClipToBounds = false }; parent.Children.Add(unknown); unknown.Arrange(new Rect(0, 0, 20, 20));
        tracker.Record(scene, unknown); Assert.IsNull(tracker.Pending);
    }
    // iOS and Android software drawing: the clip of the frame is only what SetDamage last said.
    [TestMethod]
    public void AnElementThatMovesInAFrameCallbackIsDrawnWholeInThatFrame()
    {
        using var scene = new DrawingScene(); using var part = new DrawingBorder { Background = Brushes.Blue };
        scene.Children.Add(part);
        var surface = new ClippedSurface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            part.Arrange(new Rect(10, 10, 40, 30)); Paint(renderer); Paint(renderer);
            using var frames = scene.SubscribeFrames(part, _ => { part.Arrange(part.LayoutRect.Offset(30, 0)); return true; });
            for (var frame = 0; frame < 4; frame++)
            {
                var before = part.LayoutRect; var damage = scene.PendingDamage;
                Assert.IsTrue(damage is { Width: < 200 }, $"Frame {frame} asks for the whole surface.");
                surface.SetDamage(damage); Paint(renderer, damage);
                Assert.IsTrue(surface.Acquired is { } clip && clip.Left <= before.Left && clip.Right >= part.LayoutRect.Right,
                    $"Frame {frame} drew {part.LayoutRect} clipped to {surface.Acquired}.");
            }
        }
        finally { renderer.Detach(); }
    }

    private static void Paint(IRenderSurfaceRenderer renderer, Rect? damage = null) => renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero, damage));
    private sealed class RetainedDamage : IRenderSurfaceDamageFeature
    {
        public Rect? Bounds { get; private set; }
        public void SetDamage(Rect? logicalBounds) => Bounds = logicalBounds;
    }

    private sealed class ClippedSurface : IRenderSurface, IDrawingSurfaceFeature, IRenderSurfaceDamageHost
    {
        private readonly Surface _pixels = new();
        private Rect? _damage;
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info => _pixels.Info;
        public Rect? Acquired { get; private set; }
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public void SetDamage(Rect? logicalBounds) => _damage = logicalBounds;
        public IDrawingSession BeginDraw() { Acquired = _damage; _damage = null; return _pixels.BeginDraw(); }
    }

    private sealed class Surface(RetainedDamage? damage = null) : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(400, 200), 400, 200, 1, 1);
        public Rect? AcquiredDamage { get; private set; }
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T ?? damage as T;
        public IDrawingSession BeginDraw()
        {
            AcquiredDamage = damage?.Bounds;
            return new Session();
        }
        private sealed class Session : IDrawingSession, IPathClipDrawingContext, IDrawingState
        {
            public IDrawingContext Context => this;
            public IDrawingState Save() => this;
            public void Dispose() { }
            public void ConcatTransform(DrawingTransform transform) { }
            public void ClipRectangle(Rect bounds) { }
            public void ClipPath(DrawingPath path, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
            public void FillRectangle(Rect bounds, Color color) { }
            public void FillEllipse(Rect bounds, Color color) { }
            public void DrawLine(Point start, Point end, Color color, double width = 1) { }
            public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
            public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        }
    }
}
