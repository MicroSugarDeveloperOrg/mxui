using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// Standard XAML animation markup (12.x reference syntax) compiled construct by construct. The expected status of
/// every row is asserted, so a newly supported construct or a regression changes this test and the compatibility
/// docs together.
/// </summary>
[TestClass]
public class XamlAnimationCompatibilityMatrixTests
{
    public TestContext TestContext { get; set; } = null!;

    private const string ThemeHead = """
        <ResourceDictionary xmlns="urn:mxui:drawing-resources" xmlns:d="using:MicroSugar.Mxui.DrawControls"
                            xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <ControlTheme x:Key="{x:Type d:DrawingButton}" TargetType="{x:Type d:DrawingButton}">
            <Style Selector="^:pointerover">
              <Style.Animations>
        """;
    private const string ThemeTail = """
              </Style.Animations>
            </Style>
          </ControlTheme>
        </ResourceDictionary>
        """;
    private const string PageHead = """<DrawingStack xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">""";
    private const string PageTail = "</DrawingStack>";

    private static string Fade(string attributes = "", string keyFrameAttributes = "") => $"""
        <Animation Duration="0:0:1" {attributes}>
          <KeyFrame Cue="0%" {keyFrameAttributes}><Setter Property="Opacity" Value="1" /></KeyFrame>
          <KeyFrame Cue="100%"><Setter Property="Opacity" Value="0.4" /></KeyFrame>
        </Animation>
        """;
    private static string Transition(string element) => $"""
        <DrawingButton Content="T"><DrawingButton.Transitions><Transitions>{element}</Transitions></DrawingButton.Transitions></DrawingButton>
        """;

    private static string PageTransition(string element) => $"""
        <DrawingTransitionContentControl><DrawingTransitionContentControl.PageTransition>{element}</DrawingTransitionContentControl.PageTransition></DrawingTransitionContentControl>
        """;

