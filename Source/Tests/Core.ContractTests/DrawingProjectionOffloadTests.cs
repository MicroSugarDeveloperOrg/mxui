using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using Fixture = MicroSugar.Mxui.ContractTests.DrawingSubtreeSnapshotTests.Fixture;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>3D phase 4: a fixed Rotate3DTransform flip qualifies for an exact projection layer; everything else stays shared.</summary>
[TestClass]
public sealed class DrawingProjectionOffloadTests
{
    private static readonly IndependentCompositionCapabilities ProjectionCapabilities = new(IndependentCompositionExecution.PlatformClock,
        IndependentCompositionProperties.All | IndependentCompositionProperties.Projection);

    private static DrawingStyleAnimation Flip(double from, double to, MicroSugar.Mxui.Data.BindableProperty<Rotate3DTransform, double>? angle = null)
        => DrawingStyleAnimation.ForProjection(angle ?? Rotate3DTransform.AngleYProperty,
            new(new[] { new DrawingKeyframe<double>(0, from), new DrawingKeyframe<double>(1, to) }, TimeSpan.FromSeconds(1)))
            .WithFillMode(DrawingAnimationFillMode.Forward);

    private static Rotate3DTransform Prepare(Fixture tree, double depth = 400)
    {
        var projection = new Rotate3DTransform { Depth = depth };
        tree.Target.RenderTransformOrigin = RelativePoint.Center; tree.Target.RenderTransformSource = projection;
        return projection;
    }

    private static void Grant(Fixture tree)
    { tree.Feature.Capabilities = ProjectionCapabilities; tree.Feature.Groups = IndependentCompositionGroupGuarantees.ExactProjection; }

    [TestMethod]
    [DataRow(1d)] [DataRow(1.5d)]
    public void FlipCapturesTheFlatSubtreeAndSweepsEveryProjectedAngle(double dpi)
    {
        using var tree = new Fixture(dpi); Prepare(tree);
        var plan = DrawingProjectionOffloadPlan.Analyze(tree.Scene, tree.Target, new[] { Flip(-30, 40) });
        Assert.IsTrue(plan.IsEligible, plan.Reason);
        Assert.IsTrue(plan.LocalBounds.Width >= 70 && plan.LocalBounds.Height >= 50, $"Flat capture, not the projected quad: {plan.LocalBounds}");
        var angle = plan.Requests.Single(request => request.Property == CompositionVisual.RotationAngleYProperty);
        Assert.AreEqual(-30, angle.From); Assert.AreEqual(40, angle.To); Assert.IsTrue(angle.HoldFinalValue);
        double Fixed(CompositionProperty<double> property)
        {
            var request = plan.Requests.Single(item => item.Property == property);
            Assert.AreEqual(request.From, request.To, property.Name + " is a fixed layer parameter.");
            Assert.AreEqual(request.From, plan.Baselines.Single(item => item.Property == property).Value);
            return request.From;
        }
        Assert.AreEqual(0, Fixed(CompositionVisual.RotationAngleXProperty)); Assert.AreEqual(400, Fixed(CompositionVisual.PerspectiveDepthProperty));
        Assert.AreEqual(35 - plan.LocalBounds.X, Fixed(CompositionVisual.CenterPointXProperty), 1e-9);
        Assert.AreEqual(25 - plan.LocalBounds.Y, Fixed(CompositionVisual.CenterPointYProperty), 1e-9);
        Assert.AreEqual(0, Fixed(CompositionVisual.OffsetXProperty)); Assert.AreEqual(1, Fixed(CompositionVisual.OpacityProperty));
        Assert.AreEqual(0, plan.Baselines.Single(item => item.Property == CompositionVisual.RotationAngleYProperty).Value, "Cancel restores the model angle.");
        // The swept bounds contain the element's own projection (the shared rendering) at every angle, including between samples.
        for (var a = -30d; a <= 40; a += .25)
        {
            var element = DrawingProjectiveTransform.FromAffine(DrawingTransform.Translation(35, 25))
                .Concat(Rotate3DTransform.Compute(0, a, 0, 0, 0, 0, 400)).Concat(DrawingTransform.Translation(-35, -25));
            Assert.IsTrue(element.TryTransformBounds(plan.LocalBounds, out var projected));
            projected = new Rect(projected.X + 30, projected.Y + 30, projected.Width, projected.Height);
            Assert.IsTrue(plan.MovementBounds.Left <= projected.Left + 1e-9 && plan.MovementBounds.Top <= projected.Top + 1e-9 &&
                plan.MovementBounds.Right >= projected.Right - 1e-9 && plan.MovementBounds.Bottom >= projected.Bottom - 1e-9,
                $"{a}°: {projected} outside {plan.MovementBounds}");
        }
    }

