using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingIndependentCompositionLeaseTests
{
    private static DrawingBorder Target() => new() { IsHitTestVisible = false };
    private static DrawingStyleAnimation[] Declarations() => new[] { DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty,
        new(new[] { new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, .35) }, TimeSpan.FromSeconds(1))) };
    private static DrawingIndependentCompositionLease Start(DrawingElement target, Feature feature, Action<IDrawingContext>? painter = null,
        IRenderSurfaceHost? host = null)
    {
        Assert.IsTrue(DrawingIndependentCompositionLease.TryStart(target, Declarations(), CompositionContentRequirements.None,
            feature, new Rect(0, 0, 8, 8), painter ?? (_ => { }), out var lease, out var reason, out var error, host: host), reason + error);
        return lease!;
    }
    [TestMethod]
    public void PublicationIsOneShotAndContributorReplacementWithSameEffectiveValueRevokes()
    {
        using var target = Target(); var token = new object();
        target.SetValueFromProvider(DrawingElement.OpacityProperty, .6, BindableValuePriority.Style, token);
        var feature = new Feature(); var paints = 0; using var lease = Start(target, feature, _ => paints++);
        var revoked = 0; lease.Revoked += (_, _) => revoked++;
        Assert.AreEqual(.6, feature.Layer.Baseline); Assert.AreEqual(1, paints);
        target.SetValueFromProvider(DrawingElement.OpacityProperty, .6, BindableValuePriority.Style, new object());
        Assert.IsFalse(lease.IsActive); Assert.IsTrue(feature.Layer.IsDisposed); Assert.AreEqual(1, revoked);
        lease.Invalidate(); target.InvalidateVisual(); lease.Dispose(); Assert.AreEqual(1, revoked); Assert.AreEqual(1, feature.Layer.Disposals);
        Assert.AreEqual(.6, target.Opacity); Assert.AreEqual(ValueSource.Style, target.GetValueSource(DrawingElement.OpacityProperty));
    }
    [TestMethod]
    public void BindingAndChildContentChangesWithdrawOldPixels()
    {
        using var target = Target(); var feature = new Feature(); using var lease = Start(target, feature);
        using var binding = new DrawingSourceBinding(DrawingSourceReference.Self, _ => .4);
        target.SetBinding(DrawingElement.OpacityProperty, binding);
        Assert.IsFalse(lease.IsActive); Assert.IsTrue(feature.Layer.IsDisposed); Assert.AreEqual(.4, target.Opacity);
        using var root = Target(); using var child = Target(); root.Child = child;
        var next = new Feature(); using var childLease = Start(root, next);
        child.Background = Brushes.Gold; Assert.IsFalse(childLease.IsActive); Assert.IsTrue(next.Layer.IsDisposed);
    }
    [TestMethod]
    public void ChildMembershipAndAppearanceClassChangesAreObserved()
    {
        using var root = Target(); var feature = new Feature(); using var lease = Start(root, feature);
        root.Child = Target(); Assert.IsFalse(lease.IsActive); Assert.IsTrue(feature.Layer.IsDisposed); root.Child.Dispose();
        var next = new Feature(); using var classes = Start(root, next);
        root.StyleClasses.Add("new-rule"); Assert.IsFalse(classes.IsActive); Assert.IsTrue(next.Layer.IsDisposed);
    }
    [TestMethod]
    public void MutationDisposalAndFailureDuringPublicationRollbackBeforeExposingALease()
    {
        using var target = Target(); var feature = new Feature();
        Assert.IsFalse(DrawingIndependentCompositionLease.TryStart(target, Declarations(), CompositionContentRequirements.None, feature,
            new Rect(0, 0, 8, 8), _ => target.Background = Brushes.Gold, out var lease, out _, out var error));
        Assert.IsNull(lease); Assert.IsNull(error); Assert.IsTrue(feature.Layer.IsDisposed); Assert.AreEqual(1, feature.Layer.Disposals);
        var disposed = Target(); var second = new Feature();
        Assert.IsFalse(DrawingIndependentCompositionLease.TryStart(disposed, Declarations(), CompositionContentRequirements.None, second,
            new Rect(0, 0, 8, 8), _ => disposed.Dispose(), out lease, out _, out error));
        Assert.IsNull(lease); Assert.IsTrue(second.Layer.IsDisposed);
        using var failureTarget = Target(); var failing = new Feature(); var cause = new InvalidOperationException("upload");
        Assert.IsFalse(DrawingIndependentCompositionLease.TryStart(failureTarget, Declarations(), CompositionContentRequirements.None, failing,
            new Rect(0, 0, 8, 8), _ => throw cause, out lease, out _, out error));
        Assert.AreSame(cause, error); Assert.IsNull(lease); Assert.IsTrue(failing.Layer.IsDisposed);
    }
    [TestMethod]
    public void TargetDisposalAlwaysReleasesNativeOwnershipAndReentrantRevocationIsSafe()
    {
        var target = Target(); var feature = new Feature(); using var lease = Start(target, feature); var notified = 0;
        lease.Revoked += (_, _) => { notified++; lease.Dispose(); lease.Invalidate(); };
        target.Dispose(); Assert.IsTrue(feature.Layer.IsDisposed); Assert.AreEqual(1, feature.Layer.Disposals);
        Assert.AreEqual(1, notified); Assert.IsFalse(lease.IsActive);
    }
    [TestMethod]
    public void CleanupAndNotificationErrorsAreRetainedAndEveryHandlerRuns()
    {
        using var target = Target(); var feature = new Feature(); using var lease = Start(target, feature);
        feature.Layer.Handle.DisposeError = new InvalidOperationException("handle cleanup");
        feature.Layer.DisposeError = new InvalidOperationException("layer cleanup"); var notified = 0;
        lease.Revoked += (_, _) => throw new InvalidOperationException("callback");
        lease.Revoked += (_, _) => notified++;
        lease.Invalidate(); Assert.AreEqual(1, notified); Assert.IsTrue(feature.Layer.IsDisposed); Assert.IsFalse(lease.IsActive);
        var errors = ((AggregateException)lease.LastError!).Flatten().InnerExceptions;
        Assert.AreEqual(3, errors.Count); lease.Dispose(); Assert.AreEqual(1, feature.Layer.Disposals);
    }
    [TestMethod]
    public void OptionalHostChangeRevokesAndHiddenHostDoesNotPaint()
    {
        using var target = Target(); var feature = new Feature(); using var host = new Host(); using var lease = Start(target, feature, host: host);
        host.Hide(); Assert.IsFalse(lease.IsActive); Assert.IsTrue(feature.Layer.IsDisposed);
        var next = new Feature();
        Assert.IsFalse(DrawingIndependentCompositionLease.TryStart(target, Declarations(), CompositionContentRequirements.None, next,
            new Rect(0, 0, 8, 8), _ => Assert.Fail(), out _, out _, out _, host: host)); Assert.AreEqual(0, next.Creates);
    }
    [TestMethod]
    public void SceneResizeAndDetachWithdrawBeforeOldSurfaceIsUsedAgain()
    {
        using var scene = new DrawingScene(null); using var target = Target(); scene.Children.Add(target);
        var renderer = scene.CreateRenderer(); var feature = new Feature(); renderer.Attach(new Surface());
        renderer.Resize(new(new Size(100, 100), 100, 100, 1, 1)); using var lease = Start(target, feature);
        var reentrantCreates = new Feature();
        lease.Revoked += (_, _) => Assert.IsFalse(DrawingIndependentCompositionLease.TryStart(target, Declarations(), CompositionContentRequirements.None,
            reentrantCreates, new Rect(0, 0, 8, 8), _ => Assert.Fail(), out _, out _, out _));
        renderer.Resize(new(new Size(100, 100), 150, 150, 1.5, 1.5, 1));
        Assert.IsFalse(lease.IsActive); Assert.IsTrue(feature.Layer.IsDisposed); Assert.AreEqual(0, reentrantCreates.Creates);
        var next = new Feature(); using var second = Start(target, next); renderer.Detach();
        Assert.IsFalse(second.IsActive); Assert.IsTrue(next.Layer.IsDisposed);
    }
    [TestMethod]
    public void UnrelatedSiblingPaintDoesNotRevokeButAncestorMovementDoes()
    {
        using var scene = new DrawingScene(null); using var panel = new DrawingStack(); using var target = Target(); using var sibling = Target();
        scene.Children.Add(panel); panel.Children.Add(target); panel.Children.Add(sibling);
        var renderer = scene.CreateRenderer(); renderer.Attach(new Surface()); renderer.Resize(new(new Size(100, 100), 100, 100, 1, 1));
        var feature = new Feature(); using var lease = Start(target, feature);
        sibling.InvalidateVisual(); Assert.IsTrue(lease.IsActive);
        panel.Arrange(new Rect(10, 0, 100, 100)); Assert.IsFalse(lease.IsActive); Assert.IsTrue(feature.Layer.IsDisposed);
        renderer.Detach();
    }
    [TestMethod]
    public void PauseFailureWithdrawsWholePublicationAndSilentDisposeDoesNotStartFallback()
    {
        using var target = Target(); var feature = new Feature(); using var lease = Start(target, feature); var notified = 0;
        lease.Revoked += (_, _) => notified++; feature.Layer.Handle.PauseError = new InvalidOperationException("pause");
        Assert.ThrowsExactly<InvalidOperationException>(() => lease.Pause()); Assert.AreEqual(1, notified); Assert.IsTrue(feature.Layer.IsDisposed);
        var next = new Feature(); var explicitLease = Start(target, next); explicitLease.Revoked += (_, _) => Assert.Fail();
        explicitLease.Dispose(); Assert.IsTrue(next.Layer.IsDisposed);
    }
    private static DrawingCompositionPublication Publication(Rect bounds, DrawingCompositionPlacement placement = DrawingCompositionPlacement.TargetOverlay)
        => new(bounds, new Rect(0, 0, bounds.Width, bounds.Height), placement, DrawingCompositionSnapshotGuarantees.All);
    private static bool Publish(Fixture tree, Feature feature, DrawingCompositionPublication publication,
        out DrawingIndependentCompositionLease? lease, out string reason, Action<IDrawingContext>? painter = null)
        => DrawingIndependentCompositionLease.TryStart(tree.Target, Declarations(), CompositionContentRequirements.None,
            feature, publication, painter ?? (_ => { }), out lease, out reason, out _);
    [TestMethod]
    public void StrictSnapshotRequiresAllPainterPromisesAndBoundedEffectOutput()
    {
        using var tree = new Fixture(); var feature = new Feature();
        foreach (var missing in new[] { DrawingCompositionSnapshotGuarantees.FixedPixels,
            DrawingCompositionSnapshotGuarantees.ExcludesTargetOpacity, DrawingCompositionSnapshotGuarantees.CompleteOutput })
        {
            var publication = new DrawingCompositionPublication(tree.Bounds, new Rect(0, 0, 20, 10),
                DrawingCompositionPlacement.TargetOverlay, DrawingCompositionSnapshotGuarantees.All & ~missing);
            Assert.IsFalse(Publish(tree, feature, publication, out _, out var reason, _ => Assert.Fail()));
            StringAssert.Contains(reason, "UnprovenSnapshot");
        }
        var overflow = new DrawingCompositionPublication(tree.Bounds, new Rect(-2, -2, 24, 14),
            DrawingCompositionPlacement.TargetOverlay, DrawingCompositionSnapshotGuarantees.All);
        Assert.IsFalse(Publish(tree, feature, overflow, out _, out var rejected, _ => Assert.Fail()));
        StringAssert.Contains(rejected, "OutputOutsideSnapshot"); Assert.AreEqual(0, feature.Creates);
        var nativeStack = new DrawingCompositionPublication(tree.Bounds, new Rect(0, 0, 20, 10),
            DrawingCompositionPlacement.TargetOverlay, DrawingCompositionSnapshotGuarantees.FixedDecoration);
        Assert.IsFalse(Publish(tree, feature, nativeStack, out _, out rejected, _ => Assert.Fail()));
        StringAssert.Contains(rejected, "UnprovenNativeStack"); Assert.AreEqual(0, feature.Creates);
    }
    [TestMethod]
    public void InvalidCoordinatesAndSurfaceOverflowNeverAllocateOrPaint()
    {
        using var tree = new Fixture(); var feature = new Feature();
        foreach (var bounds in new[] { new Rect(double.NaN, 0, 20, 10), new Rect(0, 0, -1, 10),
            new Rect(0, 0, 0, 10), new Rect(double.MaxValue, 0, double.MaxValue, 10) })
        {
            Assert.IsFalse(Publish(tree, feature, Publication(bounds), out _, out var reason, _ => Assert.Fail()));
            StringAssert.Contains(reason, "InvalidBounds");
        }
        Assert.IsFalse(Publish(tree, feature, Publication(new Rect(90, 90, 20, 10), DrawingCompositionPlacement.SurfaceOverlay),
            out _, out var outside, _ => Assert.Fail()));
        StringAssert.Contains(outside, "OutsideSurface"); Assert.AreEqual(0, feature.Creates);
    }
    [TestMethod]
    public void StrictDirectPublisherNeedsSurfaceMetricsAndHiddenAncestryIsRejected()
    {
        using var target = Target(); var feature = new Feature();
        Assert.IsFalse(DrawingIndependentCompositionLease.TryStart(target, Declarations(), CompositionContentRequirements.None,
            feature, Publication(new Rect(0, 0, 8, 8), DrawingCompositionPlacement.SurfaceOverlay), _ => Assert.Fail(),
            out _, out var reason, out _));
        StringAssert.Contains(reason, "SurfaceUnavailable");
        using var host = new Host();
        Assert.IsTrue(DrawingIndependentCompositionLease.TryStart(target, Declarations(), CompositionContentRequirements.None,
            feature, Publication(new Rect(0, 0, 8, 8), DrawingCompositionPlacement.SurfaceOverlay), _ => { },
            out var lease, out reason, out _, host: host), reason); lease!.Dispose();
        using var tree = new Fixture(); tree.Panel.IsVisible = false;
        Assert.AreEqual(DrawingCompositionPublicationReason.HiddenTarget, Publication(tree.Bounds).Analyze(tree.Target).Reason);
    }
    [TestMethod]
    public void NestedTranslationUsesDipsAndDoesNotDoubleScaleWithSurfaceDpi()
    {
        using var tree = new Fixture(); var publication = Publication(tree.Bounds);
        Assert.IsTrue(publication.Analyze(tree.Target).IsEligible);
        Assert.AreEqual(new Rect(14, 16, 20, 10), publication.Bounds);
        var feature = new Feature(); Assert.IsTrue(Publish(tree, feature, publication, out var lease, out var reason), reason);
        using (lease) { Assert.AreEqual(tree.Bounds, feature.LastBounds); Assert.AreEqual(1, feature.Creates); }
        Assert.AreEqual(DrawingCompositionPublicationReason.CoordinateMismatch,
            Publication(new Rect(15, 16, 19, 10)).Analyze(tree.Target).Reason);
        using var unhosted = Target();
        Assert.IsTrue(Publication(new Rect(0, 0, 8, 8), DrawingCompositionPlacement.SurfaceOverlay)
            .Analyze(unhosted, new RenderSurfaceInfo(new Size(100, 100), 150, 150, 1.5, 1)).IsEligible);
    }
    [TestMethod]
    public void TargetOverlayRejectsRectangularAndGeometryAncestorClipWithoutCropping()
    {
        using var tree = new Fixture(); var publication = Publication(tree.Bounds);
        tree.Panel.Arrange(new Rect(10, 10, 15, 15));
        Assert.AreEqual(DrawingCompositionPublicationReason.ClippedOutput, publication.Analyze(tree.Target).Reason);
        tree.Panel.ClipToBounds = false; Assert.IsTrue(publication.Analyze(tree.Target).IsEligible);
        tree.Panel.Clip = DrawingGeometry.Rectangle(new Rect(0, 0, 80, 80));
        Assert.AreEqual(DrawingCompositionPublicationReason.GeometryClip, publication.Analyze(tree.Target).Reason);
        // An explicit surface decoration does not pretend to inherit the target's clip.
        Assert.IsTrue(Publication(tree.Bounds, DrawingCompositionPlacement.SurfaceOverlay).Analyze(tree.Target).IsEligible);
    }
    [TestMethod]
    public void TargetOverlayRejectsTransformsOpacityAndEffectsInsteadOfFlatteningGroups()
    {
        using var tree = new Fixture(); var publication = Publication(tree.Bounds);
        tree.Panel.RenderTransform = DrawingTransform.Scaling(2, 1);
        Assert.AreEqual(DrawingCompositionPublicationReason.UnsupportedTransform, publication.Analyze(tree.Target).Reason);
        tree.Panel.RenderTransform = DrawingTransform.Identity; tree.Panel.Opacity = .5;
        Assert.AreEqual(DrawingCompositionPublicationReason.AncestorOpacity, publication.Analyze(tree.Target).Reason);
        tree.Panel.ClearValue(DrawingElement.OpacityProperty); tree.Panel.Effects = new DrawingEffectChain(new DrawingBlurEffect(1));
        Assert.AreEqual(DrawingCompositionPublicationReason.EffectBoundary, publication.Analyze(tree.Target).Reason);
        tree.Panel.Effects = DrawingEffectChain.Empty;
        var visual = DrawingComposition.GetElementVisual(tree.Panel); visual.OffsetX = 1;
        Assert.AreEqual(DrawingCompositionPublicationReason.UnsupportedTransform, publication.Analyze(tree.Target).Reason);
        visual.OffsetX = 0; visual.Opacity = .5;
        Assert.AreEqual(DrawingCompositionPublicationReason.AncestorOpacity, publication.Analyze(tree.Target).Reason);
    }
    [TestMethod]
    public void PaintSlotFollowsStableZOrderNotCollectionPositionOrOverlapAssumptions()
    {
        using var tree = new Fixture(); using var sibling = Target(); tree.Panel.Children.Add(sibling);
        sibling.Arrange(new Rect(60, 60, 10, 10)); var publication = Publication(tree.Bounds);
        Assert.AreEqual(DrawingCompositionPublicationReason.LaterPaintedContent, publication.Analyze(tree.Target).Reason);
        sibling.ZIndex = -1; Assert.IsTrue(publication.Analyze(tree.Target).IsEligible);
        sibling.ZIndex = 0; sibling.IsVisible = false; Assert.IsTrue(publication.Analyze(tree.Target).IsEligible);
        sibling.IsVisible = true; tree.Target.ZIndex = 1; Assert.IsTrue(publication.Analyze(tree.Target).IsEligible);
        Assert.IsTrue(Publication(tree.Bounds, DrawingCompositionPlacement.SurfaceOverlay).Analyze(tree.Target).IsEligible);
    }
    [TestMethod]
    public void ActiveSharedPresentationAndLateChildVisualRequireSharedDrawing()
    {
        using var tree = new Fixture(); var publication = Publication(tree.Bounds);
        var visual = DrawingComposition.GetElementVisual(tree.Panel);
        using var animation = visual.Compositor.CreateDoubleKeyFrameAnimation(); animation.InsertKeyFrame(1, 10);
        using var handle = visual.StartAnimation(CompositionVisual.OffsetXProperty, animation);
        Assert.AreEqual(DrawingCompositionPublicationReason.SharedComposition, publication.Analyze(tree.Target).Reason);
        handle.Dispose();
        using var child = visual.Compositor.CreateContainerVisual(); DrawingComposition.SetChildVisual(tree.Panel, child);
        Assert.AreEqual(DrawingCompositionPublicationReason.SharedComposition, publication.Analyze(tree.Target).Reason);
    }
    [TestMethod]
    public void SiblingVisibilityOrZOrderChangeWithdrawsTargetOverlayButNotUnrelatedPaint()
    {
        using var tree = new Fixture(); using var sibling = Target(); sibling.ZIndex = -1; tree.Panel.Children.Add(sibling);
        var feature = new Feature(); Assert.IsTrue(Publish(tree, feature, Publication(tree.Bounds), out var lease, out var reason), reason);
        using (lease)
        {
            var revoked = 0; lease!.Revoked += (_, _) => revoked++;
            sibling.InvalidateVisual(); Assert.IsTrue(lease.IsActive);
            sibling.ZIndex = 2; Assert.IsFalse(lease.IsActive); Assert.AreEqual(1, revoked); Assert.IsTrue(feature.Layer.IsDisposed);
        }
        sibling.IsVisible = false; var next = new Feature();
        Assert.IsTrue(Publish(tree, next, Publication(tree.Bounds), out lease, out reason), reason);
        using (lease) { sibling.IsVisible = true; Assert.IsFalse(lease!.IsActive); Assert.IsTrue(next.Layer.IsDisposed); }
    }
    [TestMethod]
    public void NewSiblingAndPublicationTimeStackChangesRevokeWholeLayer()
    {
        using var tree = new Fixture(); var feature = new Feature();
        Assert.IsTrue(Publish(tree, feature, Publication(tree.Bounds), out var lease, out var reason), reason);
        using var sibling = Target();
        using (lease) { tree.Panel.Children.Add(sibling); Assert.IsFalse(lease!.IsActive); Assert.IsTrue(feature.Layer.IsDisposed); }
        sibling.ZIndex = -1; var next = new Feature();
        Assert.IsFalse(Publish(tree, next, Publication(tree.Bounds), out lease, out _, _ => sibling.ZIndex = 2));
        Assert.IsNull(lease); Assert.AreEqual(1, next.Layer.Disposals);
    }
    [TestMethod]
    public void ExcessivePaintOrderIsRejectedBeforePublication()
    {
        using var tree = new Fixture(); var siblings = new List<DrawingBorder>();
        try
        {
            for (var i = 0; i < 1024; i++)
            { var sibling = new DrawingBorder { IsVisible = false }; siblings.Add(sibling); tree.Panel.Children.Add(sibling); }
            var feature = new Feature();
            Assert.IsFalse(Publish(tree, feature, Publication(tree.Bounds), out _, out var reason, _ => Assert.Fail()));
            StringAssert.Contains(reason, "UnknownPaintOrder"); Assert.AreEqual(0, feature.Creates);
        }
        finally { foreach (var sibling in siblings) sibling.Dispose(); }
    }
    private sealed class Fixture : IDisposable
    {
        public DrawingScene Scene { get; } = new(null);
        public DrawingPanel Panel { get; } = new(); public DrawingBorder Target { get; } = DrawingIndependentCompositionLeaseTests.Target();
        public Rect Bounds => new(14, 16, 20, 10); private readonly IRenderSurfaceRenderer _renderer;
        public Fixture()
        {
            Scene.Children.Add(Panel); Panel.Children.Add(Target); _renderer = Scene.CreateRenderer(); _renderer.Attach(new Surface());
            _renderer.Resize(new(new Size(100, 100), 100, 100, 1, 1));
            Panel.Arrange(new Rect(10, 10, 80, 80)); Target.Arrange(new Rect(4, 6, 20, 10));
        }
        public void Dispose() { _renderer.Detach(); Scene.Dispose(); Panel.Dispose(); Target.Dispose(); }
    }
    private sealed class Feature : IRenderSurfaceIndependentCompositionFeature, IIndependentCompositionCapabilitiesProvider
    {
        public string Backend => "lease test";
        public IndependentCompositionCapabilities IndependentCapabilities => IndependentCompositionCapabilities.PlatformClock;
        public Layer Layer = new(); public int Creates; public Rect LastBounds;
        public IIndependentCompositionLayer CreateLayer(Rect bounds, Action<IDrawingContext> painter)
        { Creates++; LastBounds = bounds; try { painter(null!); return Layer; } catch { Layer.Dispose(); throw; } }
    }
    private sealed class Layer : IIndependentCompositionLayer
    {
        public bool IsDisposed { get; private set; } public long Generation => 1; public Rect Bounds => new(0, 0, 8, 8);
        public Exception? LastCallbackError => null; public Exception? DisposeError; public double Baseline; public int Disposals;
        public readonly Handle Handle = new();
        public void Update(Rect bounds, Action<IDrawingContext> painter) => throw new NotSupportedException();
        public void SetValue(CompositionProperty<double> property, double value) => Baseline = value;
        public IIndependentCompositionAnimation StartAnimation(IndependentDoubleAnimation animation) => Handle;
        public void Dispose() { IsDisposed = true; Disposals++; if (DisposeError is { } error) throw error; }
    }
    private sealed class Handle : IIndependentCompositionAnimation
    {
        public bool IsCompleted => false; public bool IsCanceled { get; private set; } public bool IsPaused { get; private set; }
        public Exception? PauseError, DisposeError; public event EventHandler? Completed { add { } remove { } }
        public void Pause() { if (PauseError is { } error) throw error; IsPaused = true; } public void Resume() => IsPaused = false;
        public void Dispose() { IsCanceled = true; if (DisposeError is { } error) throw error; }
    }
    private sealed class Surface : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true; public RenderSurfaceInfo Info { get; } = new(new Size(100, 100), 100, 100, 1, 1);
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => this as TFeature;
        public IDrawingSession BeginDraw() => throw new NotSupportedException("Lifecycle-only surface.");
    }
    private sealed class Host : IRenderSurfaceHost
    {
        public IRenderSurface Surface { get; } = new Surface(); public IPlatformView PlatformView => null!; public bool IsVisible { get; private set; } = true;
        public event EventHandler? StateChanged; public event EventHandler? Frame { add { } remove { } }
        public void SetFrame(Rect rect) { } public void RequestFrame() { } public void CancelFrame() { }
        public void Hide() { IsVisible = false; StateChanged?.Invoke(this, EventArgs.Empty); } public void Dispose() => Hide();
    }
}