    private static readonly (string Area, string Construct, string Xaml, bool Supported)[] Matrix =
    [
        ("Animation", "Duration + KeyFrame Cue + Setter", ThemeHead + Fade() + ThemeTail, true),
        ("Animation", "Delay, IterationCount=Infinite", ThemeHead + Fade("""Delay="0:0:0.2" IterationCount="Infinite" """) + ThemeTail, true),
        ("Animation", "PlaybackDirection=Alternate / AlternateReverse", ThemeHead + Fade("""PlaybackDirection="AlternateReverse" IterationCount="2" """) + ThemeTail, true),
        ("Animation", "FillMode=Forward / Both", ThemeHead + Fade("""FillMode="Both" """) + ThemeTail, true),
        ("Animation", "Easing=CubicEaseOut (named easing)", ThemeHead + Fade("""Easing="CubicEaseOut" """) + ThemeTail, true),
        ("Animation", "Easing=\"0.25,0.1,0.25,1\" (spline text)", ThemeHead + Fade("""Easing="0.25,0.1,0.25,1" """) + ThemeTail, true),
        ("Animation", "SpeedRatio", ThemeHead + Fade("""SpeedRatio="2" """) + ThemeTail, true),
        ("Animation", "KeyFrame KeyTime", ThemeHead + Fade("", """KeyTime="0:0:0" """).Replace("Cue=\"0%\" ", "") + ThemeTail, true),
        ("Animation", "KeyFrame KeySpline", ThemeHead + Fade("", """KeySpline="0.1,0.5,0.9,0.5" """) + ThemeTail, true),
        ("Animation", "Several properties per KeyFrame", ThemeHead + """
            <Animation Duration="0:0:1"><KeyFrame Cue="0%"><Setter Property="Opacity" Value="1" /><Setter Property="Width" Value="40" /></KeyFrame>
            <KeyFrame Cue="100%"><Setter Property="Opacity" Value="0" /><Setter Property="Width" Value="80" /></KeyFrame></Animation>
            """ + ThemeTail, true),
        ("Animation", "RenderTransform keyframes (rotate/scale)", ThemeHead + """
            <Animation Duration="0:0:1"><KeyFrame Cue="0%"><Setter Property="RenderTransform" Value="rotate(0deg)" /></KeyFrame>
            <KeyFrame Cue="100%"><Setter Property="RenderTransform" Value="rotate(90deg) scale(1.1)" /></KeyFrame></Animation>
            """ + ThemeTail, true),
        ("Animation", "DelayBetweenIterations", ThemeHead + Fade("""DelayBetweenIterations="0:0:1" IterationCount="2" Easing="CubicEaseOut" """) + ThemeTail, true),
        ("Animation", "PlaybackBehavior (Auto, Always, OnlyIfVisible)", ThemeHead + Fade("""PlaybackBehavior="OnlyIfVisible" """) + ThemeTail, true),
        ("Animation", "PlaybackBehavior unknown value", ThemeHead + Fade("""PlaybackBehavior="Sometimes" """) + ThemeTail, false),
        ("Animation", "DelayBetweenIterations + Alternate (would hold twice)", ThemeHead + Fade("""DelayBetweenIterations="0:0:1" PlaybackDirection="Alternate" IterationCount="2" """) + ThemeTail, false),
        ("Animation", "<SplineEasing> element", ThemeHead + """
            <Animation Duration="0:0:1"><Animation.Easing><SplineEasing X1="0.1" Y1="0.5" X2="0.9" Y2="0.5" /></Animation.Easing>
            <KeyFrame Cue="0%"><Setter Property="Opacity" Value="1" /></KeyFrame><KeyFrame Cue="100%"><Setter Property="Opacity" Value="0" /></KeyFrame></Animation>
            """ + ThemeTail, true),
        ("Transitions", "DoubleTransition (Duration, Delay, Easing)", PageHead + Transition("""<DoubleTransition Property="Opacity" Duration="0:0:0.2" Delay="0:0:0.05" Easing="SineEaseOut" />""") + PageTail, true),
        ("Transitions", "BrushTransition", PageHead + Transition("""<BrushTransition Property="Background" Duration="0:0:0.2" />""") + PageTail, true),
        ("Transitions", "ThicknessTransition", PageHead + Transition("""<ThicknessTransition Property="Margin" Duration="0:0:0.2" />""") + PageTail, true),
        ("Transitions", "CornerRadiusTransition", PageHead + Transition("""<CornerRadiusTransition Property="CornerRadius" Duration="0:0:0.2" />""") + PageTail, true),
        ("Transitions", "TransformOperationsTransition", PageHead + Transition("""<TransformOperationsTransition Property="RenderTransform" Duration="0:0:0.2" />""") + PageTail, true),
        ("Transitions", "BoxShadowsTransition", PageHead + """<DrawingBorder><DrawingBorder.Transitions><Transitions><BoxShadowsTransition Property="BoxShadow" Duration="0:0:0.2" /></Transitions></DrawingBorder.Transitions></DrawingBorder>""" + PageTail, true),
        ("Transitions", "VectorTransition (on a Point property)", PageHead + """<DrawingBadge Count="1"><DrawingBadge.Transitions><Transitions><VectorTransition Property="Offset" Duration="0:0:0.2" /></Transitions></DrawingBadge.Transitions></DrawingBadge>""" + PageTail, true),
        ("Transitions", "FloatTransition (on a double property)", PageHead + Transition("""<FloatTransition Property="Opacity" Duration="0:0:0.2" />""") + PageTail, true),
        ("Transitions", "EffectTransition", PageHead + Transition("""<EffectTransition Property="Opacity" Duration="0:0:0.2" />""") + PageTail, false),
        ("Page transitions", "Fade + TransitionDuration (Mxui spelling of CrossFade)", PageHead + """<DrawingTransitionContentControl PageTransition="Fade" TransitionDuration="0:0:0.3" />""" + PageTail, true),
        ("Page transitions", "<CrossFade Duration> object", PageHead + PageTransition("""<CrossFade Duration="0:0:0.3" />""") + PageTail, true),
        ("Page transitions", "<PageSlide Orientation=Vertical> object", PageHead + PageTransition("""<PageSlide Duration="0:0:0.3" Orientation="Vertical" />""") + PageTail, true),
        ("Page transitions", "<CrossFade FadeInEasing> (easing per side)", PageHead + PageTransition("""<CrossFade Duration="0:0:0.3" FadeInEasing="CubicEaseOut" />""") + PageTail, false),
        ("Page transitions", "<CompositePageTransition>", PageHead + PageTransition("""<CompositePageTransition />""") + PageTail, false),
    ];

