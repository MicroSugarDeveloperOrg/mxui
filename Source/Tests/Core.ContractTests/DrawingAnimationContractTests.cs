using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingAnimationContractTests
{
    [TestMethod]
    public void TimelineEvaluatesDelayEasingRepeatAndReverseDeterministically()
    {
        var timeline = new DrawingDoubleTimeline(0, 10, TimeSpan.FromMilliseconds(100),
            TimeSpan.FromMilliseconds(20), repeatCount: 2, autoReverse: true,
            easing: DrawingEasing.EaseIn);
        Assert.AreEqual(0d, timeline.Evaluate(TimeSpan.Zero));
        Assert.AreEqual(0d, timeline.Evaluate(TimeSpan.FromMilliseconds(20)));
        Assert.AreEqual(2.5d, timeline.Evaluate(TimeSpan.FromMilliseconds(70)), 1e-12);
        Assert.AreEqual(10d, timeline.Evaluate(TimeSpan.FromMilliseconds(120)));
        Assert.AreEqual(2.5d, timeline.Evaluate(TimeSpan.FromMilliseconds(170)), 1e-12);
        Assert.AreEqual(0d, timeline.Evaluate(TimeSpan.FromMilliseconds(420)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            new DrawingDoubleTimeline(0, 1, TimeSpan.Zero));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            new DrawingDoubleTimeline(double.NaN, 1, TimeSpan.FromSeconds(1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            new DrawingDoubleTimeline(double.MaxValue, -double.MaxValue, TimeSpan.FromSeconds(1)));
    }

    [TestMethod]
    public void SceneClockHoldsCompletedValueAndCancellationRestoresNextPriority()
    {
        using var scene = new DrawingScene();
        using var element = new DrawingPanel();
        scene.Children.Add(element);
        using var animation = scene.Animations.TransitionTo(element,
            DrawingElement.OpacityProperty, 0.2, TimeSpan.FromMilliseconds(100));
        Assert.AreEqual(ValueSource.Animation, element.GetValueSource(DrawingElement.OpacityProperty));
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(0.6d, element.Opacity, 1e-12);
        Assert.IsTrue(scene.Animations.HasActiveAnimations);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(0.2d, element.Opacity, 1e-12);
        Assert.IsTrue(animation.IsCompleted);
        Assert.IsFalse(scene.Animations.HasActiveAnimations);
        animation.Dispose();
        Assert.AreEqual(1d, element.Opacity);
        Assert.AreEqual(ValueSource.Default, element.GetValueSource(DrawingElement.OpacityProperty));
    }

    [TestMethod]
    public void SceneClockCancelsDetachedTargetsAndNeverOverridesLocalValue()
    {
        using var scene = new DrawingScene();
        using var element = new DrawingPanel();
        scene.Children.Add(element);
        element.Opacity = 0.7;
        Assert.ThrowsExactly<InvalidOperationException>(() => scene.Animations.TransitionTo(element,
            DrawingElement.OpacityProperty, 0.2, TimeSpan.FromSeconds(1)));
        element.ClearValue(DrawingElement.OpacityProperty);
        var handle = scene.Animations.Start(element, DrawingElement.OpacityProperty,
            new DrawingDoubleTimeline(1, 0, TimeSpan.FromSeconds(1)));
        scene.Children.Remove(element);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(100));
        Assert.IsTrue(handle.IsDisposed);
        Assert.AreEqual(1d, element.Opacity);
    }

    [TestMethod]
    public void WatchedTransitionRetargetsStyleChangesAndRevealsLatestValueOnDispose()
    {
        using var scene = new DrawingScene();
        using var element = new DrawingPanel();
        scene.Children.Add(element);
        var style = new object();
        using var watch = scene.Animations.WatchTransition(element,
            DrawingElement.OpacityProperty, TimeSpan.FromMilliseconds(100));
        element.SetValueFromProvider(DrawingElement.OpacityProperty, 0.2,
            BindableValuePriority.Style, style);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(0.6d, element.Opacity, 1e-12);
        element.SetValueFromProvider(DrawingElement.OpacityProperty, 0.8,
            BindableValuePriority.Style, style);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(0.7d, element.Opacity, 1e-12);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(0.8d, element.Opacity, 1e-12);
        var invalidations = 0;
        scene.Invalidated += (_, _) => invalidations++;
        element.SetValueFromProvider(DrawingElement.OpacityProperty, 0.4,
            BindableValuePriority.Style, style);
        Assert.IsTrue(invalidations > 0);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(0.6d, element.Opacity, 1e-12);
        watch.Dispose();
        Assert.AreEqual(0.4d, element.Opacity, 1e-12);
        element.ClearValueFromProvider(DrawingElement.OpacityProperty, style);
        Assert.AreEqual(1d, element.Opacity);
    }

    [TestMethod]
    public void TransformTimelineRejectsSingularPathAndAnimatesSafeTranslation()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingTransformTimeline(
            DrawingTransform.Identity, DrawingTransform.Rotation(Math.PI), TimeSpan.FromSeconds(1)));
        var timeline = new DrawingTransformTimeline(DrawingTransform.Identity,
            DrawingTransform.Translation(20, 10), TimeSpan.FromMilliseconds(100));
        using var scene = new DrawingScene();
        using var element = new DrawingPanel();
        scene.Children.Add(element);
        using var handle = scene.Animations.StartTransform(element,
            DrawingElement.RenderTransformProperty, timeline);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(10d, element.RenderTransform.OffsetX, 1e-12);
        Assert.AreEqual(5d, element.RenderTransform.OffsetY, 1e-12);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.IsTrue(handle.IsCompleted);
        handle.Dispose();
        Assert.IsTrue(element.RenderTransform.IsIdentity);
    }

    [TestMethod]
    public void ColorTimelineUsesDeterministicChannelInterpolationAndRestoresStyle()
    {
        var from = Color.FromArgb(0, 0, 0, 0);
        var to = Color.FromArgb(255, 255, 127, 1);
        var timeline = new DrawingColorTimeline(from, to, TimeSpan.FromMilliseconds(100));
        using var scene = new DrawingScene();
        using var button = new DrawingButton();
        scene.Children.Add(button);
        var style = new object();
        button.SetValueFromProvider(DrawingButton.ForegroundProperty, to,
            BindableValuePriority.Style, style);
        using var handle = scene.Animations.StartColor(button, DrawingButton.ForegroundProperty, timeline);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(Color.FromArgb(128, 128, 64, 1), button.Foreground);
        handle.Dispose();
        Assert.AreEqual(to, button.Foreground);
        button.ClearValueFromProvider(DrawingButton.ForegroundProperty, style);
    }

    [TestMethod]
    public void WatchedTransformRetargetsPresentedValueAndFallsBackForSingularPath()
    {
        using var scene = new DrawingScene();
        using var element = new DrawingPanel();
        scene.Children.Add(element);
        var style = new object();
        using var watch = scene.Animations.WatchTransformTransition(element,
            DrawingElement.RenderTransformProperty, TimeSpan.FromMilliseconds(100));
        element.SetValueFromProvider(DrawingElement.RenderTransformProperty,
            DrawingTransform.Translation(20, 0), BindableValuePriority.Style, style);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(10d, element.RenderTransform.OffsetX, 1e-12);
        element.SetValueFromProvider(DrawingElement.RenderTransformProperty,
            DrawingTransform.Translation(30, 0), BindableValuePriority.Style, style);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(20d, element.RenderTransform.OffsetX, 1e-12);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(30d, element.RenderTransform.OffsetX, 1e-12);

        // Opposite determinant signs cannot be connected by an invertible linear path.
        element.SetValueFromProvider(DrawingElement.RenderTransformProperty,
            DrawingTransform.Scaling(-1, 1), BindableValuePriority.Style, style);
        scene.Animations.Tick(TimeSpan.Zero);
        Assert.AreEqual(-1d, element.RenderTransform.M11);
        Assert.AreEqual(ValueSource.Style, element.GetValueSource(DrawingElement.RenderTransformProperty));
        watch.Dispose();
        element.ClearValueFromProvider(DrawingElement.RenderTransformProperty, style);
        Assert.IsTrue(element.RenderTransform.IsIdentity);
    }

    [TestMethod]
    public void WatchedNullableColorAnimatesOnlyNonNullEndpointsAndRevealsLatestStyle()
    {
        using var scene = new DrawingScene();
        using var button = new DrawingButton();
        scene.Children.Add(button);
        var style = new object();
        var red = Color.FromArgb(255, 255, 0, 0);
        var blue = Color.FromArgb(255, 0, 0, 255);
        button.SetValueFromProvider(DrawingButton.ForegroundProperty, red,
            BindableValuePriority.Style, style);
        using var watch = scene.Animations.WatchColorTransition(button,
            DrawingButton.ForegroundProperty, TimeSpan.FromMilliseconds(100));
        button.SetValueFromProvider(DrawingButton.ForegroundProperty, blue,
            BindableValuePriority.Style, style);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(Color.FromArgb(255, 128, 0, 128), button.Foreground);
        button.SetValueFromProvider(DrawingButton.ForegroundProperty, red,
            BindableValuePriority.Style, style);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(Color.FromArgb(255, 192, 0, 64), button.Foreground);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(red, button.Foreground);
        button.SetValueFromProvider(DrawingButton.ForegroundProperty, (Color?)null,
            BindableValuePriority.Style, style);
        scene.Animations.Tick(TimeSpan.Zero);
        Assert.IsNull(button.Foreground);
        button.SetValueFromProvider(DrawingButton.ForegroundProperty, blue,
            BindableValuePriority.Style, style);
        scene.Animations.Tick(TimeSpan.Zero);
        Assert.AreEqual(blue, button.Foreground);
        watch.Dispose();
        Assert.AreEqual(blue, button.Foreground);
        button.ClearValueFromProvider(DrawingButton.ForegroundProperty, style);
        Assert.IsNull(button.Foreground);
    }

    [TestMethod]
    public void WatchedValueTransitionsRespectLocalValuesAndDetachCleanup()
    {
        using var scene = new DrawingScene();
        using var button = new DrawingButton();
        scene.Children.Add(button);
        var style = new object();
        using IDrawingTransitionWatch transformWatch = scene.Animations.WatchTransformTransition(button,
            DrawingElement.RenderTransformProperty, TimeSpan.FromMilliseconds(100));
        using IDrawingTransitionWatch colorWatch = scene.Animations.WatchColorTransition(button,
            DrawingButton.ForegroundProperty, TimeSpan.FromMilliseconds(100));
        Assert.AreSame(button, transformWatch.Target);
        Assert.AreSame(DrawingElement.RenderTransformProperty, transformWatch.Property);
        Assert.AreSame(DrawingButton.ForegroundProperty, colorWatch.Property);
        Assert.IsFalse(transformWatch.IsDisposed);
        Assert.ThrowsExactly<InvalidOperationException>(() => scene.Animations.WatchColorTransition(button,
            DrawingButton.ForegroundProperty, TimeSpan.FromMilliseconds(100)));
        button.SetValueFromProvider(DrawingElement.RenderTransformProperty,
            DrawingTransform.Translation(20, 0), BindableValuePriority.Style, style);
        button.SetValueFromProvider(DrawingButton.ForegroundProperty, Color.FromArgb(255, 20, 40, 60),
            BindableValuePriority.Style, style);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(25));
        button.RenderTransform = DrawingTransform.Translation(5, 0);
        button.Foreground = Color.FromArgb(255, 1, 2, 3);
        scene.Animations.Tick(TimeSpan.Zero);
        Assert.AreEqual(5d, button.RenderTransform.OffsetX);
        Assert.AreEqual(Color.FromArgb(255, 1, 2, 3), button.Foreground);
        Assert.IsFalse(scene.Animations.HasActiveAnimations);
        button.ClearValue(DrawingElement.RenderTransformProperty);
        button.ClearValue(DrawingButton.ForegroundProperty);
        scene.Children.Remove(button);
        scene.Animations.Tick(TimeSpan.Zero);
        Assert.IsTrue(transformWatch.IsDisposed);
        Assert.IsTrue(colorWatch.IsDisposed);
        Assert.IsFalse(scene.Animations.HasActiveAnimations);
        Assert.AreEqual(20d, button.RenderTransform.OffsetX);
        Assert.AreEqual(Color.FromArgb(255, 20, 40, 60), button.Foreground);
    }

    [TestMethod]
    public void KeyframesAreImmutableOrderedAndUseTheSceneClock()
    {
        var source = new[]
        {
            new DrawingKeyframe<double>(0, 0),
            new DrawingKeyframe<double>(0.5, 10),
            new DrawingKeyframe<double>(1, 0)
        };
        var timeline = new DrawingDoubleKeyframeTimeline(source, TimeSpan.FromMilliseconds(100),
            repeatCount: 2);
        source[1] = new DrawingKeyframe<double>(0.5, 100);
        Assert.AreEqual(10d, timeline.Evaluate(TimeSpan.FromMilliseconds(50)));
        Assert.AreEqual(5d, timeline.Evaluate(TimeSpan.FromMilliseconds(75)));
        Assert.AreEqual(10d, timeline.Evaluate(TimeSpan.FromMilliseconds(150)));
        Assert.AreEqual(0d, timeline.Evaluate(TimeSpan.FromMilliseconds(200)));
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingDoubleKeyframeTimeline(
            new[] { new DrawingKeyframe<double>(0.2, 0), new DrawingKeyframe<double>(1, 1) },
            TimeSpan.FromMilliseconds(100)));
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingDoubleKeyframeTimeline(
            new[] { new DrawingKeyframe<double>(0, 0), new DrawingKeyframe<double>(0, 1),
                new DrawingKeyframe<double>(1, 2) }, TimeSpan.FromMilliseconds(100)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            new DrawingKeyframe<double>(double.NaN, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingTransformKeyframeTimeline(
            new[] { new DrawingKeyframe<DrawingTransform>(0, DrawingTransform.Identity),
                new DrawingKeyframe<DrawingTransform>(1, DrawingTransform.Scaling(-1, 1)) },
            TimeSpan.FromMilliseconds(100)));

        using var scene = new DrawingScene();
        using var button = new DrawingButton();
        scene.Children.Add(button);
        using var doubleHandle = scene.Animations.StartKeyframes(button,
            DrawingElement.WidthProperty, timeline);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(10d, button.Width);
        doubleHandle.Dispose();
        using var transformHandle = scene.Animations.StartKeyframes(button,
            DrawingElement.RenderTransformProperty, new DrawingTransformKeyframeTimeline(
                new[] { new DrawingKeyframe<DrawingTransform>(0, DrawingTransform.Identity),
                    new DrawingKeyframe<DrawingTransform>(1, DrawingTransform.Translation(20, 0)) },
                TimeSpan.FromMilliseconds(100)));
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(10d, button.RenderTransform.OffsetX);
        transformHandle.Dispose();
        using var colorHandle = scene.Animations.StartKeyframes(button,
            DrawingButton.ForegroundProperty, new DrawingColorKeyframeTimeline(
                new[] { new DrawingKeyframe<Color>(0, Color.FromArgb(255, 0, 0, 0)),
                    new DrawingKeyframe<Color>(1, Color.FromArgb(255, 255, 0, 0)) },
                TimeSpan.FromMilliseconds(100)));
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(Color.FromArgb(255, 128, 0, 0), button.Foreground);
    }

    [TestMethod]
    public void StyleKeyframeAnimationFollowsSelectorAndRestoresTheNextValue()
    {
        using var scene = new DrawingScene();
        using var button = new DrawingButton();
        scene.Children.Add(button);
        var timeline = new DrawingDoubleKeyframeTimeline(new[]
        {
            new DrawingKeyframe<double>(0, 1),
            new DrawingKeyframe<double>(1, 0.2)
        }, TimeSpan.FromMilliseconds(100));
        var rule = new DrawingStyleRule(DrawingStyleSelector.ForClass("active"),
            Array.Empty<DrawingStyleSetter>(), animations: new[]
            { DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty, timeline) });
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingStyleRule(DrawingStyleSelector.Any,
            Array.Empty<DrawingStyleSetter>(), animations: new[]
            { rule.Animations[0], rule.Animations[0] }));
        using var sheet = new DrawingStyleSheet(new[] { rule }).Attach(button);
        Assert.AreEqual(1d, button.Opacity);
        button.StyleClasses.Add("active");
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(0.6d, button.Opacity, 1e-12);
        button.StyleClasses.Remove("active");
        Assert.AreEqual(1d, button.Opacity);
        Assert.IsFalse(scene.Animations.HasActiveAnimations);
    }

    [TestMethod]
    public void StyleKeyframesChooseHighestPriorityAndRespectLocalOverrides()
    {
        using var scene = new DrawingScene();
        using var button = new DrawingButton();
        button.StyleClasses.Add("active");
        var lower = DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty,
            new DrawingDoubleKeyframeTimeline(new[]
            { new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, 0.8) },
                TimeSpan.FromMilliseconds(100)));
        var higher = DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty,
            new DrawingDoubleKeyframeTimeline(new[]
            { new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, 0) },
                TimeSpan.FromMilliseconds(100)));
        var sheet = new DrawingStyleSheet(new[]
        {
            new DrawingStyleRule(DrawingStyleSelector.ForClass("active"),
                Array.Empty<DrawingStyleSetter>(), BindableValuePriority.StyleTrigger,
                animations: new[] { higher }),
            new DrawingStyleRule(DrawingStyleSelector.Any, Array.Empty<DrawingStyleSetter>(),
                animations: new[] { lower })
        });
        using var lease = sheet.Attach(button);
        Assert.IsFalse(scene.Animations.HasActiveAnimations);
        scene.Children.Add(button);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(0.5d, button.Opacity, 1e-12);
        button.Opacity = 0.3;
        scene.Animations.Tick(TimeSpan.Zero);
        Assert.AreEqual(0.3d, button.Opacity);
        Assert.IsFalse(scene.Animations.HasActiveAnimations);
        button.ClearValue(DrawingElement.OpacityProperty);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(0.5d, button.Opacity, 1e-12);
        button.StyleClasses.Remove("active");
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(0.9d, button.Opacity, 1e-12);
    }

}