    [TestMethod]
    public void OnlyAnExactProjectionBackendIsSelected()
    {
        using var tree = new Fixture(); Prepare(tree);
        var plan = DrawingProjectionOffloadPlan.Analyze(tree.Scene, tree.Target, new[] { Flip(0, 60) });
        Assert.IsTrue(plan.IsEligible, plan.Reason);
        tree.Feature.Groups = IndependentCompositionGroupGuarantees.ExactAxisAlignedTransform;
        Assert.AreEqual(IndependentCompositionRoute.Shared, plan.SelectBackend(tree.Feature).Route, "2D capabilities never imply projection.");
        tree.Feature.Capabilities = ProjectionCapabilities;
        Assert.AreEqual(IndependentCompositionRoute.Shared, plan.SelectBackend(tree.Feature).Route, "Angle curves alone are not an exact projection.");
        tree.Feature.Groups = IndependentCompositionGroupGuarantees.ExactProjection;
        Assert.AreEqual(IndependentCompositionRoute.Independent, plan.SelectBackend(tree.Feature).Route);
        var twoDimensionalProperties = IndependentCompositionProperties.All;
        Assert.IsFalse(twoDimensionalProperties.HasFlag(IndependentCompositionProperties.Projection),
            "Backends declaring the 2D set do not opt in to projection.");
    }

    [TestMethod]
    [DataRow("interactive")] [DataRow("angleZ")] [DataRow("center")] [DataRow("behind")] [DataRow("magnified")]
    [DataRow("axis")] [DataRow("missing")] [DataRow("group")] [DataRow("bound")]
    public void UnsupportedFlipsStaySharedWithAReason(string kind)
    {
        // Half-width 35: depth 30 puts the near edge behind the viewer by 80°; depth 60 magnifies it past 2x (w < .5) by 60°.
        using var tree = new Fixture(); var projection = Prepare(tree, kind == "behind" ? 30 : kind == "magnified" ? 60 : 400);
        var declarations = new[] { Flip(0, kind is "behind" ? 80 : kind is "magnified" ? 60 : 45, kind == "axis" ? Rotate3DTransform.AngleZProperty : null) };
        switch (kind)
        {
            case "interactive": tree.Target.IsHitTestVisible = true; break;
            case "angleZ": projection.AngleZ = 10; break;
            case "center": projection.CenterX = 5; break;
            case "missing": tree.Target.RenderTransformSource = null; break;
            case "group": tree.Target.RenderTransformSource = new TransformGroup { Children = { projection } }; break;
            case "bound":
                var source = new Rotate3DTransform();
                projection[!Rotate3DTransform.AngleYProperty] = source[!Rotate3DTransform.AngleYProperty];
                break;
        }
        var plan = DrawingProjectionOffloadPlan.Analyze(tree.Scene, tree.Target, declarations);
        Assert.IsFalse(plan.IsEligible, kind);
        Assert.AreEqual(0, plan.Requests.Count);
        StringAssert.Contains(plan.Reason, kind switch
        {
            "interactive" => "Interactive", "angleZ" or "center" => "ProjectionNotFixed", "behind" => "ProjectionBehindViewer",
            "magnified" => "ProjectionMagnification", "bound" => "LocalOrBinding", _ => "RenderTransformSource"
        });
    }