    [TestMethod]
    public void PageTransitionObjectsLowerToPageTransitionProperties()
    {
        var slide = TemplatePartAliasContractTests.Compile(PageHead + PageTransition("""<PageSlide Duration="0:0:0.4" Orientation="Vertical" />""") + PageTail);
        Assert.AreEqual(0, slide.Code, slide.Errors);
        StringAssert.Contains(slide.Generated, "PageTransitionProperty, global::MicroSugar.Mxui.DrawControls.DrawingPageTransition.Slide)");
        StringAssert.Contains(slide.Generated, "SlideEffectProperty, global::MicroSugar.Mxui.DrawControls.DrawingSlideNavigationTransitionEffect.FromBottom)");
        StringAssert.Contains(slide.Generated, "TransitionDurationProperty,");

        var fade = TemplatePartAliasContractTests.Compile(PageHead + PageTransition("""<CrossFade Duration="0:0:0.25" />""") + PageTail);
        Assert.AreEqual(0, fade.Code, fade.Errors);
        StringAssert.Contains(fade.Generated, "DrawingPageTransition.Fade)");
        Assert.IsFalse(fade.Generated.Contains("SlideEffectProperty"), "CrossFade must not set a slide edge.");

        var duplicate = TemplatePartAliasContractTests.Compile(PageHead + """
            <DrawingTransitionContentControl TransitionDuration="0:0:1"><DrawingTransitionContentControl.PageTransition><CrossFade Duration="0:0:0.25" /></DrawingTransitionContentControl.PageTransition></DrawingTransitionContentControl>
            """ + PageTail);
        Assert.AreNotEqual(0, duplicate.Code, "TransitionDuration set twice (attribute and CrossFade.Duration) must be rejected.");
    }

    [TestMethod]
    public void DelayBetweenIterationsHoldsTheLastFrameAndKeepsTheEasingInsideTheActivePart()
    {
        var result = TemplatePartAliasContractTests.Compile(ThemeHead + Fade("""DelayBetweenIterations="0:0:3" IterationCount="2" Easing="CubicEaseOut" """) + ThemeTail);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "IterationGapEasing(", "A non-linear easing is compressed into the active part.");
        StringAssert.Contains(result.Generated, "0.25d)", "1s of animation in a 4s iteration.");

