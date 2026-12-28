using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

public partial class DrawingSceneContractTests
{
    // Not a DrawingElement and not an IDrawingScene: each service can be implemented independently.
    private sealed class CapabilityRoot : ForeignContainer, IDrawingPopupHost, IDrawingPostLayoutHost,
        IDrawingUpdateHost, IDrawingInvalidationHost, IDrawingTreeRevisionHost, IDrawingDataTemplateFallbackHost,
        IDrawingCompositionHost
    {
        internal readonly DrawingPopupHost Popups;
        internal readonly DrawingPostLayoutHost Layout;
        internal readonly MxuiCompositor Composition = new();
        internal int Updates, EndUpdates, Damages, TreeChanges;
        public IReadOnlyList<IDrawingDataTemplateHost> DataTemplateFallbackHosts { get; set; } = [];
        public event EventHandler? CompositionSurfaceChanging;
        internal CapabilityRoot()
        {
            Popups = new(this); Layout = new(this);
            Arrange(new Rect(0, 0, 400, 200)); DrawingTree.SetRootMounted(this, true);
        }
        public IDisposable BeginUpdate() { Updates++; return new CounterLease(() => EndUpdates++); }
        public void RecordInvalidation(IDrawingElement source) => Damages++;
        public void VisualTreeChanged() => TreeChanges++;
        public void MountPopup(IDrawingPopupPresentation popup) => Popups.MountPopup(popup);
        public void UnmountPopup(IDrawingPopupPresentation popup) => Popups.UnmountPopup(popup);
        public IDisposable RegisterPostLayout(IDrawingElement owner, Action refresh) => Layout.Register(owner, refresh);
        public CompositionContainerVisual? GetCompositionVisual(IDrawingElement element)
        {
            if (element is not IDrawingCompositionParticipant participant || element.IsDisposed ||
                !ReferenceEquals(DrawingTree.GetVisualTreeRoot(element), this)) return null;
            if (participant.CompositionVisual is { IsDisposed: false } current) return current;
            var visual = Composition.CreateContainerVisual(); Composition.Root.Children.Add(visual);
            participant.CompositionVisual = visual; return visual;
        }
        public new void Dispose()
        {
            Popups.Dispose(); Layout.Dispose(); CompositionSurfaceChanging?.Invoke(this, EventArgs.Empty);
            Composition.Dispose(); base.Dispose();
        }
    }
    private sealed class CounterLease(Action end) : IDisposable
    {
        private Action? _end = end;
        public void Dispose() { var end = _end; _end = null; end?.Invoke(); }
    }
    private class ForeignCompositionElement : ForeignElement, IDrawingCompositionParticipant
    {
        public virtual CompositionContainerVisual? CompositionVisual { get; set; }
        public bool CacheDrawingCommands { get; set; } = true;
        public DrawingTransform PresentationTransform => CompositionVisual is { IsDisposed: false } visual ? visual.Transform : DrawingTransform.Identity;
        public double PresentationOpacity => CompositionVisual is { IsDisposed: false } visual ? visual.Opacity : 1;
    }
    private sealed class RevisedForeignElement : ForeignCompositionElement, IDrawingRenderRevision, IDrawingInkBounds
    {
        public long DrawingContentVersion { get; private set; }
        public uint EffectEpoch { get; private set; }
        public Rect? LocalInkBounds => new Rect(0, 0, 5, 5);
        public void AdvanceEffectEpoch() => EffectEpoch++;
        internal void Change() { DrawingContentVersion++; InvalidateVisual(); }
    }
    private sealed class FailingCompositionElement : ForeignCompositionElement
    {
        internal bool FailRead;
        public override CompositionContainerVisual? CompositionVisual
        {
            get => FailRead ? throw new InvalidOperationException("presentation read") : base.CompositionVisual;
            set => base.CompositionVisual = value;
        }
    }
    private sealed class PlacementProbe : DrawingPopup
    {
        internal bool FailMeasure;
        protected override Size MeasureOverride(Size constraint)
            => FailMeasure ? throw new InvalidOperationException("placement") : new Size(80, 30);
    }

