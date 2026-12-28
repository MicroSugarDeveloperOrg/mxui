using System.Xml.Linq;
using MicroSugar.Mxui.Animations;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class Shared2DAnimationContractTests
{
    private static TimeSpan Ms(double value) => TimeSpan.FromMilliseconds(value);
    [TestMethod]
    public void PlaybackPausesSeeksScalesCompletesAndCancels()
    {
        using var scene = new DrawingScene(); using var target = new DrawingPanel(); scene.Children.Add(target);
        var handle = scene.Animations.Start(target, DrawingElement.OpacityProperty, new(0, 1, Ms(100)));
        scene.Animations.Tick(Ms(10)); handle.Pause();
        scene.Animations.Tick(Ms(50)); Assert.AreEqual(.1, target.Opacity, 1e-10);
        Assert.IsFalse(scene.Animations.HasActiveAnimations);
        handle.Seek(Ms(50)); Assert.AreEqual(.5, target.Opacity, 1e-10);
        handle.SpeedRatio = 2; handle.Resume();
        var callbacks = 0; handle.Completed += (_, _) => callbacks++;
        scene.Animations.Tick(Ms(25));
        Assert.IsTrue(handle.IsCompleted); Assert.IsTrue(handle.Completion.IsCompletedSuccessfully);
        Assert.AreEqual(1, callbacks); Assert.IsFalse(scene.Animations.HasActiveAnimations);
        Assert.ThrowsExactly<InvalidOperationException>(() => handle.Seek(TimeSpan.Zero));
        handle.Dispose(); Assert.AreEqual(ValueSource.Default, target.GetValueSource(DrawingElement.OpacityProperty));
    }
    [TestMethod]
    public void InfiniteTimelineAndGroupSharePlaybackWithoutCreatingTasksEachFrame()
    {
        using var scene = new DrawingScene(); using var a = new DrawingPanel(); using var b = new DrawingPanel(); scene.Children.Add(a); scene.Children.Add(b);
        var timeline = new DrawingDoubleTimeline(0, 1, Ms(100), repeatCount: 0, autoReverse: true);
        Assert.IsTrue(timeline.IsInfinite); Assert.AreEqual(.5, timeline.Evaluate(Ms(1050)), 1e-10);
        using var group = new AnimationGroup(scene.Animations.Start(a, DrawingElement.OpacityProperty, timeline), scene.Animations.Start(b, DrawingElement.OpacityProperty, timeline));
        group.Seek(Ms(50)); Assert.AreEqual(a.Opacity, b.Opacity);
        group.Pause(); Assert.IsFalse(scene.Animations.HasActiveAnimations);
        group.Resume(); group.SpeedRatio = 2; scene.Animations.Tick(Ms(25)); Assert.AreEqual(1d, a.Opacity);
        Assert.IsFalse(group.Completion.IsCompleted); group.Dispose(); Assert.ThrowsExactly<TaskCanceledException>(() => group.Completion.GetAwaiter().GetResult());
    }
    [TestMethod]
    public void CompletionObserversSeeAllPropertiesAtSameTimestampAndCanDisposeScene()
    {
        using var scene = new DrawingScene(); using var a = new DrawingPanel(); using var b = new DrawingPanel(); scene.Children.Add(a); scene.Children.Add(b);
        var first = scene.Animations.Start(a, DrawingElement.OpacityProperty, new(0, .5, Ms(100)));
        var second = scene.Animations.Start(b, DrawingElement.OpacityProperty, new(0, .8, Ms(100)));
        first.Completed += (_, _) => { Assert.AreEqual(.8, b.Opacity); scene.Dispose(); };
        scene.Animations.Tick(Ms(100)); Assert.IsTrue(second.IsDisposed);
    }
    [TestMethod]
    public void KeyframeSegmentEasingTypedValuesAndAngleRotationStayValid()
    {
        var timeline = new DrawingDoubleKeyframeTimeline(new[] { new DrawingKeyframe<double>(0, 0), new DrawingKeyframe<double>(1, 1, new QuadraticEasing(QuadraticEasingMode.EaseIn)) }, Ms(100));
        Assert.AreEqual(.25, timeline.Evaluate(Ms(50)), 1e-10);
        var bezier = new CubicBezierEasing(.42, 0, .58, 1); Assert.AreEqual(.5, bezier.Ease(.5), 1e-6);
        Assert.AreEqual(1d, new SpringEasing().Ease(1)); Assert.AreEqual(.25, new StepsEasing(4).Ease(.49));
        using var scene = new DrawingScene(); using var target = new DrawingPanel(); scene.Children.Add(target);
        using var padding = scene.Animations.StartKeyframes(target, DrawingElement.MarginProperty,
            new DrawingKeyframeTimeline<Thickness>(new[] { new DrawingKeyframe<Thickness>(0, Thickness.Zero), new DrawingKeyframe<Thickness>(1, new Thickness(20)) }, Ms(100), DrawingInterpolators.Thickness));
        scene.Animations.Tick(Ms(50)); Assert.AreEqual(new Thickness(10), target.Margin);
        using var rotation = scene.Animations.StartRotation(target, new DrawingRotationTimeline(0, Math.PI * 2, Ms(100)));
        scene.Animations.Tick(Ms(50)); Assert.AreEqual(-1d, target.RenderTransform.M11, 1e-10); target.RenderTransform.Inverse();
    }
    [TestMethod]
    public void FillModeWithdrawsProviderWithoutRestartingCompletedHandle()
    {
        using var scene = new DrawingScene(); using var target = new DrawingPanel(); scene.Children.Add(target);
        using var handle = scene.Animations.StartKeyframes(target, DrawingElement.OpacityProperty,
            new DrawingDoubleKeyframeTimeline(new[] { new DrawingKeyframe<double>(0, .2), new DrawingKeyframe<double>(1, .4) }, Ms(100), delay: Ms(20)));
        handle.FillMode = DrawingAnimationFillMode.None;
        Assert.AreEqual(1d, target.Opacity); scene.Animations.Tick(Ms(70)); Assert.AreEqual(.3, target.Opacity, 1e-10);
        scene.Animations.Tick(Ms(50)); Assert.IsTrue(handle.IsCompleted); Assert.IsFalse(handle.IsDisposed); Assert.AreEqual(1d, target.Opacity);
    }
    [TestMethod]
    [DataRow(DrawingAnimationFillMode.None)]
    [DataRow(DrawingAnimationFillMode.Forward)]
    [DataRow(DrawingAnimationFillMode.Backward)]
    [DataRow(DrawingAnimationFillMode.Both)]
    public void ScalarPlaybackSupportsAllFillModes(DrawingAnimationFillMode mode)
    {
        using var scene = new DrawingScene(); using var target = new DrawingPanel(); scene.Children.Add(target);
        using var handle = scene.Animations.Start(target, DrawingElement.OpacityProperty,
            new(.2, .4, Ms(100), delay: Ms(20)));
        handle.FillMode = mode; handle.Pause(); handle.Seek(Ms(10));
        Assert.AreEqual((mode & DrawingAnimationFillMode.Backward) != 0 ? .2 : 1, target.Opacity, 1e-10);
        handle.Seek(Ms(70)); Assert.AreEqual(.3, target.Opacity, 1e-10);
        handle.Seek(Ms(120)); Assert.IsTrue(handle.IsCompleted); Assert.IsFalse(handle.IsCanceled);
        Assert.AreEqual((mode & DrawingAnimationFillMode.Forward) != 0 ? .4 : 1, target.Opacity, 1e-10);
    }
    [TestMethod]
    public void RenderOriginAndLiveTransformGroupAffectUnifiedCoordinateMapping()
    {
        using var panel = new DrawingPanel { Width = 100, Height = 40, RenderTransformOrigin = RelativePoint.Center };
        var rotation = new RotateTransform { Angle = 180 }; var group = new TransformGroup(); group.Children.Add(rotation); panel.RenderTransformSource = group;
        panel.Measure(100, 40); panel.Arrange(new Rect(0, 0, 100, 40));
        var corner = DrawingPresentation.GetTransform(panel).TransformPoint(new Point(0, 0)); Assert.AreEqual(100, corner.X, 1e-10); Assert.AreEqual(40, corner.Y, 1e-10);
        var invalidations = 0; panel.Invalidated += (_, _) => invalidations++;
        rotation.Angle = 90; Assert.IsTrue(invalidations > 0);
        Assert.ThrowsExactly<InvalidOperationException>(() => group.Children.Add(group));
        var nested = new TransformGroup(); group.Children.Add(nested);
        Assert.ThrowsExactly<InvalidOperationException>(() => nested.Children.Add(group));
        panel.Dispose(); var count = invalidations; rotation.Angle = 45; Assert.AreEqual(count, invalidations);
    }
    [TestMethod]
    public void LayoutTransformMeasuresRotatedBoundsWithoutOverwritingChildTransform()
    {
        using var child = new DrawingPanel { Width = 80, Height = 20, RenderTransform = DrawingTransform.Translation(3, 4) };
        using var wrapper = new DrawingLayoutTransformControl { Child = child, Transform = DrawingTransform.Rotation(Math.PI / 2) };
        wrapper.Measure(100, 100); Assert.AreEqual(20, wrapper.DesiredSize.Width, 1e-9); Assert.AreEqual(80, wrapper.DesiredSize.Height, 1e-9);
        wrapper.Arrange(new Rect(0, 0, 100, 100)); Assert.AreEqual(3d, child.RenderTransform.OffsetX); Assert.AreEqual(4d, child.RenderTransform.OffsetY);
    }
    [TestMethod]
    public void CompositionPlaybackAndPointGroupPreserveBothAxesAndRestoreBaselines()
    {
        using var compositor = new MxuiCompositor(); using var visual = compositor.CreateContainerVisual(); compositor.Root.Children.Add(visual);
        visual.OffsetX = 3; visual.OffsetY = 4;
        using var animation = compositor.CreatePointKeyFrameAnimation(); animation.Duration = Ms(100); animation.HoldFinalValue = true; animation.InsertKeyFrame(1, new Point(20, 40));
        using var group = visual.StartOffsetAnimation(animation); group.Pause(); Assert.IsFalse(compositor.HasActiveAnimations);
        group.Seek(Ms(50)); Assert.AreEqual(11.5, visual.OffsetX); Assert.AreEqual(22d, visual.OffsetY);
        group.SpeedRatio = 2; group.Resume(); compositor.Tick(Ms(25)); Assert.IsTrue(group.IsCompleted); group.Completion.GetAwaiter().GetResult();
        var frame = compositor.Commit(); Assert.AreEqual(2d, frame.Animations[0].SpeedRatio);
        group.Dispose(); Assert.AreEqual(3d, visual.OffsetX); Assert.AreEqual(4d, visual.OffsetY);
    }
    [TestMethod]
    public void CompositionInfiniteSegmentEasingAndExpressionInputSnapshotsAreDeterministic()
    {
        using var compositor = new MxuiCompositor(); using var a = compositor.CreateContainerVisual(); using var b = compositor.CreateContainerVisual();
        using var animation = compositor.CreateDoubleKeyFrameAnimation(); animation.Duration = Ms(100); animation.IterationCount = 0; animation.InsertKeyFrame(0, 0); animation.InsertKeyFrame(1, 100, new QuadraticEasing(QuadraticEasingMode.EaseIn));
        using var handle = a.StartAnimation(CompositionVisual.OffsetXProperty, animation); compositor.Tick(Ms(50)); Assert.AreEqual(25d, a.OffsetX); Assert.IsFalse(handle.IsCompleted);
        using var follow = b.StartAnimation(CompositionVisual.OffsetXProperty, new CompositionExpressionAnimation(c => c[0] + 5, new CompositionScalarReference(a, CompositionVisual.OffsetXProperty)));
        compositor.Tick(Ms(10)); Assert.AreEqual(a.OffsetX + 5, b.OffsetX, 1e-10);
        follow.Pause(); var value = b.OffsetX; compositor.Tick(Ms(10)); Assert.AreEqual(value, b.OffsetX);
        a.Dispose(); Assert.IsTrue(follow.IsCanceled); Assert.IsTrue(follow.Completion.IsCanceled);
    }
    [TestMethod]
    public void CssTransformFunctionsOriginsAndInfiniteEasingGenerateStaticValues()
    {
        var matrix = DrawingCssValueCompiler.ParseTransformComponents("translate(10px,20px) rotate(90deg) scale(2) skewX(0deg)");
        Assert.AreEqual(10d, matrix[4]); Assert.AreEqual(20d, matrix[5]); Assert.AreEqual(2d, matrix[1], 1e-9);
        StringAssert.Contains(DrawingCssValueCompiler.CompileRelativePoint("50%,50%"), "RelativeUnit.Relative");
        Assert.ThrowsExactly<DrawingCssValueCompiler.ValueException>(() => DrawingCssValueCompiler.ParseTransformComponents("scale(0)"));
        var code = DrawingAnimationDeclarationCompiler.CompileCss("opacity", "keyframes(1s, repeat=infinite, easing=cubic-bezier(0.42,0,0.58,1), 0%=1, 100%=0)", Properties);
        StringAssert.Contains(code, "CubicBezierEasing"); StringAssert.Contains(code, ", 0, false,");
    }
    private static readonly Dictionary<string, DrawingCssPropertySymbol> Properties = new()
    {
        ["opacity"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.OpacityProperty", DrawingCssValueKind.Opacity),
        ["width"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty", DrawingCssValueKind.Double)
    };
    [TestMethod]
    public void ShapeAnimationAndTransformObjectsAreStaticallyCompiled()
    {
        var code = DrawingXamlStyleCompiler.Compile("""
            <StyleSheet xmlns="urn:mxui:drawing-style"><Style Selector="DrawingPanel">
              <Style.Animations><Animation Duration="0:0:1" IterationCount="Forever" Easing="spring(3,6)" FillMode="Both">
                <KeyFrame Cue="0%"><Setter Property="opacity" Value="1" /><Setter Property="width" Value="20" /></KeyFrame>
                <KeyFrame Cue="100%" Easing="EaseIn"><Setter Property="opacity" Value="0.5" /><Setter Property="width" Value="40" /></KeyFrame>
              </Animation></Style.Animations>
            </Style></StyleSheet>
            """, "Generated", "Motion", new Dictionary<string, string> { ["DrawingPanel"] = "global::MicroSugar.Mxui.DrawControls.DrawingPanel" }, Properties);
        StringAssert.Contains(code, "SpringEasing"); StringAssert.Contains(code, "QuadraticEasing"); StringAssert.Contains(code, "DrawingAnimationFillMode.Both");
        Assert.AreEqual(2, code.Split("DrawingStyleAnimation.ForDouble(").Length - 1);
        var element = XElement.Parse("""
            <TransformGroup xmlns="using:MicroSugar.Mxui.Rendering"><RotateTransform Angle="45" /><TranslateTransform X="5" /></TransformGroup>
            """);
        StringAssert.Contains(DrawingXamlValueCompiler.Element(element, DrawingCssValueKind.TransformSource), "Children = {");
        StringAssert.Contains(DrawingXamlValueCompiler.Element(element, DrawingCssValueKind.Transform), ").Value");
    }

    [TestMethod]
    public void NamedCssKeyframesCompileShorthandLonghandsAndTypedGeometry()
    {
        var types = new Dictionary<string, string> { ["DrawingPanel"] = "global::MicroSugar.Mxui.DrawControls.DrawingPanel" };
        var properties = new Dictionary<string, DrawingCssPropertySymbol>(Properties)
        { ["margin"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.MarginProperty", DrawingCssValueKind.Thickness) };
        var code = DrawingCssCompiler.Compile("""
            @keyframes pulse { from { opacity:1; margin:0; animation-timing-function:ease-in; } to { opacity:0.5; margin:10; } }
            DrawingPanel:hover { animation: pulse 1s 20ms ease-in-out infinite alternate both; }
            """.Replace(":hover", ":pointerover"), "Generated", "NamedMotion", types, properties);
        StringAssert.Contains(code, "DrawingCssKeyframeTrack.Create"); StringAssert.Contains(code, "DrawingInterpolators.Thickness");
        StringAssert.Contains(code, "double.PositiveInfinity"); StringAssert.Contains(code, "CubicBezierEasing");
        var paused = DrawingCssCompiler.Compile("""
            @keyframes fade { 0% { opacity:0; } 100% { opacity:1; } }
            DrawingPanel { animation-name:fade; animation-duration:1s; animation-fill-mode:forwards; animation-play-state:paused; }
            """, "Generated", "PausedMotion", types, properties);
        StringAssert.Contains(paused, "paused: new bool[] { true }"); StringAssert.Contains(paused, "DrawingAnimationFillMode.Forward");
        StringAssert.Contains(DrawingCssCompiler.Compile("DrawingPanel { animation: missing 1s; }", "Generated", "Missing", types, properties), "DrawingCssAnimationName(\"missing\")");
    }

    [TestMethod]
    public void StandardIterationCountCountsLegsAndReverseReplaysTheOriginalCurve()
    {
        var once = new DrawingDoubleTimeline(0, 10, Ms(100), repeatCount: 1, autoReverse: true, iterationsPerLeg: true);
        Assert.AreEqual(Ms(100), once.TotalDuration); Assert.AreEqual(10d, once.Evaluate(Ms(100)));
        var twice = new DrawingDoubleTimeline(0, 10, Ms(100), repeatCount: 2, autoReverse: true, iterationsPerLeg: true);
        Assert.AreEqual(Ms(200), twice.TotalDuration); Assert.AreEqual(0d, twice.Evaluate(Ms(200)));
        var reverse = new DrawingDoubleTimeline(0, 10, Ms(100), easing: DrawingEasing.EaseIn, reverseDirection: true);
        Assert.AreEqual(10d, reverse.Evaluate(TimeSpan.Zero)); Assert.AreEqual(5.625, reverse.Evaluate(Ms(25))); Assert.AreEqual(0d, reverse.Evaluate(Ms(100)));
    }

    private sealed class CountingTransform : Transform
    {
        public int Reads { get; private set; }
        public override DrawingTransform Value { get { Reads++; return DrawingTransform.Translation(4, 5); } }
    }
    [TestCategory("Performance")]
    [TestMethod]
    public void CachedCoordinateWalksHaveNoPerElementAllocationAndRecomputeOnlyOnGeometryChange()
    {
        using var element = new DrawingPanel { Width = 100, Height = 20, RenderTransformOrigin = RelativePoint.Center };
        var source = new CountingTransform(); element.RenderTransformSource = source;
        element.Measure(100, 20); element.Arrange(new Rect(0, 0, 100, 20));
        DrawingPresentation.GetTransform(element); var reads = source.Reads;
        for (var i = 0; i < 100; i++) DrawingPresentation.GetTransform(element);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 10000; i++) DrawingPresentation.GetTransform(element);
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.AreEqual(reads, source.Reads); Assert.IsTrue(bytes < 1024, $"Cached coordinate walk allocated {bytes} bytes.");
        element.Width = 120; element.Measure(120, 20); element.Arrange(new Rect(0, 0, 120, 20));
        DrawingPresentation.GetTransform(element); Assert.AreEqual(reads + 1, source.Reads);
    }

    [TestMethod]
    public void OriginHitAndSemanticSnapshotUseTheSameCachedTransform()
    {
        using var scene = new DrawingScene(); using var button = new DrawingButton { Width = 100, Height = 20,
            RenderTransformOrigin = RelativePoint.Center, RenderTransform = DrawingTransform.Rotation(Math.PI / 2) };
        scene.Children.Add(button); scene.Arrange(new Rect(0, 0, 240, 160)); button.Arrange(new Rect(40, 40, 100, 20));
        Assert.AreSame(button, scene.HitTest(new Point(90, 10)));
        using var bridge = new DrawingSemanticBridge(() => { }); bridge.SetRoot(scene);
        var node = bridge.Snapshot().Single(n => n.Role == DrawingSemanticRole.Button);
        Assert.AreEqual(80d, node.Bounds.X, 1e-9); Assert.AreEqual(0d, node.Bounds.Y, 1e-9);
        Assert.AreEqual(20d, node.Bounds.Width, 1e-9); Assert.AreEqual(100d, node.Bounds.Height, 1e-9);
    }

    [TestMethod]
    public void PropertyCallbackCanDisposeClockDuringSamplingWithoutInvalidatingTraversal()
    {
        using var scene = new DrawingScene(); using var target = new DrawingPanel(); scene.Children.Add(target);
        var handle = scene.Animations.Start(target, DrawingElement.OpacityProperty, new(0, 1, Ms(100)));
        target.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(DrawingElement.Opacity)) scene.Dispose(); };
        scene.Animations.Tick(Ms(50)); Assert.IsTrue(handle.IsCanceled); Assert.IsTrue(handle.Completion.IsCanceled);
    }

    [TestMethod]
    public void CompositionSeekCompletionCanCloseTheOwningSession()
    {
        using var compositor = new MxuiCompositor();
        using var visual = compositor.CreateContainerVisual();
        using var animation = compositor.CreateDoubleKeyFrameAnimation();
        animation.Duration = Ms(100); animation.InsertKeyFrame(1, 10);
        using var handle = visual.StartAnimation(CompositionVisual.OffsetXProperty, animation);
        handle.Completed += (_, _) => compositor.Dispose();
        handle.Seek(Ms(100)); Assert.IsTrue(compositor.IsDisposed);
        Assert.IsTrue(handle.Completion.IsCompletedSuccessfully);
    }

    [TestMethod]
    public void StaticAnimationCompilerRejectsReadOnlyTargetsAndOversizedFrameLists()
    {
        var properties = new Dictionary<string, DrawingCssPropertySymbol>(Properties)
        { ["readonly"] = Properties["opacity"] with { IsReadOnly = true } };
        var frames = new[] { ("0%", "0"), ("100%", "1") };
        Assert.ThrowsExactly<FormatException>(() => DrawingAnimationDeclarationCompiler.Compile(
            "readonly", "1s", "0ms", "1", "false", "Linear", frames, properties));
        Assert.ThrowsExactly<FormatException>(() => DrawingAnimationDeclarationCompiler.Compile(
            "opacity", "1s", "0ms", "1", "false", "Linear", Enumerable.Repeat(("0%", "0"), 257).ToArray(), properties));
    }
}