    [TestMethod]
    public void FlipPublishesAfterPresentationAndFallsBackToTheSharedClockAtTheSameAngle()
    {
        using var tree = new Fixture(); var projection = Prepare(tree); Grant(tree);
        projection.AngleY = 10; // XAML-style local base value under the animation.
        tree.Render();
        using var session = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { Flip(0, 60) });
        Assert.AreEqual(DrawingDecorationState.AwaitingPresentation, session.State, session.Reason);
        var layer = tree.Feature.Layers.Single(); Assert.AreEqual(0, layer.GroupStarts);
        tree.Render();
        Assert.AreEqual(DrawingDecorationState.Native, session.State, session.Reason);
        Assert.AreEqual(1, layer.GroupStarts);
        var requests = layer.Group!.Animations;
        Assert.AreEqual(60, requests.Single(item => item.Property == CompositionVisual.RotationAngleYProperty).To);
        Assert.AreEqual(10, layer.Group.Baselines.Single(item => item.Property == CompositionVisual.RotationAngleYProperty).Value);
        Assert.AreEqual(10, projection.AngleY, "The model is not animated while the compositor plays the flip.");
        tree.Now = TimeSpan.FromSeconds(.5);
        session.Invalidate("test handoff");
        Assert.AreEqual(DrawingDecorationState.Shared, session.State, session.Reason);
        Assert.IsFalse(layer.IsDisposed, "The held pixels stay until the shared frame shows the flip.");
        Assert.AreEqual(30, projection.AngleY, 1e-6, "Shared playback resumes at the native phase.");
        tree.Render(); tree.Render(); Assert.IsTrue(layer.IsDisposed, "The shared frame releases the native layer.");
        session.Dispose();
        Assert.AreEqual(10, projection.AngleY, "Disposal restores the local base angle.");
    }

    [TestMethod]
    public void InteractiveFlipFollowsThePresentedProjectionForInputAndRestoresTheModelAfterwards()
    {
        using var tree = new Fixture(); var projection = Prepare(tree); Grant(tree);
        tree.Target.IsHitTestVisible = true; // An interactive card: input must follow the presented plane.
        Assert.IsFalse(DrawingProjectionOffloadPlan.Analyze(tree.Scene, tree.Target, new[] { Flip(0, 40) }).IsEligible,
            "Without presented homographies an interactive flip stays shared.");
        tree.Feature.MutableContent = true; tree.Feature.PresentedInput = true; tree.Feature.PresentedProjection = true;
        var plan = DrawingProjectionOffloadPlan.Analyze(tree.Scene, tree.Target, new[] { Flip(0, 40) });
        Assert.IsTrue(plan.IsEligible, plan.Reason);
        tree.Render();
        using var session = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { Flip(0, 40) });
        tree.Render(); tree.Render();
        Assert.AreEqual(DrawingDecorationState.Native, session.State, session.Reason);
        var layer = (DrawingSubtreeSnapshotTests.MutableLayer)tree.Feature.Layers.Single();
        var local = plan.LocalBounds; var center = new Point(35 - local.X, 25 - local.Y);
        var presented = DrawingProjectiveTransform.FromAffine(DrawingTransform.Translation(layer.Bounds.X, layer.Bounds.Y))
            .Concat(IndependentCompositionProjection.Compute(0, 25, 400, center));
        layer.Presentation = new(2, tree.Surface.Info.Generation, presented, 1, IndependentCompositionSampleSource.SubmittedFrame);
        Assert.AreEqual(0, projection.AngleY, "The model angle is not animated while the compositor plays the flip.");
        var shown = DrawingPresentation.GetProjection(tree.Target);
        Assert.IsNotNull(shown, "Input and geometry use the presented projection even though the model angle is flat.");
        foreach (var p in new[] { new Point(0, 0), new Point(70, 0), new Point(0, 50), new Point(70, 50), new Point(20, 30) })
        {
            Assert.IsTrue(shown.Value.TryTransformPoint(p, out var actual));
            Assert.IsTrue(presented.TryTransformPoint(new Point(p.X - local.X, p.Y - local.Y), out var surface));
            Assert.AreEqual(surface.X - 30, actual.X, 1e-6); Assert.AreEqual(surface.Y - 30, actual.Y, 1e-6);
        }
        session.Dispose();
        Assert.IsNull(DrawingPresentation.GetProjection(tree.Target), "After playback the flat model has no projection again.");
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void StyleRuleFlipsALocallyDeclaredTransformSharedOrOnTheCompositor(bool independent)
    {
        using var tree = new Fixture(); var projection = Prepare(tree); projection.AngleX = 10; // As XAML declares it: local values.
        if (independent) { Grant(tree); DrawingComposition.SetAnimationMode(tree.Target, DrawingAnimationMode.Auto); }
        tree.Target.StyleId = "card";
        var flip = DrawingStyleAnimation.ForProjection(Rotate3DTransform.AngleXProperty,
            new(new[] { new DrawingKeyframe<double>(0, 0), new DrawingKeyframe<double>(1, 60) }, TimeSpan.FromSeconds(1)));
        var sheet = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForId("card"), [], animations: [flip])]);
        using var style = sheet.Attach(tree.Target);
        tree.Render(); tree.Now = TimeSpan.FromSeconds(.5); tree.Render(); tree.Render();
        if (!independent)
        {
            Assert.AreEqual(0, projection.AngleX, "The style animation overrides the local base value.");
            tree.Scene.Animations.Tick(TimeSpan.FromSeconds(.5));
            Assert.AreEqual(30, projection.AngleX, 1e-6, "The style animation runs over the local base value on the scene clock.");
            return;
        }
        var layer = tree.Feature.Layers.Single();
        Assert.AreEqual(1, layer.GroupStarts, "The style flip was published to the compositor.");
        Assert.AreEqual(60, layer.Group!.Animations.Single(item => item.Property == CompositionVisual.RotationAngleXProperty).To);
        Assert.AreEqual(10, projection.AngleX, "While published, the model keeps its base angle.");
    }

    [TestMethod]
    public void SharedProjectionKeyframesFollowTheTransformAndEndWhenItIsReplaced()
    {
        using var tree = new Fixture(); var projection = Prepare(tree); projection.AngleX = 5; tree.Render();
        var handle = tree.Scene.Animations.StartProjectionKeyframes(tree.Target, Rotate3DTransform.AngleXProperty,
            new(new[] { new DrawingKeyframe<double>(0, 0), new DrawingKeyframe<double>(1, 80) }, TimeSpan.FromSeconds(1)));
        Assert.AreEqual(0, projection.AngleX, "The animation overrides the local base value.");
        handle.Seek(TimeSpan.FromSeconds(.25)); Assert.AreEqual(20, projection.AngleX, 1e-9);
        tree.Target.RenderTransformSource = new Rotate3DTransform();
        tree.Now = TimeSpan.FromMilliseconds(16); tree.Render();
        Assert.IsTrue(handle.IsDisposed, "Replacing the RenderTransformSource ends the projection animation.");
        Assert.AreEqual(5, projection.AngleX, "The detached transform keeps its own base value.");
        Assert.ThrowsExactly<InvalidOperationException>(() => tree.Scene.Animations.StartProjectionKeyframes(new DrawingBorder(),
            Rotate3DTransform.AngleYProperty, new(new[] { new DrawingKeyframe<double>(0, 0), new DrawingKeyframe<double>(1, 1) }, TimeSpan.FromSeconds(1))));
    }

    [TestMethod]
    public void ProjectionCurvesNeedTheSynchronizedProjectionRoute()
    {
        var curve = new IndependentDoubleAnimation(CompositionVisual.RotationAngleYProperty, 0, 90, TimeSpan.FromSeconds(1));
        Assert.IsFalse(IndependentCompositionCapabilities.PlatformClock.Supports(curve));
        Assert.IsTrue(ProjectionCapabilities.Supports(curve));
        Assert.ThrowsExactly<ArgumentException>(() => new IndependentDoubleAnimation(CompositionVisual.PerspectiveDepthProperty, 100, 200, TimeSpan.FromSeconds(1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new IndependentCompositionBaseline(CompositionVisual.PerspectiveDepthProperty, -1));
    }
}
