using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using Fixture = MicroSugar.Mxui.ContractTests.DrawingSubtreeSnapshotTests.Fixture;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingTranslationOffloadTests
{
    internal static DrawingStyleAnimation Move(double x = 20, double y = 10, DrawingAnimationFillMode fill = DrawingAnimationFillMode.Both)
        => DrawingStyleAnimation.ForTransform(DrawingElement.RenderTransformProperty,
            new(new[] { new DrawingKeyframe<DrawingTransform>(0, DrawingTransform.Identity),
                new DrawingKeyframe<DrawingTransform>(1, DrawingTransform.Translation(x, y)) }, TimeSpan.FromSeconds(1))).WithFillMode(fill);
    private static DrawingStyleAnimation Fade() => DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty,
        new(new[] { new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, .5) }, TimeSpan.FromSeconds(1)));
    private static void Enable(Fixture tree) => tree.Feature.Groups = IndependentCompositionGroupGuarantees.ExactTranslation;
    private static bool Contains(Rect a, Rect b) => a.Left <= b.Left && a.Top <= b.Top && a.Right >= b.Right && a.Bottom >= b.Bottom;

    [TestMethod]
    [DataRow(1d)] [DataRow(1.5d)] [DataRow(2d)]
    public void CompleteMovementIncludesBaselineFillAndAlignedEffectPixels(double scale)
    {
        using var tree = new Fixture(scale, effects: true, scaleY: 2);
        tree.Target.SetValueFromProvider(DrawingElement.RenderTransformProperty, DrawingTransform.Translation(-12, 8), BindableValuePriority.Style, new object());
        var plan = DrawingTranslationOffloadPlan.Analyze(tree.Scene, tree.Target, new[] { Move(fill: DrawingAnimationFillMode.None) });
        Assert.IsTrue(plan.IsEligible, plan.Reason); Assert.AreEqual(3, plan.Requests.Count); Assert.AreEqual(3, plan.Baselines.Count);
        var capture = plan.SurfaceBounds;
        Assert.IsTrue(Contains(plan.MovementBounds, capture));
        Assert.IsTrue(Contains(plan.MovementBounds, new(capture.X - 12, capture.Y + 8, capture.Width, capture.Height)));
        Assert.IsTrue(Contains(plan.MovementBounds, new(capture.X + 20, capture.Y + 10, capture.Width, capture.Height)));
        Assert.AreEqual(Math.Round(plan.MovementBounds.X * scale), plan.MovementBounds.X * scale, 1e-9);
        Assert.AreEqual(Math.Round(plan.MovementBounds.Y * 2), plan.MovementBounds.Y * 2, 1e-9);
        Assert.IsFalse(plan.SelectBackend(tree.Feature).Route == IndependentCompositionRoute.Independent);
        Assert.IsFalse(DrawingAnimationOffloadPlan.Analyze(new[] { Move() }, tree.Target, CompositionContentRequirements.None).IsEligible);
    }

    [TestMethod]
    public void EndpointsAndCancelBaselineOutsideSurfaceAreRejectedBeforeCapture()
    {
        using var tree = new Fixture(); Enable(tree);
        foreach (var declaration in new[] { Move(100, 0), Move(-50, 0) })
        {
            var plan = DrawingTranslationOffloadPlan.Analyze(tree.Scene, tree.Target, new[] { declaration });
            Assert.IsFalse(plan.IsEligible); Assert.AreEqual(0, plan.Requests.Count); Assert.AreEqual(0, plan.Baselines.Count);
            using var playback = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { declaration });
            Assert.AreEqual(DrawingDecorationState.Shared, playback.State); Assert.AreEqual(0, tree.Feature.Creates);
        }
        tree.Target.SetValueFromProvider(DrawingElement.RenderTransformProperty, DrawingTransform.Translation(-50, 0), BindableValuePriority.Style, new object());
        Assert.IsFalse(DrawingTranslationOffloadPlan.Analyze(tree.Scene, tree.Target, new[] { Move() }).IsEligible);
    }

    [TestMethod]
    public void AncestorViewportMustContainWholeMovementNotOnlyTheStartingImage()
    {
        using var tree = new Fixture(); Enable(tree); using var parent = new DrawingPanel { ClipToBounds = true };
        tree.Scene.Children.Remove(tree.Target); tree.Scene.Children.Add(parent); parent.Children.Add(tree.Target);
        parent.Arrange(new Rect(0, 0, 110, 120)); tree.Target.Arrange(new Rect(30, 30, 70, 50));
        var plan = DrawingTranslationOffloadPlan.Analyze(tree.Scene, tree.Target, new[] { Move() });
        Assert.IsFalse(plan.IsEligible); StringAssert.Contains(plan.Reason, "ClippedOutput");
        parent.Arrange(new Rect(0, 0, 150, 120));
        Assert.IsTrue(DrawingTranslationOffloadPlan.Analyze(tree.Scene, tree.Target, new[] { Move() }).IsEligible);
    }

    [TestMethod]
    public void LiveSourcesPresentationScalingBudgetAndMixedPropertiesRemainShared()
    {
        using var tree = new Fixture(); Enable(tree);
        tree.Target.RenderTransformSource = new TranslateTransform();
        Assert.IsFalse(DrawingTranslationOffloadPlan.Analyze(tree.Scene, tree.Target, new[] { Move() }).IsEligible);
        tree.Target.RenderTransformSource = null;
        DrawingComposition.GetElementVisual(tree.Target).OffsetX = 1;
        Assert.IsFalse(DrawingTranslationOffloadPlan.Analyze(tree.Scene, tree.Target, new[] { Move() }).IsEligible);
        DrawingComposition.GetElementVisual(tree.Target).OffsetX = 0;
        tree.Scene.LayerBudgetBytes = 1;
        Assert.IsFalse(DrawingTranslationOffloadPlan.Analyze(tree.Scene, tree.Target, new[] { Move() }).IsEligible);
        tree.Scene.LayerBudgetBytes = 256L * 1024 * 1024;
        var scaling = DrawingStyleAnimation.ForTransform(DrawingElement.RenderTransformProperty, new(new[] {
            new DrawingKeyframe<DrawingTransform>(0, DrawingTransform.Identity), new DrawingKeyframe<DrawingTransform>(1, new DrawingTransform(1.2, 0, 0, 1, 0, 0)) }, TimeSpan.FromSeconds(1)));
        Assert.IsFalse(DrawingTranslationOffloadPlan.Analyze(tree.Scene, tree.Target, new[] { scaling, Fade() }).IsEligible);
        Assert.AreEqual(0, tree.Feature.Creates);
    }

    [TestMethod]
    public void FullGroupStartsOnlyAfterSharedSubmissionAndRestoresAtSameFallbackPhase()
    {
        TestSnapshots.RequireBackend();
        using var tree = new Fixture(); Enable(tree);
        using var playback = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { Move(), Fade() });
        Assert.AreEqual(DrawingDecorationState.AwaitingPresentation, playback.State, playback.Reason);
        var layer = tree.Feature.Layers.Single(); Assert.AreEqual(0, layer.GroupStarts); Assert.AreEqual(0d, layer.Opacity);
        tree.Render(); Assert.AreEqual(DrawingDecorationState.Native, playback.State, playback.Reason);
        Assert.AreEqual(1, layer.GroupStarts); Assert.AreEqual(0, layer.Starts); Assert.AreEqual(3, layer.Group!.Animations.Count);
        Assert.IsTrue(tree.Target.RenderTransform.IsIdentity); Assert.AreEqual(1d, tree.Target.Opacity);
        tree.Now = TimeSpan.FromMilliseconds(400); playback.Invalidate();
        Assert.AreEqual(DrawingDecorationState.Shared, playback.State); Assert.AreEqual(8d, tree.Target.RenderTransform.OffsetX, 1e-9);
        Assert.AreEqual(4d, tree.Target.RenderTransform.OffsetY, 1e-9); Assert.AreEqual(.8, tree.Target.Opacity, 1e-9);
        Assert.IsFalse(tree.Scene.Decorations.Suppresses(tree.Target)); Assert.AreEqual(1, tree.Feature.NativeLayers.ActiveLayerCount);
        Assert.IsFalse(layer.GroupHandle!.IsCanceled, "The layer keeps moving in step until the shared frame has replaced it.");
        tree.Now += TimeSpan.FromMilliseconds(100); tree.Scene.Animations.Tick(TimeSpan.FromSeconds(10));
        Assert.AreEqual(10d, tree.Target.RenderTransform.OffsetX, 1e-9); Assert.AreEqual(.75, tree.Target.Opacity, 1e-9);
        playback.Dispose(); Assert.IsTrue(tree.Target.RenderTransform.IsIdentity); Assert.AreEqual(1d, tree.Target.Opacity);
        tree.AssertHandsOver(); Assert.IsTrue(layer.GroupHandle.IsCanceled);
    }

    [TestMethod]
    public void BaselineTransformIsNotBakedIntoSnapshotAndConstantOpacityIsPreserved()
    {
        TestSnapshots.RequireBackend();
        using var reference = new Fixture(); Enable(reference);
        using var referencePlayback = reference.Scene.Decorations.StartSubtree(reference.Target, new[] { Move() });
        var pixels = reference.Feature.Layers.Single().Image!.CopyRgba32Pixels();
        using var tree = new Fixture(); Enable(tree);
        tree.Target.SetValueFromProvider(DrawingElement.RenderTransformProperty, DrawingTransform.Translation(7, 3), BindableValuePriority.Style, new object());
        tree.Target.Opacity = .7;
        using var playback = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { Move(fill: DrawingAnimationFillMode.None) });
        Assert.AreEqual(DrawingDecorationState.AwaitingPresentation, playback.State, playback.Reason);
        var layer = tree.Feature.Layers.Single(); CollectionAssert.AreEqual(pixels, layer.Image!.CopyRgba32Pixels());
        tree.Render(); var group = layer.Group!;
        Assert.AreEqual(7d, group.Baselines.Single(item => item.Property == CompositionVisual.OffsetXProperty).Value);
        var opacity = group.Animations.Single(item => item.Property == CompositionVisual.OpacityProperty);
        Assert.AreEqual(.7, opacity.From); Assert.AreEqual(.7, opacity.To);
        tree.Now = TimeSpan.FromSeconds(2); Assert.IsTrue(playback.IsCompleted); playback.Invalidate();
        Assert.AreEqual(7d, tree.Target.RenderTransform.OffsetX); Assert.AreEqual(.7, tree.Target.Opacity);
    }

    [TestMethod]
    public void PausedHiddenGroupInstallsAtPausedZeroPhaseAndContinuesWithoutWaitingTime()
    {
        using var tree = new Fixture(); Enable(tree);
        using var playback = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { Move() }); playback.Pause();
        tree.Now = TimeSpan.FromSeconds(10); tree.Render(); var layer = tree.Feature.Layers.Single();
        Assert.IsTrue(layer.Group!.StartsPaused); Assert.IsTrue(layer.GroupHandle!.IsPaused);
        Assert.AreEqual(TimeSpan.Zero, playback.Position); playback.Resume(); Assert.IsFalse(layer.GroupHandle.IsPaused);
        tree.Now += TimeSpan.FromMilliseconds(200); playback.Pause(); tree.Now += TimeSpan.FromSeconds(10); playback.Invalidate();
        Assert.IsTrue(playback.IsPaused); Assert.AreEqual(4d, tree.Target.RenderTransform.OffsetX, 1e-9);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void ActivationFailureOrReentrantContentMutationReleasesEntireHiddenGroup(bool reentrant)
    {
        using var tree = new Fixture(); Enable(tree);
        using var playback = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { Move(), Fade() });
        var layer = tree.Feature.Layers.Single();
        if (reentrant) layer.OnStart = () => tree.Child.Background = Brushes.Blue; else layer.FailStart = true;
        tree.Render(); Assert.AreEqual(DrawingDecorationState.Shared, playback.State);
        Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount); Assert.IsTrue(layer.IsDisposed);
        Assert.IsFalse(tree.Scene.Decorations.Suppresses(tree.Target));
        if (reentrant) Assert.IsTrue(layer.GroupHandle!.IsCanceled); else Assert.IsNotNull(playback.LastError);
        Assert.AreEqual(0d, tree.Target.RenderTransform.OffsetX); Assert.AreEqual(1d, tree.Target.Opacity);
    }

    [TestMethod]
    public void MissingAnyGroupGuaranteeCannotPartiallyOffloadOpacityOrAllocatePixels()
    {
        using var tree = new Fixture();
        foreach (var flag in new[] { IndependentCompositionGroupGuarantees.CommonTimeOrigin, IndependentCompositionGroupGuarantees.AtomicStart,
            IndependentCompositionGroupGuarantees.AtomicPauseResume, IndependentCompositionGroupGuarantees.AtomicCancelAndRestore,
            IndependentCompositionGroupGuarantees.LayerLocalTopLeft, IndependentCompositionGroupGuarantees.ExactTranslationPixels })
        {
            tree.Feature.Groups = IndependentCompositionGroupGuarantees.ExactTranslation & ~flag;
            using var playback = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { Move(), Fade() });
            Assert.AreEqual(DrawingDecorationState.Shared, playback.State); Assert.AreEqual(0, tree.Feature.Creates);
        }
    }

    [TestMethod]
    public void OptInCssEquivalentGroupUsesSnapshotAndSelectorWithdrawalRestoresModel()
    {
        using var tree = new Fixture(); Enable(tree); DrawingComposition.SetPreferNativeStyleAnimations(tree.Target, true);
        using var style = new DrawingStyleSheet(new[] { new DrawingStyleRule(DrawingStyleSelector.ForClass("move"),
            Array.Empty<DrawingStyleSetter>(), animations: new[] { Move(), Fade() }) }).Attach(tree.Target);
        tree.Target.StyleClasses.Add("move"); tree.Render();
        Assert.AreEqual(DrawingDecorationState.Native, DrawingComposition.GetStyleAnimationDispatch(tree.Target)!.State);
        Assert.AreEqual(1, tree.Feature.Layers.Single().GroupStarts); Assert.IsTrue(tree.Target.RenderTransform.IsIdentity);
        tree.Target.StyleClasses.Remove("move"); tree.AssertHandsOver();
        Assert.IsTrue(tree.Target.RenderTransform.IsIdentity); Assert.AreEqual(1d, tree.Target.Opacity);
    }

    [TestMethod]
    [DataRow(1d, false)] [DataRow(1.5d, false)] [DataRow(1d, true)] [DataRow(1.5d, true)]
    public void MovingSnapshotMatchesSharedPixelsWithoutDoubleBaselineOrOrigin(double scale, bool effects)
    {
        using var reference = new Fixture(scale, effects);
        using var shared = Move().Start(reference.Scene, reference.Target);
        reference.Scene.Animations.Tick(TimeSpan.FromMilliseconds(600)); reference.Render();
        using var tree = new Fixture(scale, effects); Enable(tree);
        tree.Target.SetValueFromProvider(DrawingElement.RenderTransformProperty, DrawingTransform.Translation(7, 3), BindableValuePriority.Style, new object());
        using var playback = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { Move() });
        tree.Render(); Assert.AreEqual(DrawingDecorationState.Native, playback.State, playback.Reason);
        var layer = tree.Feature.Layers.Single(); var image = layer.Image!;
        var expected = reference.Surface.Image!.CopyRgba32Pixels(); var actual = TestSnapshots.Capture(tree.Surface.Info.PixelWidth, tree.Surface.Info.PixelHeight, ctx =>
        {
            ((IImageDrawingContext)ctx).DrawImage(tree.Surface.Image!, new Rect(0, 0, tree.Surface.Info.PixelWidth, tree.Surface.Info.PixelHeight), new Rect(0, 0, 160, 120));
            ((IImageDrawingContext)ctx).DrawImage(image, new Rect(0, 0, image.PixelWidth, image.PixelHeight), new Rect(layer.Bounds.X + 12, layer.Bounds.Y + 6, layer.Bounds.Width, layer.Bounds.Height));
        }, scale).CopyRgba32Pixels();
        Assert.AreEqual(0, expected.Zip(actual, (a, b) => Math.Abs(a - b)).Count(diff => diff > 3));
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void ReverseAlternateDelayAndFillPreserveSharedMatrixPhase(bool perLeg)
    {
        using var tree = new Fixture();
        foreach (var easing in new[] { DrawingEasing.Linear, DrawingEasing.EaseIn, DrawingEasing.EaseOut, DrawingEasing.EaseInOut })
        {
            var timeline = new DrawingTransformKeyframeTimeline(new[] { new DrawingKeyframe<DrawingTransform>(0, DrawingTransform.Translation(-5, 4)),
                new DrawingKeyframe<DrawingTransform>(1, DrawingTransform.Translation(20, 10)) }, TimeSpan.FromMilliseconds(100),
                TimeSpan.FromMilliseconds(7), 4, true, easing, iterationsPerLeg: perLeg, reverseDirection: true);
            var declaration = DrawingStyleAnimation.ForTransform(DrawingElement.RenderTransformProperty, timeline).WithFillMode(DrawingAnimationFillMode.Both);
            var plan = DrawingTranslationOffloadPlan.Analyze(tree.Scene, tree.Target, new[] { declaration }); Assert.IsTrue(plan.IsEligible, plan.Reason);
            var x = plan.Requests.Single(request => request.Property == CompositionVisual.OffsetXProperty);
            var native = new DrawingDoubleTimeline(x.From, x.To, x.Duration, x.Delay, x.IterationCount, x.AutoReverse, x.Easing switch {
                CompositionEasing.EaseIn => DrawingEasing.EaseIn, CompositionEasing.EaseOut => DrawingEasing.EaseOut,
                CompositionEasing.EaseInOut => DrawingEasing.EaseInOut, _ => DrawingEasing.Linear });
            Assert.AreEqual(timeline.TotalDuration, native.TotalDuration);
            for (var tick = 0; tick <= timeline.TotalDuration.TotalMilliseconds + 1; tick++)
                Assert.AreEqual(timeline.Evaluate(TimeSpan.FromMilliseconds(tick)).OffsetX, native.Evaluate(TimeSpan.FromMilliseconds(tick)), 1e-10);
            Assert.IsFalse(DrawingTranslationOffloadPlan.Analyze(tree.Scene, tree.Target, new[] { declaration.WithFillMode(DrawingAnimationFillMode.Forward) }).IsEligible);
        }
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void SubmissionFailureOrDpiChangeReleasesWaitingGroupWithoutStarting(bool resize)
    {
        if (!resize) TestSnapshots.RequireBackend();
        using var tree = new Fixture(); Enable(tree);
        using var playback = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { Move() });
        var layer = tree.Feature.Layers.Single();
        if (resize) tree.Renderer.Resize(new(new Size(160, 120), 240, 180, 1.5, 1.5, 2));
        else { tree.Surface.FailSubmit = true; Assert.ThrowsExactly<InvalidOperationException>(() => tree.Render()); }
        Assert.AreEqual(0, layer.GroupStarts); Assert.IsTrue(layer.IsDisposed);
        Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount); Assert.IsFalse(tree.Scene.Decorations.Suppresses(tree.Target));
    }

    [TestMethod]
    public void LiveAncestorTransformCannotQualifyEvenWhenCurrentlyIdentity()
    {
        using var tree = new Fixture(); tree.Scene.RenderTransformSource = new TranslateTransform();
        Assert.IsFalse(DrawingTranslationOffloadPlan.Analyze(tree.Scene, tree.Target, new[] { Move() }).IsEligible);
    }

    [TestMethod]
    public void DeclaredButUnimplementedGroupRollsBackWithoutStartingScalarMembers()
    {
        var feature = new GroupFeature();
        var curves = new[] { new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, 10, TimeSpan.FromSeconds(1)) };
        var selection = IndependentCompositionSelection.SelectExactTranslationGroup(feature, null, curves);
        Assert.ThrowsExactly<ArgumentException>(() => selection.TryStart(new Rect(0, 0, 10, 10), _ => feature.Paints++, out _, out _));
        Assert.AreEqual(0, feature.Paints);
        Assert.IsFalse(selection.TryStart(new Rect(0, 0, 10, 10), _ => feature.Paints++,
            new[] { new IndependentCompositionBaseline(CompositionVisual.OffsetXProperty, 0) }, out var playback, out var error));
        Assert.IsNull(playback); Assert.IsInstanceOfType<NotSupportedException>(error);
        Assert.IsTrue(feature.Layer.IsDisposed); Assert.AreEqual(0, feature.Layer.Starts);
    }

    [TestMethod]
    public void CompletedWholeGroupStillReceivesPauseResumeAndAtomicCancel()
    {
        var feature = new GroupFeature { Atomic = true };
        var curves = new[] { new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, 10, TimeSpan.FromSeconds(1), holdFinalValue: true),
            new IndependentDoubleAnimation(CompositionVisual.OpacityProperty, 1, .5, TimeSpan.FromSeconds(2), holdFinalValue: true) };
        var selection = IndependentCompositionSelection.SelectExactTranslationGroup(feature, null, curves);
        Assert.IsTrue(selection.TryStart(new Rect(0, 0, 10, 10), _ => { }, new[] {
            new IndependentCompositionBaseline(CompositionVisual.OffsetXProperty, 3), new IndependentCompositionBaseline(CompositionVisual.OpacityProperty, .7) }, out var playback, out var error), error?.Message);
        using (playback) { playback!.Pause(); Assert.IsTrue(feature.Handle.IsPaused); playback.Resume(); Assert.IsFalse(feature.Handle.IsPaused); }
        Assert.IsTrue(feature.Handle.IsCanceled); Assert.IsTrue(feature.Layer.IsDisposed);
    }

    private sealed class GroupFeature : IRenderSurfaceIndependentCompositionFeature, IIndependentCompositionCapabilitiesProvider, IIndependentCompositionGroupCapabilitiesProvider
    {
        internal bool Atomic; internal int Paints; internal readonly ScalarLayer Layer = new(); internal readonly CompletedHandle Handle = new();
        public string Backend => "group failure fixture";
        public IndependentCompositionCapabilities IndependentCapabilities => IndependentCompositionCapabilities.PlatformClock;
        public IndependentCompositionGroupGuarantees GroupGuarantees => IndependentCompositionGroupGuarantees.ExactTranslation;
        public IIndependentCompositionLayer CreateLayer(Rect bounds, Action<IDrawingContext> painter)
        { painter(null!); return Atomic ? new GroupLayer(Layer, Handle) : Layer; }
    }
    private sealed class ScalarLayer : IIndependentCompositionLayer
    {
        internal int Starts; public bool IsDisposed { get; private set; } public long Generation => 1; public Rect Bounds => new(0, 0, 10, 10); public Exception? LastCallbackError => null;
        public void Update(Rect bounds, Action<IDrawingContext> painter) => throw new NotSupportedException();
        public void SetValue(CompositionProperty<double> property, double value) => throw new InvalidOperationException("No partial baselines.");
        public IIndependentCompositionAnimation StartAnimation(IndependentDoubleAnimation request) { Starts++; throw new InvalidOperationException("No scalar start."); }
        public void Dispose() => IsDisposed = true;
    }
    private sealed class GroupLayer(ScalarLayer layer, CompletedHandle handle) : IIndependentCompositionGroupLayer
    {
        public bool IsDisposed => layer.IsDisposed; public long Generation => layer.Generation; public Rect Bounds => layer.Bounds; public Exception? LastCallbackError => null;
        public void Update(Rect bounds, Action<IDrawingContext> painter) => layer.Update(bounds, painter);
        public void SetValue(CompositionProperty<double> property, double value) => layer.SetValue(property, value);
        public IIndependentCompositionAnimation StartAnimation(IndependentDoubleAnimation request) => layer.StartAnimation(request);
        public IIndependentCompositionAnimation StartAnimationGroup(IndependentCompositionAnimationGroup group) => handle;
        public void Dispose() => layer.Dispose();
    }
    private sealed class CompletedHandle : IIndependentCompositionAnimation
    {
        public bool IsCompleted => true; public bool IsCanceled { get; private set; } public bool IsPaused { get; private set; }
        public event EventHandler? Completed { add { } remove { } }
        public void Pause() => IsPaused = true; public void Resume() => IsPaused = false; public void Dispose() => IsCanceled = true;
    }

    [TestMethod]
    public void AtomicRequestCopiesMembersAndRequiresCompleteUniqueBaselines()
    {
        var curves = new[] { new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, 10, TimeSpan.FromSeconds(1)) };
        var values = new[] { new IndependentCompositionBaseline(CompositionVisual.OffsetXProperty, 3) };
        var group = new IndependentCompositionAnimationGroup(curves, values); curves[0] = null!; values[0] = null!;
        Assert.AreEqual(10d, group.Animations[0].To); Assert.AreEqual(3d, group.Baselines[0].Value);
        Assert.ThrowsExactly<ArgumentException>(() => new IndependentCompositionAnimationGroup(group.Animations, Array.Empty<IndependentCompositionBaseline>()));
        Assert.ThrowsExactly<ArgumentException>(() => new IndependentCompositionAnimationGroup(group.Animations, new[] { new IndependentCompositionBaseline(CompositionVisual.OffsetYProperty, 0) }));
    }
}