    [TestMethod]
    public void OptionalUpdateDamageAndTopologyDoNotRequireConcreteScene()
    {
        using var root = new CapabilityRoot(); using var panel = new DrawingPanel();
        using var leaf = new DrawingButton(); root.Children.Add(panel); panel.Children.Add(leaf);
        Assert.IsTrue(root.TreeChanges >= 2);
        var damage = root.Damages;
        var updates = root.Updates; var ends = root.EndUpdates;
        using (DrawingUpdates.Begin(leaf)) using (DrawingUpdates.Begin(panel)) leaf.InvalidateVisual();
        Assert.AreEqual(updates + 2, root.Updates); Assert.AreEqual(ends + 2, root.EndUpdates); Assert.IsTrue(root.Damages > damage);
        panel.Children.Remove(leaf);
        ends = root.EndUpdates;
        Assert.IsNull(DrawingUpdates.Begin(leaf));
        leaf.InvalidateVisual(); Assert.AreEqual(ends, root.EndUpdates);
    }
    [TestMethod]
    public void UpdateLeaseIsIdempotentAndWorksBeforeLoaded()
    {
        using var scene = new DrawingScene(null); using var leaf = new DrawingButton(); scene.Children.Add(leaf);
        Assert.IsNull(DrawingTree.GetVisualRoot(leaf)); Assert.AreSame(scene, DrawingTree.GetVisualTreeRoot(leaf));
        var count = 0; scene.Invalidated += (_, _) => count++;
        var scope = DrawingUpdates.Begin(leaf); Assert.IsNotNull(scope);
        leaf.InvalidateVisual(); leaf.InvalidateVisual(); Assert.AreEqual(0, count);
        scope.Dispose(); scope.Dispose(); Assert.AreEqual(1, count);
    }
    [TestMethod]
    public void PopupPlacementAndDismissalWorkOnIndependentCapabilityRoot()
    {
        using var root = new CapabilityRoot(); using var target = new DrawingButton();
        using var popup = new PlacementProbe { PlacementTarget = target, MatchTargetWidth = false };
        root.Children.Add(target); target.Arrange(new Rect(10, 20, 90, 25));
        popup.IsOpen = true; root.Popups.Refresh();
        Assert.AreEqual(new Rect(10, 45, 80, 30), popup.LayoutRect); Assert.IsNotNull(popup.VisualParent);
        Assert.IsFalse(root.Popups.DismissPointer(Pointer(11, 46), popup));
        Assert.IsTrue(root.Popups.DismissPointer(Pointer(300, 180), target));
        Assert.IsFalse(popup.IsOpen); Assert.IsNull(popup.VisualParent); Assert.AreEqual(1, root.Children.Count);
    }
    [TestMethod]
    public void FailedPopupPlacementRollsBackOverlayAndCanRetry()
    {
        using var root = new CapabilityRoot(); using var target = new DrawingButton(); root.Children.Add(target);
        using var popup = new PlacementProbe { PlacementTarget = target, FailMeasure = true };
        Assert.Throws<Exception>(() => popup.IsOpen = true);
        Assert.IsNull(popup.VisualParent); Assert.AreEqual(1, root.Children.Count);
        popup.Close(false); popup.FailMeasure = false; popup.IsOpen = true;
        Assert.IsNotNull(popup.VisualParent); Assert.AreEqual(root.Updates, root.EndUpdates);
    }
    [TestMethod]
    public void PopupMovesAcrossIndependentRootsWithoutRetainingOldOverlay()
    {
        using var first = new CapabilityRoot(); using var second = new CapabilityRoot();
        using var target = new DrawingButton(); first.Children.Add(target);
        using var popup = new PlacementProbe { PlacementTarget = target }; popup.IsOpen = true;
        DrawingTree.MoveVisual(target, second.Children, 0);
        Assert.AreSame(second, DrawingTree.GetVisualRoot(popup)); Assert.AreEqual(0, first.Children.Count);
        target.Dispose(); Assert.IsNull(popup.VisualParent); Assert.IsFalse(popup.IsDisposed);
    }
    [TestMethod]
    public void PopupDisposeContinuesAfterClosedCallbackFailureAndDoesNotDisposeBorrowedContent()
    {
        using var root = new CapabilityRoot(); using var target = new DrawingButton(); root.Children.Add(target);
        using var content = new DrawingButton(); var popup = new PlacementProbe { PlacementTarget = target, Content = content };
        popup.IsOpen = true; popup.Closed += (_, _) => throw new InvalidOperationException("closed");
        Assert.Throws<Exception>(popup.Dispose); Assert.IsTrue(popup.IsDisposed); Assert.IsNull(popup.VisualParent);
        Assert.IsFalse(content.IsDisposed); Assert.IsNull(content.VisualParent);
        root.Children.Remove(target); target.Dispose();
    }
    [TestMethod]
    public void TooltipIsReusableAndReleasesLogicalAndVisualOwnershipOnTargetRemoval()
    {
        using var root = new CapabilityRoot(); using var target = new DrawingButton(); root.Children.Add(target);
        DrawingToolTip.SetTip(target, "shared tip"); DrawingToolTip.SetShowDelay(target, 0);
        using var service = new DrawingToolTipService(root); service.Track(target); service.Advance();
        var tip = target.LogicalChildren.OfType<DrawingToolTip>().Single(); Assert.IsTrue(tip.IsOpen);
        root.Children.Remove(target);
        Assert.IsTrue(tip.IsDisposed); Assert.IsNull(tip.VisualParent); Assert.AreEqual(0, target.LogicalChildren.Count);
        Assert.IsFalse(service.IsPending);
    }
    [TestMethod]
    public void PostLayoutLeasesCancelOnMoveDisposeAndDuringRefresh()
    {
        using var first = new CapabilityRoot(); using var second = new CapabilityRoot();
        using var owner = new DrawingPanel(); first.Children.Add(owner); var refreshed = 0;
        using var lease = first.RegisterPostLayout(owner, () => refreshed++);
        first.Layout.Refresh(); Assert.AreEqual(1, refreshed);
        DrawingTree.MoveVisual(owner, second.Children, 0); first.Layout.Refresh(); Assert.AreEqual(1, refreshed);
        var next = second.RegisterPostLayout(owner, () => { refreshed++; owner.Dispose(); });
        second.Layout.Refresh(); second.Layout.Refresh(); next.Dispose(); Assert.AreEqual(2, refreshed);
    }
    [TestMethod]
    public void FailedPostLayoutCallbackDoesNotPreventOtherRegistrationsAndCanBeDisposed()
    {
        using var root = new CapabilityRoot(); using var owner = new DrawingPanel(); root.Children.Add(owner);
        using var failing = root.RegisterPostLayout(owner, () => throw new InvalidOperationException("layout"));
        var count = 0; using var good = root.RegisterPostLayout(owner, () => count++);
        Assert.Throws<Exception>(root.Layout.Refresh); Assert.AreEqual(1, count);
        failing.Dispose(); root.Layout.Refresh(); Assert.AreEqual(2, count);
    }
    [TestMethod]
    public void PostLayoutRegistrationChangesApplyToTheNextRefreshSnapshot()
    {
        using var root = new CapabilityRoot(); using var owner = new DrawingPanel(); root.Children.Add(owner);
        IDisposable? initial = null, late = null; var initialCount = 0; var lateCount = 0;
        initial = root.RegisterPostLayout(owner, () =>
        {
            initialCount++; initial!.Dispose();
            late = root.RegisterPostLayout(owner, () => lateCount++);
        });
        try
        {
            root.Layout.Refresh(); Assert.AreEqual(1, initialCount); Assert.AreEqual(0, lateCount);
            root.Layout.Refresh(); root.Layout.Refresh(); Assert.AreEqual(1, initialCount); Assert.AreEqual(2, lateCount);
            late!.Dispose(); root.Layout.Refresh(); Assert.AreEqual(2, lateCount);
        }
        finally { initial?.Dispose(); late?.Dispose(); }
    }
    [TestMethod]
    public void CompositionHelpersAcceptInterfaceOnlyRootAndElement()
    {
        using var root = new CapabilityRoot(); using var element = new RevisedForeignElement(); root.Children.Add(element);
        var visual = DrawingComposition.GetElementVisual(element); visual.OffsetX = 13;
        Assert.AreEqual(13d, element.PresentationTransform.OffsetX);
        using var child = root.Composition.CreateContainerVisual(); DrawingComposition.SetChildVisual(element, child);
        Assert.AreSame(visual, child.Parent);
        using var plain = new ForeignElement(); root.Children.Add(plain); Assert.IsNull(DrawingComposition.TryGetElementVisual(plain));
    }
    [TestMethod]
    public void ForeignCommandCacheUsesOptInRevisionAndImmediatelyReleasesOnRemoval()
    {
        using var scene = new DrawingScene(null); using var owner = new RevisedForeignElement();
        scene.Children.Add(owner); owner.Arrange(new Rect(0, 0, 20, 20));
        var surface = new DrawingSubtreeSnapshotTests.Surface(1, 1); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            var visual = DrawingComposition.GetElementVisual(owner);
            surface.Render(renderer, new(1, TimeSpan.Zero, TimeSpan.Zero)); surface.Render(renderer, new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(1, owner.Draws); Assert.IsTrue(scene.CompositionCacheBytes > 0);
            owner.Change(); surface.Render(renderer, new(3, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual(2, owner.Draws);
            scene.Children.Remove(owner); Assert.IsTrue(visual.IsDisposed); Assert.IsNull(owner.CompositionVisual);
            Assert.AreEqual(0L, scene.CompositionCacheBytes);
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void UnknownRevisionIsDrawnEveryFrameAndNeverReceivesUnsafeCommandCache()
    {
        using var scene = new DrawingScene(null); using var owner = new ForeignCompositionElement();
        scene.Children.Add(owner); owner.Arrange(new Rect(0, 0, 20, 20));
        var surface = new DrawingSubtreeSnapshotTests.Surface(1, 1); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            DrawingComposition.GetElementVisual(owner);
            surface.Render(renderer, new(1, TimeSpan.Zero, TimeSpan.Zero)); surface.Render(renderer, new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(2, owner.Draws); Assert.AreEqual(0L, scene.CompositionCacheBytes);
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void CompositionRootMoveRevokesOldHandleBeforeNextFrame()
    {
        using var first = new DrawingScene(null); using var second = new DrawingScene(null);
        using var element = new RevisedForeignElement(); first.Children.Add(element);
        var surface = new Surface(); var a = first.CreateRenderer(); var b = second.CreateRenderer();
        a.Attach(surface); b.Attach(new Surface()); a.Resize(surface.Info); b.Resize(surface.Info);
        try
        {
            var old = DrawingComposition.GetElementVisual(element);
            DrawingTree.MoveVisual(element, second.Children, 0);
            Assert.IsTrue(old.IsDisposed); Assert.IsNull(element.CompositionVisual);
            var next = DrawingComposition.GetElementVisual(element); Assert.AreNotSame(old, next);
            Assert.AreSame(second.Compositor, next.Compositor);
        }
        finally { a.Detach(); b.Detach(); }
    }
    [TestMethod]
    public void SurfaceChangingFailureDoesNotBlockOtherCallbacksOrCompositorCleanup()
    {
        using var scene = new DrawingScene(null); using var element = new DrawingButton(); scene.Children.Add(element);
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        var visual = DrawingComposition.GetElementVisual(element); var compositor = scene.Compositor!; var count = 0;
        scene.CompositionSurfaceChanging += (_, _) => throw new InvalidOperationException("surface");
        scene.CompositionSurfaceChanging += (_, _) => count++;
        Assert.Throws<Exception>(renderer.Detach); Assert.AreEqual(1, count);
        Assert.IsTrue(visual.IsDisposed); Assert.IsTrue(compositor.IsDisposed); Assert.IsNull(scene.Compositor);
        renderer.Detach(); Assert.AreEqual(1, count);
    }
    [TestMethod]
    public void DisposingSceneDetachesRendererAndReleasesGenerationResourcesOnce()
    {
        var scene = new DrawingScene(null); using var element = new PreparedElement(); scene.Children.Add(element);
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        DrawingComposition.GetElementVisual(element); scene.Dispose();
        Assert.IsNull(scene.Compositor); Assert.IsTrue(element.Releases > 0);
        var releases = element.Releases; renderer.Detach(); Assert.AreEqual(releases, element.Releases);
        Assert.IsFalse(element.IsDisposed);
    }
    [TestMethod]
    public void OptionalDataTemplateFallbackWorksWithoutScene()
    {
        using var root = new CapabilityRoot(); using var item = new DrawingButton(); root.Children.Add(item);
        var scope = new DrawingStyleScope(); var template = new DrawingDataTemplate(_ => new DrawingButton());
        scope.DataTemplates.Add(template); root.DataTemplateFallbackHosts = [scope];
        Assert.AreSame(template, DrawingTree.FindDataTemplate(item, "item"));
        root.Children.Remove(item); Assert.IsNull(DrawingTree.FindDataTemplate(item, "item"));
    }
    [TestMethod]
    public void SurfaceResizeReentryCannotOverwriteNewerAttachmentAndNotifiesAllObservers()
    {
        using var scene = new DrawingScene(null); var renderer = scene.CreateRenderer(); var surface = new Surface();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        var observed = 0;
        EventHandler reenter = (_, _) => renderer.Resize(surface.Info);
        EventHandler after = (_, _) => observed++;
        scene.CompositionSurfaceChanging += reenter; scene.CompositionSurfaceChanging += after;
        Assert.Throws<Exception>(() => renderer.Resize(surface.Info)); Assert.AreEqual(1, observed);
        scene.CompositionSurfaceChanging -= reenter; scene.CompositionSurfaceChanging -= after;
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); renderer.Detach();
    }
    [TestMethod]
    public void GenerationAndDpiResizeReleaseResourcesButSizeOnlyResizeDoesNot()
    {
        using var scene = new DrawingScene(null); using var element = new PreparedElement(); scene.Children.Add(element);
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            var before = element.Releases;
            renderer.Resize(new(new Size(350, 150), 350, 150, 1, 0)); Assert.AreEqual(before, element.Releases);
            renderer.Resize(new(new Size(350, 150), 525, 225, 1.5, 0)); Assert.AreEqual(before + 1, element.Releases);
            var old = DrawingComposition.GetElementVisual(element);
            renderer.Resize(new(new Size(350, 150), 525, 225, 1.5, 1));
            Assert.IsTrue(old.IsDisposed); Assert.AreEqual(before + 2, element.Releases);
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void ClosingPopupDoesNotDisposeUserContentAndCanReopenOnSameRoot()
    {
        using var root = new CapabilityRoot(); using var target = new DrawingButton(); root.Children.Add(target);
        using var content = new DrawingButton(); using var popup = new PlacementProbe { PlacementTarget = target, Content = content };
        popup.IsOpen = true; popup.Close(false); Assert.IsFalse(content.IsDisposed);
        popup.IsOpen = true; Assert.IsNotNull(popup.VisualParent); Assert.IsFalse(content.IsDisposed);
    }
    [TestMethod]
    public void AdornerLayerUsesOptionalPostLayoutAndRemainsIndependentOfTargetOwnership()
    {
        using var root = new CapabilityRoot(); using var target = new DrawingButton();
        using var decorator = new DrawingAdornerDecorator { Child = target }; root.Children.Add(decorator);
        using var adorner = new DrawingAdorner(target); decorator.AdornerLayer.Add(adorner);
        decorator.Arrange(new Rect(0, 0, 200, 100)); target.Arrange(new Rect(10, 20, 80, 30)); root.Layout.Refresh();
        Assert.AreSame(decorator, target.VisualParent); Assert.IsTrue(adorner.VisualParent!.IsVisible);
        var slot = (DrawingElement)adorner.VisualParent!;
        Assert.AreEqual(10d, slot.RenderTransform.OffsetX); Assert.AreEqual(20d, slot.RenderTransform.OffsetY);
        decorator.AdornerLayer.Remove(adorner); Assert.IsFalse(adorner.IsDisposed); Assert.IsNull(adorner.VisualParent);
    }
    [TestMethod]
    public void OldRendererCleanupCannotAcceptAReplacementRendererFromSurfaceCallback()
    {
        using var scene = new DrawingScene(null); var renderer = scene.CreateRenderer(); var next = scene.CreateRenderer();
        var surface = new Surface(); renderer.Attach(surface); renderer.Resize(surface.Info);
        var refused = false;
        EventHandler changed = (_, _) =>
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => next.Attach(surface)); refused = true;
        };
        scene.CompositionSurfaceChanging += changed; renderer.Detach(); Assert.IsTrue(refused);
        scene.CompositionSurfaceChanging -= changed;
        next.Attach(surface); next.Resize(surface.Info); next.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); next.Detach();
    }
    [TestMethod]
    public void ForeignPresentationReadFailureDoesNotSkipVisualAndCompositorCleanup()
    {
        using var scene = new DrawingScene(null); using var element = new FailingCompositionElement(); scene.Children.Add(element);
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        var visual = DrawingComposition.GetElementVisual(element); var compositor = scene.Compositor!;
        element.FailRead = true;
        Assert.Throws<Exception>(renderer.Detach);
        Assert.IsTrue(visual.IsDisposed); Assert.IsTrue(compositor.IsDisposed); Assert.IsNull(scene.Compositor);
        element.FailRead = false; renderer.Detach();
    }
    [TestMethod]
    public void PaintSessionDetachCannotBeBypassedByCreatingAnotherRenderer()
    {
        using var scene = new DrawingScene(null); using var part = new PreparedElement(); scene.Content = part;
        var surface = new Surface(); var renderer = scene.CreateRenderer(); var replacement = scene.CreateRenderer();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        part.Preparing = _ =>
        {
            renderer.Detach(); Assert.ThrowsExactly<InvalidOperationException>(() => replacement.Attach(surface)); return false;
        };
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual(0, part.Paints);
        part.Preparing = null;
        replacement.Attach(surface); replacement.Resize(surface.Info); replacement.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(1, part.Paints); replacement.Detach();
    }
}