        var gap = new MicroSugar.Mxui.Animations.IterationGapEasing(new MicroSugar.Mxui.Animations.QuadraticEasing(MicroSugar.Mxui.Animations.QuadraticEasingMode.EaseIn), 0.25);
        Assert.AreEqual(0.25 * 0.25, gap.Ease(0.125), 1e-12, "Half of the active part eases like half of the original iteration.");
        Assert.AreEqual(0.25, gap.Ease(0.25), 1e-12);
        Assert.AreEqual(0.8, gap.Ease(0.8), 1e-12, "The hold part is linear, so the trailing hold keyframe stays constant.");
    }

    [TestMethod]
    public void EffectsAndRelativePointTransitionsInterpolate()
    {
        var previous = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!;
        try
        {
            using var scene = new DrawingScene(); scene.OnLoaded();
            using var border = new DrawingBorder
            {
                RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Relative),
                Transitions = new()
                {
                    new EffectsTransition { Property = DrawingElement.EffectsProperty, Duration = TimeSpan.FromMilliseconds(100) },
                    new RelativePointTransition { Property = DrawingElement.RenderTransformOriginProperty, Duration = TimeSpan.FromMilliseconds(100) },
                },
            };
            scene.Children.Add(border);
            border.Effects = new DrawingEffectChain(new DrawingDropShadowEffect(8, 4, 6, Color.FromArgb(255, 0, 0, 0)));
            border.RenderTransformOrigin = new RelativePoint(1, 1, RelativeUnit.Relative);
            scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
            var shadow = (DrawingDropShadowEffect)border.Effects[0];
            Assert.AreEqual(2d, shadow.OffsetX, 1e-9, "From no effect, the shadow grows in.");
            Assert.AreEqual(128, shadow.Color.A, 1, "The color fades in from transparent.");
            Assert.AreEqual(.5, border.RenderTransformOrigin.X, 1e-9);
            scene.Animations.Tick(TimeSpan.FromMilliseconds(60));
            Assert.AreEqual(4d, ((DrawingDropShadowEffect)border.Effects[0]).OffsetX, 1e-9);

            border.Effects = new DrawingEffectChain(new DrawingBlurEffect(4));
            scene.Animations.Tick(TimeSpan.FromMilliseconds(10));
            Assert.IsInstanceOfType<DrawingBlurEffect>(border.Effects[0], "Different chain shapes snap.");
        }
        finally { MxuiApplication.SharedApplication = previous!; }

        var compiled = TemplatePartAliasContractTests.Compile("""
            <DrawingBorder xmlns="urn:mxui:drawing"><DrawingBorder.Transitions><Transitions>
              <EffectTransition Property="Effects" Duration="0:0:0.2" />
              <RelativePointTransition Property="RenderTransformOrigin" Duration="0:0:0.2" />
            </Transitions></DrawingBorder.Transitions></DrawingBorder>
            """);
        Assert.AreEqual(0, compiled.Code, compiled.Errors);
        StringAssert.Contains(compiled.Generated, "EffectsTransition {");
        StringAssert.Contains(compiled.Generated, "RelativePointTransition {");
    }

    [TestMethod]
    public void BoxShadowsTransitionInterpolatesLayers()
    {
        var previous = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!;
        try
        {
            using var scene = new DrawingScene(); scene.OnLoaded();
            using var border = new DrawingBorder
            {
                BoxShadow = new DrawingBoxShadowCollection(new DrawingBoxShadow(0, 0, 0, 0, Color.FromArgb(255, 0, 0, 0))),
                Transitions = new() { new BoxShadowsTransition { Property = DrawingBorder.BoxShadowProperty, Duration = TimeSpan.FromMilliseconds(100) } },
            };
            scene.Children.Add(border);
            border.BoxShadow = new DrawingBoxShadowCollection(new DrawingBoxShadow(10, 20, 8, 0, Color.FromArgb(255, 0, 0, 0)));
            scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
            Assert.AreEqual(5d, border.BoxShadow[0].OffsetX, 1e-9);
            Assert.AreEqual(10d, border.BoxShadow[0].OffsetY, 1e-9);
            scene.Animations.Tick(TimeSpan.FromMilliseconds(60));
            Assert.AreEqual(20d, border.BoxShadow[0].OffsetY, 1e-9);
        }
        finally { MxuiApplication.SharedApplication = previous!; }
    }

    [TestMethod]
    public void AnimationConstructsCompileAsDocumented()
    {
        var table = new System.Text.StringBuilder("| Area | Construct | Compiles |\n|---|---|---|\n");
        var surprises = new List<string>();
        foreach (var (area, construct, xaml, supported) in Matrix)
        {
            var result = TemplatePartAliasContractTests.Compile(xaml);
            var compiles = result.Code == 0;
            table.Append($"| {area} | {construct} | {(compiles ? "yes" : "no")} |\n");
            if (compiles != supported)
                surprises.Add($"{construct}: expected {(supported ? "to compile" : "to be rejected")}, " +
                    (compiles ? "but it compiled." : "but: " + result.Errors.Split('\n').FirstOrDefault(line => line.Contains("error", StringComparison.OrdinalIgnoreCase))));
        }
        TestContext.WriteLine(table.ToString());
        Assert.AreEqual(0, surprises.Count, string.Join("\n", surprises));
    }
}
