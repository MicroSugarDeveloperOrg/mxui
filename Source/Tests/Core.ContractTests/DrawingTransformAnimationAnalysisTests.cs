using MicroSugar.Mxui.Animations;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.RenderSample;
using Fixture = MicroSugar.Mxui.ContractTests.DrawingSubtreeSnapshotTests.Fixture;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingTransformAnimationAnalysisTests
{
    private static DrawingStyleAnimation Declaration(DrawingTransform from, DrawingTransform to,
        TimeSpan delay = default, int repeat = 1, bool alternate = false, DrawingEasing easing = DrawingEasing.Linear,
        IAnimationEasing? curve = null, IAnimationEasing? segment = null, bool perLeg = false, bool reverse = false)
        => DrawingStyleAnimation.ForTransform(DrawingElement.RenderTransformProperty,
            new(new[] { new DrawingKeyframe<DrawingTransform>(0, from), new DrawingKeyframe<DrawingTransform>(1, to, segment) },
                TimeSpan.FromMilliseconds(100), delay, repeat, alternate, easing, curve, perLeg, reverse));
    private static DrawingStyleAnimation Translation() => Declaration(DrawingTransform.Identity, DrawingTransform.Translation(40, -20));

    [TestMethod]
    public void TypedMetadataSurvivesFillAndPauseDecoratorsWithoutCreatingExecutableNativeRequests()
    {
        using var target = new DrawingPanel { IsHitTestVisible = false };
        var declaration = Translation().WithFillMode(DrawingAnimationFillMode.Forward).WithPaused(false);
        var plan = DrawingAnimationOffloadPlan.Analyze(new[] { declaration }, target, CompositionContentRequirements.None);
        Assert.IsFalse(plan.IsEligible); Assert.AreEqual(0, plan.Requests.Count); Assert.AreEqual(0, plan.Baselines.Count);
        var analysis = plan.Entries.Single().TransformAnalysis!;
        Assert.IsTrue(analysis.IsScalarCompatible); Assert.AreEqual(DrawingTransformAnimationKind.Translation, analysis.Kind);
        Assert.IsFalse(analysis.RequiresRasterizationProof);
        Assert.AreEqual(DrawingAnimationOffloadReason.TransformPublicationRequired, plan.Entries[0].Reason);
        Assert.AreEqual(IndependentCompositionRoute.Shared, plan.SelectBackend(null).Route);
        Assert.AreEqual(DrawingAnimationOffloadReason.InitiallyPaused,
            DrawingTransformAnimationAnalysis.Analyze(declaration.WithPaused(true).WithPaused(false)).Reason);
        Assert.IsTrue(DrawingTransformAnimationAnalysis.Analyze(declaration).IsScalarCompatible, "Immutable decorators must not alter original metadata.");
    }

    [TestMethod]
    [DataRow(DrawingEasing.Linear)] [DataRow(DrawingEasing.EaseIn)]
    [DataRow(DrawingEasing.EaseOut)] [DataRow(DrawingEasing.EaseInOut)]
    public void CommonProgressExactlyRepresentsAxisAlignedMatrixAndSweptInkWithFixedOrigin(DrawingEasing easing)
    {
        var from = new DrawingTransform(.7, 0, 0, 1.3, -20, 12);
        var to = new DrawingTransform(1.6, 0, 0, .8, 36, -25);
        var ink = new Rect(-9, -5, 83, 47); var origin = new Point(37, 21);
        foreach (var reverse in new[] { false, true }) foreach (var perLeg in new[] { false, true })
        {
            var timeline = new DrawingTransformKeyframeTimeline(new[] { new DrawingKeyframe<DrawingTransform>(0, from), new DrawingKeyframe<DrawingTransform>(1, to) },
                TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(7), 4, true, easing, iterationsPerLeg: perLeg, reverseDirection: reverse);
            var progress = new DrawingDoubleTimeline(0, 1, TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(7), 4, true, easing,
                iterationsPerLeg: perLeg, reverseDirection: reverse);
            var analysis = DrawingTransformAnimationAnalysis.Analyze(DrawingStyleAnimation.ForTransform(DrawingElement.RenderTransformProperty, timeline));
            Assert.IsTrue(analysis.IsScalarCompatible); Assert.IsTrue(analysis.RequiresRasterizationProof);
            Assert.IsTrue(analysis.TryGetSweptBounds(ink, origin, out var swept));
            for (var tick = 0L; tick <= timeline.TotalDuration.Ticks; tick += TimeSpan.TicksPerMillisecond)
            {
                var elapsed = TimeSpan.FromTicks(tick); var p = progress.Evaluate(elapsed); var actual = timeline.Evaluate(elapsed);
                double Lerp(double a, double b) => a + (b - a) * p;
                var scalarMatrix = DrawingTransform.Translation(Lerp(from.OffsetX, to.OffsetX) + origin.X, Lerp(from.OffsetY, to.OffsetY) + origin.Y)
                    .Concat(DrawingTransform.Scaling(Lerp(from.M11, to.M11), Lerp(from.M22, to.M22)))
                    .Concat(DrawingTransform.Translation(-origin.X, -origin.Y));
                var resolved = DrawingTransform.Translation(origin.X, origin.Y).Concat(actual).Concat(DrawingTransform.Translation(-origin.X, -origin.Y));
                foreach (var corner in new[] { new Point(ink.Left, ink.Top), new Point(ink.Right, ink.Top), new Point(ink.Left, ink.Bottom), new Point(ink.Right, ink.Bottom) })
                {
                    var point = resolved.TransformPoint(corner); var scalar = scalarMatrix.TransformPoint(corner);
                    Assert.AreEqual(point.X, scalar.X, 1e-10); Assert.AreEqual(point.Y, scalar.Y, 1e-10);
                    Assert.IsTrue(point.X >= swept.Left - 1e-10 && point.X <= swept.Right + 1e-10 &&
                        point.Y >= swept.Top - 1e-10 && point.Y <= swept.Bottom + 1e-10);
                }
            }
        }
    }

    [TestMethod]
    public void SweptBoundsIncludeNegativeInkAndOriginCompensationButNotBaselineOrDpi()
    {
        var analysis = DrawingTransformAnimationAnalysis.Analyze(Declaration(DrawingTransform.Identity, new(2, 0, 0, .5, 10, -2)));
        Assert.IsTrue(analysis.TryGetSweptBounds(new Rect(-5, -10, 20, 30), new Point(10, 10), out var bounds));
        Assert.AreEqual(new Rect(-10, -10, 40, 30), bounds);
        Assert.IsFalse(analysis.TryGetSweptBounds(new Rect(0, 0, double.MaxValue, 10), default, out _));
        Assert.IsFalse(analysis.TryGetSweptBounds(new Rect(0, 0, -1, 10), default, out _));
        Assert.IsFalse(analysis.TryGetSweptBounds(new Rect(0, 0, 10, 10), new Point(double.NaN, 0), out _));
        var rejected = DrawingTransformAnimationAnalysis.Analyze(Declaration(DrawingTransform.Identity, DrawingTransform.Rotation(.2)));
        Assert.IsFalse(rejected.TryGetSweptBounds(new Rect(0, 0, 10, 10), default, out var empty)); Assert.AreEqual(default(Rect), empty);
    }

    [TestMethod]
    public void RotationShearReflectionAndTinyNonzeroTermsAreNeverApproximated()
    {
        foreach (var to in new[] { DrawingTransform.Rotation(.2), DrawingTransform.Skew(.1, 0), new DrawingTransform(1, 1e-16, 0, 1, 0, 0) })
            Assert.AreEqual(DrawingAnimationOffloadReason.NonAxisAlignedTransform,
                DrawingTransformAnimationAnalysis.Analyze(Declaration(DrawingTransform.Identity, to)).Reason);
        var reflection = DrawingTransform.Scaling(-1, 1);
        Assert.AreEqual(DrawingAnimationOffloadReason.ReflectedTransform,
            DrawingTransformAnimationAnalysis.Analyze(Declaration(reflection, reflection)).Reason);
        foreach (var value in new[] { 1e9, 1e-9 })
            Assert.AreEqual(DrawingAnimationOffloadReason.InvalidNativeValue,
                DrawingTransformAnimationAnalysis.Analyze(Declaration(DrawingTransform.Scaling(value, 1), DrawingTransform.Scaling(value, 1))).Reason);
        Assert.AreEqual(DrawingAnimationOffloadReason.InvalidNativeValue,
            DrawingTransformAnimationAnalysis.Analyze(Declaration(DrawingTransform.Translation(1e13, 0), DrawingTransform.Translation(1e13, 0))).Reason);
    }

    [TestMethod]
    public void UnsupportedTimingAndCustomDelegatesRemainSharedWithoutBeingEvaluated()
    {
        var identity = DrawingTransform.Identity; var to = DrawingTransform.Translation(10, 0); var curve = new ExplodingEasing();
        foreach (var declaration in new[] { Declaration(identity, to, curve: curve), Declaration(identity, to, segment: curve) })
            Assert.AreEqual(DrawingAnimationOffloadReason.CustomEasing, DrawingTransformAnimationAnalysis.Analyze(declaration).Reason);
        Assert.AreEqual(DrawingAnimationOffloadReason.InfiniteTimeline, DrawingTransformAnimationAnalysis.Analyze(Declaration(identity, to, repeat: 0)).Reason);
        Assert.AreEqual(DrawingAnimationOffloadReason.PartialAlternateCycle, DrawingTransformAnimationAnalysis.Analyze(Declaration(identity, to, repeat: 3, alternate: true, perLeg: true)).Reason);
        Assert.IsTrue(DrawingTransformAnimationAnalysis.Analyze(Declaration(identity, to, repeat: 1, alternate: true, perLeg: true)).IsScalarCompatible);
        Assert.AreEqual(DrawingAnimationOffloadReason.DelayWithoutBackwardFill,
            DrawingTransformAnimationAnalysis.Analyze(Declaration(identity, to, delay: TimeSpan.FromMilliseconds(1)).WithFillMode(DrawingAnimationFillMode.Forward)).Reason);
        var multi = DrawingStyleAnimation.ForTransform(DrawingElement.RenderTransformProperty, new(new[] {
            new DrawingKeyframe<DrawingTransform>(0, identity), new DrawingKeyframe<DrawingTransform>(.5, to), new DrawingKeyframe<DrawingTransform>(1, identity) }, TimeSpan.FromSeconds(1)));
        Assert.AreEqual(DrawingAnimationOffloadReason.MultipleKeyframes, DrawingTransformAnimationAnalysis.Analyze(multi).Reason);
        var custom = DrawingStyleAnimation.ForValue(DrawingElement.RenderTransformProperty,
            new DrawingKeyframeTimeline<DrawingTransform>(new[] { new DrawingKeyframe<DrawingTransform>(0, identity), new DrawingKeyframe<DrawingTransform>(1, to) },
                TimeSpan.FromSeconds(1), (_, _, _) => throw new InvalidOperationException("must not interpolate")));
        Assert.AreEqual(DrawingAnimationOffloadReason.UnsupportedTimeline, DrawingTransformAnimationAnalysis.Analyze(custom).Reason);
        Assert.ThrowsExactly<ArgumentNullException>(() => DrawingTransformAnimationAnalysis.Analyze(null!));
    }

    [TestMethod]
    public void ScalarCompatibilityDoesNotPartiallyOffloadAnOpacityAndTransformGroup()
    {
        using var tree = new Fixture(); DrawingComposition.SetPreferNativeStyleAnimations(tree.Target, true);
        var fade = DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty, new(new[] {
            new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, .5) }, TimeSpan.FromMilliseconds(100)));
        using var styles = new DrawingStyleSheet(new[] { new DrawingStyleRule(DrawingStyleSelector.ForClass("move"),
            Array.Empty<DrawingStyleSetter>(), animations: new[] { fade, Translation() }) }).Attach(tree.Target);
        var before = tree.Target.LayoutRect; tree.Target.StyleClasses.Add("move"); tree.Render();
        Assert.AreEqual(0, tree.Feature.Creates); Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
        Assert.AreEqual(DrawingDecorationState.Shared, DrawingComposition.GetStyleAnimationDispatch(tree.Target)!.State);
        tree.Scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(.75, tree.Target.Opacity, 1e-12); Assert.AreEqual(20d, tree.Target.RenderTransform.OffsetX, 1e-12);
        Assert.AreEqual(before, tree.Target.LayoutRect); Assert.IsFalse(tree.Scene.Decorations.Suppresses(tree.Target));
        tree.Target.StyleClasses.Remove("move"); Assert.IsTrue(tree.Target.RenderTransform.IsIdentity); Assert.AreEqual(1d, tree.Target.Opacity);
    }

    [TestMethod]
    public void TargetProviderGuardsPrecedeTransformMathematicsAndPreserveValues()
    {
        using var target = new DrawingPanel { IsHitTestVisible = false }; target.RenderTransform = DrawingTransform.Translation(9, 0);
        var plan = DrawingAnimationOffloadPlan.Analyze(new[] { Translation() }, target, CompositionContentRequirements.None);
        Assert.AreEqual(DrawingAnimationOffloadReason.LocalOrBinding, plan.Entries[0].Reason);
        Assert.IsNull(plan.Entries[0].TransformAnalysis); Assert.AreEqual(9d, target.RenderTransform.OffsetX);
        target.ClearValue(DrawingElement.RenderTransformProperty);
        target.SetValueFromProvider(DrawingElement.RenderTransformProperty, DrawingTransform.Translation(7, 0), BindableValuePriority.Animation, new object());
        plan = DrawingAnimationOffloadPlan.Analyze(new[] { Translation() }, target, CompositionContentRequirements.None);
        Assert.AreEqual(DrawingAnimationOffloadReason.ActiveAnimation, plan.Entries[0].Reason); Assert.AreEqual(7d, target.RenderTransform.OffsetX);
    }

    [TestMethod]
    public void ActualGeneratedCssAndXamlKeepTypedMatrixMetadataAndSharedPlayback()
    {
        using var page = new RenderSampleComposition(); var rules = page.CreateTransformDiagnosticRules(); Assert.AreEqual(2, rules.Count);
        var analyses = rules.Select(rule => DrawingTransformAnimationAnalysis.Analyze(rule.Animations.Single())).ToArray();
        Assert.IsTrue(analyses.All(item => item.IsScalarCompatible));
        CollectionAssert.AreEquivalent(new[] { DrawingTransformAnimationKind.Translation, DrawingTransformAnimationKind.AxisAlignedScale }, analyses.Select(item => item.Kind).ToArray());
        page.AnalyzeTransformOffload.OnClick(); StringAssert.Contains(page.CompositionStatus.Text!, "publication");
        foreach (var rule in rules)
        {
            using var scene = new DrawingScene(null); using var target = new DrawingPanel { IsHitTestVisible = false }; scene.Children.Add(target);
            var declaration = rule.Animations.Single(); var analysis = DrawingTransformAnimationAnalysis.Analyze(declaration);
            using var playback = declaration.Start(scene, target); scene.Animations.Tick(TimeSpan.FromMilliseconds(500));
            Assert.AreEqual((analysis.From.OffsetX + analysis.To.OffsetX) / 2, target.RenderTransform.OffsetX, 1e-10);
            Assert.AreEqual((analysis.From.M11 + analysis.To.M11) / 2, target.RenderTransform.M11, 1e-10);
            Assert.IsFalse(DrawingAnimationOffloadPlan.Analyze(rule.Animations, target, CompositionContentRequirements.None).IsEligible);
            playback.Dispose(); Assert.IsTrue(target.RenderTransform.IsIdentity);
        }
    }
    [TestMethod]
    [DataRow(true)] [DataRow(false)]
    public void CommonPageTransformButtonsUseSameTreeAndWithdrawAllSharedContributions(bool css)
    {
        using var tree = new Fixture(); using var page = new RenderSampleComposition();
        tree.Scene.Children.Add(page); page.Arrange(new Rect(0, 0, 150, 1200));
        if (css) page.AutoTranslationAnimation.OnClick(); else page.AutoScaleAnimation.OnClick();
        var target = (DrawingPanel)tree.Scene.Children.Last(); tree.Render();
        var info = DrawingComposition.GetStyleAnimationDispatch(target)!;
        Assert.AreEqual(DrawingDecorationState.Shared, info.State); StringAssert.Contains(info.Reason, "TransformPublicationRequired");
        Assert.AreEqual(0, tree.Feature.Creates); tree.Scene.Animations.Tick(TimeSpan.FromMilliseconds(500));
        Assert.IsFalse(target.RenderTransform.IsIdentity); Assert.AreEqual(1d, target.Opacity);
        page.StopAutoAnimation.OnClick(); Assert.IsTrue(target.RenderTransform.IsIdentity);
        Assert.IsNull(DrawingComposition.GetStyleAnimationDispatch(target)); Assert.AreEqual(0, tree.Scene.Decorations.ActiveCount);
        page.RestoreSubtree.OnClick();
    }
    private sealed class ExplodingEasing : IAnimationEasing { public double Ease(double progress) => throw new InvalidOperationException("must not sample"); }
}
