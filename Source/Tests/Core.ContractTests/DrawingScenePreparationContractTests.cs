using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

public partial class DrawingSceneContractTests
{
    private sealed class PreparedElement : DrawingElement, IDrawingRenderPreparation
    {
        internal Func<IDrawingContext, bool>? Preparing;
        internal int Prepares, Paints, Releases;
        internal bool Ready;
        internal double MetricHeight = 5;
        internal Rect PaintedRect;
        public bool PrepareRender(IDrawingContext context)
        {
            Prepares++; Ready = true;
            return Preparing?.Invoke(context) ?? false;
        }
        protected override Size MeasureOverride(Size constraint) => new(30, MetricHeight);
        protected override void OnDraw(IDrawingContext context)
        {
            Assert.IsTrue(Ready, "Backend resources must be prepared before any ink.");
            Paints++; PaintedRect = LayoutRect;
            context.FillRectangle(new Rect(0, 0, LayoutRect.Width, LayoutRect.Height), Colors.Red);
        }
        protected override void OnReleaseDrawingResources() { Releases++; Ready = false; base.OnReleaseDrawingResources(); }
    }
    private static void PaintPrepared(IRenderSurfaceRenderer renderer) => renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));

    [TestMethod]
    public void NonTextPreparationRunsOnBasicBackendAndResourceOnlyWorkDoesNotRepeatLayout()
    {
        using var scene = Scene(); using var part = new PreparedElement();
        scene.Children.Add(part); part.Arrange(new Rect(0, 0, 30, 20));
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            part.Preparing = context => { Assert.AreSame(surface.Context, context); Assert.AreEqual(0, surface.Context.Fills); return false; };
            PaintPrepared(renderer);
            Assert.AreEqual(1, part.Prepares); Assert.AreEqual(1, part.Paints);
            Assert.AreEqual(0, surface.Context.Depth); Assert.AreEqual(1, surface.Begins); Assert.AreEqual(1, surface.Ends);
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void GenericColdMetricsReflowBeforeFirstPaintInTheSameSession()
    {
        using var scene = Scene(); using var stack = new DrawingStack(); using var part = new PreparedElement();
        scene.Children.Add(stack); stack.Children.Add(part); stack.Arrange(new Rect(0, 0, 100, 80));
        part.Preparing = _ =>
        {
            if (part.MetricHeight == 28) return false;
            part.MetricHeight = 28; part.InvalidateMeasure(); return true;
        };
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            PaintPrepared(renderer);
            Assert.AreEqual(28d, part.PaintedRect.Height); Assert.AreEqual(2, part.Prepares);
            Assert.AreEqual(1, part.Paints); Assert.AreEqual(1, surface.Begins);
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void NonconvergingPreparationIsBoundedAndStillRequestsAnotherFrame()
    {
        using var scene = Scene(); using var part = new PreparedElement();
        scene.Children.Add(part); part.Arrange(new Rect(0, 0, 30, 20));
        part.Preparing = _ => { part.InvalidateMeasure(); return true; };
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        var invalidations = 0; scene.Invalidated += (_, _) => invalidations++;
        try
        {
            PaintPrepared(renderer); Assert.AreEqual(3, part.Prepares); Assert.AreEqual(1, part.Paints);
            Assert.IsTrue(invalidations > 0); Assert.AreEqual(0, surface.Context.Depth);
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void HiddenGenericParticipantsStayInCachedPlanWithoutBeingPrepared()
    {
        using var scene = Scene(); using var parent = new DrawingPanel { IsVisible = false }; using var part = new PreparedElement();
        scene.Children.Add(parent); parent.Children.Add(part);
        parent.Arrange(new Rect(0, 0, 100, 50)); part.Arrange(new Rect(0, 0, 30, 20));
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        var prior = RenderPerformanceDiagnostics.Sink; var builds = 0;
        RenderPerformanceDiagnostics.Sink = (stage, _, _) => { if (stage == "Scene.Prepare.Tree") builds++; };
        try
        {
            PaintPrepared(renderer); PaintPrepared(renderer); Assert.AreEqual(0, part.Prepares); Assert.AreEqual(1, builds);
            parent.IsVisible = true; PaintPrepared(renderer);
            Assert.AreEqual(1, part.Prepares); Assert.AreEqual(1, part.Paints); Assert.AreEqual(1, builds);
            part.IsVisible = false; PaintPrepared(renderer); Assert.AreEqual(1, part.Prepares);
        }
        finally { RenderPerformanceDiagnostics.Sink = prior; renderer.Detach(); }
    }
    [TestMethod]
    public void PreparationReplacementSkipsRetiredSnapshotAndPreparesNewPartBeforeInk()
    {
        using var scene = Scene(); using var first = new PreparedElement(); using var old = new PreparedElement(); using var next = new PreparedElement();
        scene.Children.Add(first); scene.Children.Add(old);
        foreach (var part in new[] { first, old, next }) part.Arrange(new Rect(0, 0, 30, 20));
        first.Preparing = _ =>
        {
            first.Preparing = null; scene.Children.Remove(old); old.Dispose(); scene.Children.Add(next);
            return false; // Membership changes must trigger discovery independently of metric changes.
        };
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            PaintPrepared(renderer);
            Assert.AreEqual(0, old.Prepares); Assert.AreEqual(0, old.Paints);
            Assert.AreEqual(1, next.Prepares); Assert.AreEqual(1, next.Paints); Assert.AreEqual(2, first.Prepares);
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void ReentrantPreparationHidingAnotherPartSkipsItBeforeInk()
    {
        using var scene = Scene(); using var first = new PreparedElement(); using var hidden = new PreparedElement();
        scene.Children.Add(first); scene.Children.Add(hidden);
        first.Arrange(new Rect(0, 0, 30, 20)); hidden.Arrange(new Rect(0, 0, 30, 20));
        first.Preparing = _ => { hidden.IsVisible = false; return false; };
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try { PaintPrepared(renderer); Assert.AreEqual(0, hidden.Prepares); Assert.AreEqual(0, hidden.Paints); }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void TemplateReplacementDuringPreparationPreparesOnlyLiveTemplateBeforeInk()
    {
        using var scene = Scene(); using var trigger = new PreparedElement(); using var owner = new DrawingTemplatedControl { Theme = null };
        PreparedElement? old = null, next = null;
        owner.Template = new DrawingControlTemplate(_ => old = new PreparedElement()); owner.ApplyTemplate();
        scene.Children.Add(trigger); scene.Children.Add(owner);
        trigger.Arrange(new Rect(0, 0, 30, 20)); owner.Arrange(new Rect(0, 25, 100, 50));
        trigger.Preparing = _ =>
        {
            trigger.Preparing = null;
            owner.Template = new DrawingControlTemplate(_ => next = new PreparedElement()); owner.ApplyTemplate(); return false;
        };
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            PaintPrepared(renderer);
            Assert.IsTrue(old!.IsDisposed); Assert.AreEqual(0, old.Prepares); Assert.AreEqual(0, old.Paints);
            Assert.IsNotNull(next); Assert.AreEqual(1, next.Prepares); Assert.AreEqual(1, next.Paints);
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void FailedPreparationDoesNotPaintAndCanRetryWithoutRetainingTheOldSession()
    {
        using var scene = Scene(); using var part = new PreparedElement();
        scene.Children.Add(part); part.Arrange(new Rect(0, 0, 30, 20));
        var cause = new InvalidOperationException("resource creation"); part.Preparing = _ => throw cause;
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            Assert.AreSame(cause, Assert.ThrowsExactly<InvalidOperationException>(() => PaintPrepared(renderer)));
            Assert.AreEqual(0, part.Paints); Assert.AreEqual(1, surface.Ends); Assert.AreEqual(0, surface.Context.Depth);
            part.Preparing = null; PaintPrepared(renderer); Assert.AreEqual(1, part.Paints); Assert.AreEqual(2, surface.Begins);
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void RendererDetachDuringPreparationStopsRemainingPartsAndReattachRebuildsResources()
    {
        using var scene = Scene(); using var first = new PreparedElement(); using var later = new PreparedElement();
        scene.Children.Add(first); scene.Children.Add(later);
        first.Arrange(new Rect(0, 0, 30, 20)); later.Arrange(new Rect(0, 0, 30, 20));
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        first.Preparing = _ => { first.Preparing = null; renderer.Detach(); return false; };
        try
        {
            PaintPrepared(renderer); Assert.AreEqual(0, later.Prepares); Assert.AreEqual(0, first.Paints);
            Assert.AreEqual(1, first.Releases); Assert.IsFalse(first.Ready); Assert.AreEqual(1, surface.Ends);
            renderer.Attach(surface); renderer.Resize(surface.Info); PaintPrepared(renderer);
            Assert.AreEqual(2, first.Prepares); Assert.AreEqual(1, later.Prepares);
            Assert.AreEqual(1, first.Paints); Assert.AreEqual(1, later.Paints); Assert.IsTrue(first.Ready);
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void PreparationDetachAndFailurePreserveDrawingAndCleanupErrors()
    {
        using var scene = Scene(); using var part = new FailingReleasePreparedElement();
        scene.Children.Add(part); part.Arrange(new Rect(0, 0, 30, 20));
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        part.Preparing = () => { renderer.Detach(); throw new InvalidOperationException("prepare failed"); };
        var errors = Assert.Throws<AggregateException>(() => PaintPrepared(renderer)).Flatten().InnerExceptions;
        Assert.IsTrue(errors.Any(error => error.Message == "prepare failed"));
        Assert.IsTrue(errors.Any(error => error.Message == "release failed"));
        Assert.AreEqual(1, part.Releases); Assert.AreEqual(1, surface.Ends); Assert.AreEqual(0, surface.Context.Depth);
        part.FailRelease = false; renderer.Attach(surface); renderer.Resize(surface.Info); renderer.Detach();
    }
    private sealed class FailingReleasePreparedElement : DrawingElement, IDrawingRenderPreparation
    {
        internal Action? Preparing; internal int Releases; internal bool FailRelease = true;
        public bool PrepareRender(IDrawingContext context) { Preparing?.Invoke(); return false; }
        protected override void OnReleaseDrawingResources() { Releases++; if (FailRelease) throw new InvalidOperationException("release failed"); }
    }
    [TestMethod]
    public void SceneDisposalDuringPreparationDoesNotPrepareBorrowedOrphansOrEmitInk()
    {
        using var scene = Scene(); using var first = new PreparedElement(); using var later = new PreparedElement();
        scene.Children.Add(first); scene.Children.Add(later);
        first.Arrange(new Rect(0, 0, 30, 20)); later.Arrange(new Rect(0, 0, 30, 20));
        first.Preparing = _ => { scene.Dispose(); return false; };
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            PaintPrepared(renderer); Assert.AreEqual(0, later.Prepares); Assert.AreEqual(0, first.Paints);
            Assert.IsNull(later.VisualParent); Assert.IsFalse(later.IsDisposed); Assert.AreEqual(0, surface.Context.Depth);
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void PreparationCannotReenterPaintingAndTheOuterFrameCanRecover()
    {
        using var scene = Scene(); using var part = new PreparedElement(); scene.Children.Add(part);
        part.Arrange(new Rect(0, 0, 30, 20));
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        part.Preparing = _ => { Assert.ThrowsExactly<InvalidOperationException>(() => PaintPrepared(renderer)); return false; };
        try { PaintPrepared(renderer); Assert.AreEqual(1, part.Paints); Assert.AreEqual(1, surface.Begins); }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void MovingPreparedPartToAnotherSceneDoesNotReuseTheRetiredPlan()
    {
        using var first = Scene(); using var second = Scene(); using var part = new PreparedElement();
        first.Children.Add(part); part.Arrange(new Rect(0, 0, 30, 20));
        var a = new Surface(); var b = new Surface(); var ra = first.CreateRenderer(); var rb = second.CreateRenderer();
        ra.Attach(a); ra.Resize(a.Info); rb.Attach(b); rb.Resize(b.Info);
        try
        {
            PaintPrepared(ra); Assert.AreEqual(1, part.Prepares);
            DrawingTree.MoveVisual(part, second.Children, 0);
            PaintPrepared(ra); Assert.AreEqual(1, part.Prepares);
            PaintPrepared(rb); Assert.AreEqual(2, part.Prepares); Assert.AreEqual(2, part.Paints);
        }
        finally { ra.Detach(); rb.Detach(); }
    }

    private class ClipSafePanel : DrawingPanel
    {
        public override Type? ChildClipStateOwner => typeof(ClipSafePanel);
    }
    private sealed class DerivedClipChangingPanel : ClipSafePanel
    {
        protected override void OnDraw(IDrawingContext context) => context.ConcatTransform(DrawingTransform.Translation(1, 0));
    }
    [TestMethod]
    public void ThirdPartyExactClipDeclarationElidesRedundantChildClip()
    {
        using var scene = Scene(); using var parent = new ClipSafePanel(); using var child = new DrawingPanel { Background = Brushes.Red };
        scene.Children.Add(parent); parent.Children.Add(child);
        parent.Arrange(new Rect(0, 0, 60, 40)); child.Arrange(new Rect(0, 0, 60, 40));
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try { PaintPrepared(renderer); Assert.AreEqual(2, surface.Context.Clips); Assert.AreEqual(1, surface.Context.Fills); }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void InheritedThirdPartyClipDeclarationCannotAuthorizeAChangedPainter()
    {
        using var scene = Scene(); using var parent = new DerivedClipChangingPanel(); using var child = new DrawingPanel { Background = Brushes.Red };
        scene.Children.Add(parent); parent.Children.Add(child);
        parent.Arrange(new Rect(0, 0, 60, 40)); child.Arrange(new Rect(0, 0, 60, 40));
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try { PaintPrepared(renderer); Assert.AreEqual(3, surface.Context.Clips); Assert.AreEqual(1, surface.Context.Fills); }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void ClipDeclarationNeverElidesClipsAcrossOpacityOrEffectTargets()
    {
        using var scene = Scene(); using var parent = new ClipSafePanel(); using var child = new DrawingPanel();
        scene.Children.Add(parent); parent.Children.Add(child);
        parent.Arrange(new Rect(0, 0, 60, 40)); child.Arrange(new Rect(0, 0, 60, 40));
        var surface = new ClipLayerSurface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            parent.Opacity = .5; PaintPrepared(renderer); Assert.AreEqual(3, surface.Context.Inner.Clips);
            parent.Opacity = 1; parent.Effects = new DrawingEffectChain(new DrawingOpacityEffect(.5));
            surface.Context.Inner.Clips = 0; PaintPrepared(renderer); Assert.AreEqual(3, surface.Context.Inner.Clips);
            Assert.AreEqual(0, surface.Context.Inner.Depth);
        }
        finally { renderer.Detach(); }
    }
    private sealed class ClipLayerSurface : IRenderSurface, IDrawingSurfaceFeature
    {
        internal readonly ClipLayerContext Context = new();
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(400, 200), 400, 200, 1, 1);
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw() => new Session(Context);
        private sealed class Session(ClipLayerContext context) : IDrawingSession
        { public IDrawingContext Context => context; public void Dispose() { } }
    }
    [TestMethod]
    public void OpacityEffectPreservesKnownInkBoundsAndFallsBackForUnknownBounds()
    {
        using var scene = Scene();
        var effect = new DrawingOpacityEffect(.6);
        var handler = scene.EffectHandlers.Resolve(effect);
        var context = new ClipLayerContext();
        var ink = new Rect(-8, -6, 210, 124);
        using (handler.Push(effect, context, 1024 * 1024, ink))
            Assert.AreEqual<Rect?>(ink, context.LastBounds);
        using (handler.Push(effect, context, 1024 * 1024, null))
            Assert.IsNull(context.LastBounds);
        Assert.AreEqual(0, context.Inner.Depth);
    }

    private sealed class ClipLayerContext : IDrawingContext, IBoundedOpacityLayerDrawingContext
    {
        internal readonly Context Inner = new();
        internal Rect? LastBounds;
        public IDrawingState PushOpacity(double opacity) { LastBounds = null; return Inner.Save(); }
        public IDrawingState PushOpacity(double opacity, Rect sourceBounds) { LastBounds = sourceBounds; return Inner.Save(); }
        public IDrawingState Save() => Inner.Save();
        public void ConcatTransform(DrawingTransform transform) => Inner.ConcatTransform(transform);
        public void ClipRectangle(Rect bounds) => Inner.ClipRectangle(bounds);
        public void FillRectangle(Rect bounds, Color color) => Inner.FillRectangle(bounds, color);
        public void FillEllipse(Rect bounds, Color color) => Inner.FillEllipse(bounds, color);
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) => Inner.FillPath(path, color, fillRule);
        public void StrokePath(IDrawingPath path, Color color, double width = 1) => Inner.StrokePath(path, color, width);
        public void DrawLine(Point start, Point end, Color color, double width = 1) => Inner.DrawLine(start, end, color, width);
    }
}
