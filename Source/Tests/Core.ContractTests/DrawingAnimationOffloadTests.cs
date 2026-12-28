using MicroSugar.Mxui.Animations;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingAnimationOffloadTests
{
    private static DrawingDoubleKeyframeTimeline Timeline(TimeSpan delay = default, int repeat = 1, bool alternate = false,
        DrawingEasing easing = DrawingEasing.Linear, bool perLeg = false, bool reverse = false, IAnimationEasing? curve = null,
        IAnimationEasing? segment = null) => new(new[] { new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, .35, segment) },
            TimeSpan.FromMilliseconds(100), delay, repeat, alternate, easing, curve, perLeg, reverse);
    private static DrawingStyleAnimation Declaration(DrawingDoubleKeyframeTimeline? timeline = null)
        => DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty, timeline ?? Timeline());
    private static DrawingAnimationOffloadPlan Analyze(DrawingElement target, DrawingStyleAnimation declaration,
        CompositionContentRequirements content = CompositionContentRequirements.None,
        DrawingAnimationControlRequirements controls = DrawingAnimationControlRequirements.None)
        => DrawingAnimationOffloadPlan.Analyze(new[] { declaration }, target, content, controls);
    private static DrawingBorder Decoration() => new() { IsHitTestVisible = false };
    private static void Rejected(DrawingAnimationOffloadPlan plan, DrawingAnimationOffloadReason reason)
    { Assert.IsFalse(plan.IsEligible); Assert.AreEqual(reason, plan.Entries[0].Reason); Assert.AreEqual(0, plan.Requests.Count); Assert.AreEqual(0, plan.Baselines.Count); }

    [TestMethod]
    public void TypedFactoriesAndDecoratorsRetainImmutableMetadataWithoutChangingSharedPlayback()
    {
        using var scene = new DrawingScene(null); using var target = Decoration(); scene.Children.Add(target);
        var declaration = DrawingStyleAnimation.ForDouble<DrawingElement>(DrawingElement.OpacityProperty, Timeline())
            .WithFillMode(DrawingAnimationFillMode.None).WithFillMode(DrawingAnimationFillMode.Forward).WithPaused(false);
        var plan = Analyze(target, declaration, controls: DrawingAnimationControlRequirements.PauseResume);
        Assert.IsTrue(plan.IsEligible); Assert.IsTrue(plan.Requests[0].HoldFinalValue);
        Assert.AreEqual(IndependentCompositionAnimationFeatures.PauseResume, plan.RequiredFeatures);
        using var handle = declaration.Start(scene, target);
        Assert.AreEqual(declaration.FillMode, handle.FillMode); Assert.AreEqual(declaration.StartsPaused, handle.IsPaused);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(100)); Assert.AreEqual(.35, target.Opacity, 1e-12);
    }
    [TestMethod]
    [DataRow(DrawingEasing.Linear, false)] [DataRow(DrawingEasing.Linear, true)]
    [DataRow(DrawingEasing.EaseIn, false)] [DataRow(DrawingEasing.EaseIn, true)]
    [DataRow(DrawingEasing.EaseOut, false)] [DataRow(DrawingEasing.EaseOut, true)]
    [DataRow(DrawingEasing.EaseInOut, false)] [DataRow(DrawingEasing.EaseInOut, true)]
    public void ConvertedTimingMatchesSharedSamplingIncludingReverseAndCssLegCounts(DrawingEasing easing, bool reverse)
    {
        using var target = Decoration();
        foreach (var alternate in new[] { false, true }) foreach (var perLeg in new[] { false, true }) foreach (var repeats in new[] { 1, 2, 4 })
        {
            var timeline = Timeline(TimeSpan.FromMilliseconds(7), repeats, alternate, easing, perLeg, reverse);
            var plan = Analyze(target, Declaration(timeline)); Assert.IsTrue(plan.IsEligible, plan.Explanation);
            var request = plan.Requests[0]; using var compositor = new MxuiCompositor(); using var visual = compositor.CreateContainerVisual();
            using var animation = compositor.CreateDoubleKeyFrameAnimation();
            animation.Duration = request.Duration; animation.Delay = request.Delay; animation.IterationCount = request.IterationCount;
            animation.AutoReverse = request.AutoReverse; animation.Easing = request.Easing; animation.HoldFinalValue = request.HoldFinalValue;
            animation.InsertKeyFrame(0, request.From); animation.InsertKeyFrame(1, request.To);
            using var handle = visual.StartAnimation(CompositionVisual.OpacityProperty, animation);
            var elapsed = TimeSpan.Zero;
            while (elapsed < timeline.TotalDuration)
            {
                var delta = TimeSpan.FromMilliseconds(13); if (elapsed + delta > timeline.TotalDuration) delta = timeline.TotalDuration - elapsed;
                compositor.Tick(delta); elapsed += delta;
                Assert.AreEqual(timeline.Evaluate(elapsed), visual.Opacity, 1e-10, $"{easing}/{reverse}/{alternate}/{perLeg}/{repeats}/{elapsed}");
            }
        }
    }
    [TestMethod]
    public void DelayFillAndFiniteAlternateBoundariesAreNotApproximated()
    {
        using var target = Decoration();
        foreach (var fill in new[] { DrawingAnimationFillMode.None, DrawingAnimationFillMode.Forward })
            Rejected(Analyze(target, Declaration(Timeline(TimeSpan.FromMilliseconds(5))).WithFillMode(fill)), DrawingAnimationOffloadReason.DelayWithoutBackwardFill);
        foreach (var fill in new[] { DrawingAnimationFillMode.None, DrawingAnimationFillMode.Forward, DrawingAnimationFillMode.Backward, DrawingAnimationFillMode.Both })
        {
            var plan = Analyze(target, Declaration().WithFillMode(fill)); Assert.IsTrue(plan.IsEligible);
            Assert.AreEqual((fill & DrawingAnimationFillMode.Forward) != 0, plan.Requests[0].HoldFinalValue);
        }
        Rejected(Analyze(target, Declaration(Timeline(repeat: 3, alternate: true, perLeg: true))), DrawingAnimationOffloadReason.PartialAlternateCycle);
        Rejected(Analyze(target, Declaration(Timeline(repeat: 0))), DrawingAnimationOffloadReason.InfiniteTimeline);
    }
    [TestMethod]
    public void MultiFrameArbitraryEasingPausedAndCustomInterpolationRemainSharedWithoutCallingDelegates()
    {
        using var target = Decoration();
        Rejected(Analyze(target, Declaration(new(new[] { new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(.5, .7), new DrawingKeyframe<double>(1, .35) }, TimeSpan.FromSeconds(1)))), DrawingAnimationOffloadReason.MultipleKeyframes);
        var curve = new ExplodingEasing();
        Rejected(Analyze(target, Declaration(Timeline(curve: curve))), DrawingAnimationOffloadReason.CustomEasing);
        Rejected(Analyze(target, Declaration(Timeline(segment: curve))), DrawingAnimationOffloadReason.CustomEasing);
        Rejected(Analyze(target, Declaration().WithPaused(true).WithPaused(false)), DrawingAnimationOffloadReason.InitiallyPaused);
        var custom = DrawingStyleAnimation.ForValue(DrawingElement.OpacityProperty,
            new DrawingKeyframeTimeline<double>(Timeline().Keyframes, TimeSpan.FromSeconds(1), (_, _, _) => throw new InvalidOperationException("interpolator")));
        Rejected(Analyze(target, custom), DrawingAnimationOffloadReason.UnsupportedTimeline);
    }
    [TestMethod]
    public void UnderlyingStyleBaselineIsCapturedButLocalBindingAndActiveProvidersAreNeverReplaced()
    {
        using var target = Decoration(); var provider = new object();
        target.SetValueFromProvider(DrawingElement.OpacityProperty, .6, BindableValuePriority.Style, provider);
        var invalidations = 0; target.Invalidated += (_, _) => invalidations++;
        var plan = Analyze(target, Declaration()); Assert.IsTrue(plan.IsEligible); Assert.AreEqual(.6, plan.Baselines[0].Value);
        Assert.AreEqual(.6, target.Opacity); Assert.AreEqual(ValueSource.Style, target.GetValueSource(DrawingElement.OpacityProperty)); Assert.AreEqual(0, invalidations);
        target.Opacity = .8; Rejected(Analyze(target, Declaration()), DrawingAnimationOffloadReason.LocalOrBinding); target.ClearValue(DrawingElement.OpacityProperty);
        using var binding = new DrawingSourceBinding(DrawingSourceReference.Self, _ => .4);
        target.SetBinding(DrawingElement.OpacityProperty, binding);
        Assert.AreEqual(ValueSource.Binding, target.GetValueSource(DrawingElement.OpacityProperty));
        Rejected(Analyze(target, Declaration()), DrawingAnimationOffloadReason.LocalOrBinding); Assert.AreEqual(.4, target.Opacity);
        target.ClearValue(DrawingElement.OpacityProperty);
        target.SetValueFromProvider(DrawingElement.OpacityProperty, .5, BindableValuePriority.Animation, new object());
        Rejected(Analyze(target, Declaration()), DrawingAnimationOffloadReason.ActiveAnimation);
        Assert.AreEqual(.6, plan.Baselines[0].Value, "A previous plan is a snapshot, not an observer.");
    }
    [TestMethod]
    public void OneUnsupportedDeclarationRejectsTheCompleteGroupAndDoesNotCreateNativePixels()
    {
        using var target = Decoration();
        var declarations = new[] { Declaration(), DrawingStyleAnimation.ForDouble(DrawingElement.WidthProperty, Timeline()) };
        var plan = DrawingAnimationOffloadPlan.Analyze(declarations, target, CompositionContentRequirements.None);
        Assert.AreEqual(DrawingAnimationOffloadReason.Convertible, plan.Entries[0].Reason);
        Assert.AreEqual(DrawingAnimationOffloadReason.LayoutProperty, plan.Entries[1].Reason); Assert.IsFalse(plan.IsEligible); Assert.AreEqual(0, plan.Requests.Count);
        var feature = new RejectingFeature(); var selection = plan.SelectBackend(feature);
        Assert.AreEqual(IndependentCompositionRoute.Shared, selection.Route);
        Assert.IsFalse(selection.TryStart(new Rect(0, 0, 10, 10), _ => Assert.Fail(), out _, out var error)); Assert.IsNull(error);
    }
    [TestMethod]
    public void InputSemanticsFocusAndDynamicContentRejectDecorativeOffload()
    {
        using var target = Decoration();
        foreach (var content in new[] { CompositionContentRequirements.Input, CompositionContentRequirements.Semantics, CompositionContentRequirements.Layout, CompositionContentRequirements.PerFramePainting })
            Rejected(Analyze(target, Declaration(), content), DrawingAnimationOffloadReason.ContentRequiresScene);
        target.IsHitTestVisible = true; Rejected(Analyze(target, Declaration()), DrawingAnimationOffloadReason.InteractiveContent); target.IsHitTestVisible = false;
        using var button = new DrawingButton { Focusable = false, IsHitTestVisible = false }; target.Child = button;
        Rejected(Analyze(target, Declaration()), DrawingAnimationOffloadReason.SemanticContent);
        target.Child = null; target.Focusable = true; Rejected(Analyze(target, Declaration()), DrawingAnimationOffloadReason.InteractiveContent);
        target.Focusable = false; target.Dispose(); Rejected(Analyze(target, Declaration()), DrawingAnimationOffloadReason.TargetDisposed);
    }
    [TestMethod]
    public void AdvancedPlaybackAndUnmappedMatrixColorOrCustomPropertyBehaviorRemainShared()
    {
        using var target = Decoration();
        foreach (var control in new[] { DrawingAnimationControlRequirements.Seek, DrawingAnimationControlRequirements.SpeedRatio, DrawingAnimationControlRequirements.Position, DrawingAnimationControlRequirements.CompletionTask })
            Rejected(Analyze(target, Declaration(), controls: control), DrawingAnimationOffloadReason.PlaybackRequiresScene);
        var transform = DrawingStyleAnimation.ForTransform(DrawingElement.RenderTransformProperty, new(new[]
        { new DrawingKeyframe<DrawingTransform>(0, DrawingTransform.Identity), new DrawingKeyframe<DrawingTransform>(1, DrawingTransform.Translation(20, 0)) }, TimeSpan.FromSeconds(1)));
        Rejected(Analyze(target, transform), DrawingAnimationOffloadReason.TransformPublicationRequired);
        var color = DrawingStyleAnimation.ForColor(DrawingControl.BackgroundProperty, new(new[]
        { new DrawingKeyframe<Color>(0, Color.FromRgb(0, 0, 0)), new DrawingKeyframe<Color>(1, Color.FromRgb(255, 0, 0)) }, TimeSpan.FromSeconds(1)));
        Rejected(Analyze(target, color), DrawingAnimationOffloadReason.UnmappedProperty);
        using var custom = new CoercedDecoration(); Rejected(Analyze(custom, Declaration()), DrawingAnimationOffloadReason.CustomPropertyBehavior);
    }
    [TestMethod]
    public void CustomPropertyCallbacksRequireSharedModelPlaybackAndAreNotInvokedByAnalysis()
    {
        using var target = new CallbackDecoration();
        Rejected(Analyze(target, Declaration()), DrawingAnimationOffloadReason.CustomPropertyBehavior);
        Assert.AreEqual(0, target.Calls); Assert.AreEqual(1d, target.Opacity);
    }
    [TestMethod]
    public void ActualStaticXamlAndCssDeclarationsProduceTheSameCandidateAndKeepComplexInputsShared()
    {
        using var page = new RenderSampleComposition(); using var target = Decoration();
        var rules = page.CreateOffloadDiagnosticRules();
        Assert.AreEqual(3, rules.Count);
        var plans = rules.Select(rule => DrawingAnimationOffloadPlan.Analyze(rule.Animations, target, CompositionContentRequirements.None)).ToArray();
        Assert.AreEqual(2, plans.Count(plan => plan.IsEligible));
        Assert.AreEqual(1, plans.Count(plan => plan.Entries[0].Reason == DrawingAnimationOffloadReason.InfiniteTimeline));
        foreach (var plan in plans.Where(plan => plan.IsEligible))
        { Assert.AreEqual(1, plan.Requests[0].IterationCount); Assert.IsTrue(plan.Requests[0].AutoReverse); }
        Assert.AreEqual(2, plans.Where(plan => plan.IsEligible).Select(plan => plan.Requests[0].Easing).Distinct().Count());
        page.AnalyzeOffload.OnClick(); StringAssert.Contains(page.CompositionStatus.Text!, "InfiniteTimeline");
        Assert.IsNull(page.VisualRoot); Assert.AreEqual(1d, target.Opacity);
    }
    [TestMethod]
    public void InvalidGroupsAndOutOfRangeNativeOpacityDoNotPublish()
    {
        using var target = Decoration();
        Assert.ThrowsExactly<ArgumentException>(() => DrawingAnimationOffloadPlan.Analyze(Array.Empty<DrawingStyleAnimation>(), target, CompositionContentRequirements.None));
        var declaration = Declaration(); Assert.ThrowsExactly<ArgumentException>(() => DrawingAnimationOffloadPlan.Analyze(new[] { declaration, declaration }, target, CompositionContentRequirements.None));
        Rejected(Analyze(target, Declaration(new(new[] { new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, 2) }, TimeSpan.FromSeconds(1)))), DrawingAnimationOffloadReason.InvalidNativeValue);
    }
    private sealed class ExplodingEasing : IAnimationEasing { public double Ease(double progress) => throw new InvalidOperationException("must not sample"); }
    private sealed class RejectingFeature : IRenderSurfaceIndependentCompositionFeature, IIndependentCompositionCapabilitiesProvider
    {
        public string Backend => "must not publish"; public IndependentCompositionCapabilities IndependentCapabilities => IndependentCompositionCapabilities.PlatformClock;
        public IIndependentCompositionLayer CreateLayer(Rect bounds, Action<IDrawingContext> painter) => throw new InvalidOperationException("must not create");
    }
    private sealed class CoercedDecoration : DrawingBorder
    {
        static CoercedDecoration() => DrawingElement.OpacityProperty.OverrideMetadata<CoercedDecoration, double>(1, coerceValue: (_, value) => Math.Max(.5, value));
        public CoercedDecoration() => IsHitTestVisible = false;
    }
    private sealed class CallbackDecoration : DrawingBorder
    {
        public int Calls { get; private set; }
        static CallbackDecoration() => DrawingElement.OpacityProperty.OverrideMetadata<CallbackDecoration, double>(1,
            propertyChanged: (owner, _, _) => owner.Calls++);
        public CallbackDecoration() => IsHitTestVisible = false;
    }
}
