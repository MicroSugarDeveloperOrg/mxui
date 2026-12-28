using System.Xml.Linq;
using MicroSugar.Mxui.Animations;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard XAML animation syntax accepted by the drawing XAML compiler (see the compatibility docs).</summary>
[TestClass]
public class XamlAnimationSyntaxContractTests
{
    private static readonly IReadOnlyDictionary<string, string> Types = new Dictionary<string, string>
    {
        ["DrawingButton"] = "global::MicroSugar.Mxui.DrawControls.DrawingButton",
    };

    private static readonly IReadOnlyDictionary<string, DrawingCssPropertySymbol> StyleProperties = new Dictionary<string, DrawingCssPropertySymbol>
    {
        ["opacity"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.OpacityProperty", DrawingCssValueKind.Opacity),
    };

    private static string Style(string animation) => DrawingXamlStyleCompiler.Compile($"""
        <StyleSheet xmlns="urn:mxui:drawing-style">
          <Style Selector="DrawingButton.pulse">{animation}</Style>
        </StyleSheet>
        """, "Generated", "Animation", Types, StyleProperties);

    [TestMethod]
    public void NamedEasingsMatchStandardFormulas()
    {
        foreach (var kind in Enum.GetValues<NamedEasingKind>())
        {
            var easing = new NamedEasing(kind);
            Assert.AreEqual(0d, easing.Ease(0), 1e-9, kind + " starts at 0");
            Assert.AreEqual(1d, easing.Ease(1), 1e-9, kind + " ends at 1");
        }
        Assert.AreEqual(0.125, new NamedEasing(NamedEasingKind.CubicEaseIn).Ease(0.5), 1e-12);
        Assert.AreEqual(0.5, new NamedEasing(NamedEasingKind.SineEaseInOut).Ease(0.5), 1e-12);
        Assert.AreEqual(0.9375, new NamedEasing(NamedEasingKind.QuarticEaseOut).Ease(0.5), 1e-12);
        Assert.AreEqual(0.71875, new NamedEasing(NamedEasingKind.BounceEaseOut).Ease(0.5), 1e-12);
        Assert.IsTrue(new NamedEasing(NamedEasingKind.BackEaseIn).Ease(0.3) < 0, "Back overshoots below zero, as in the standard formula.");
    }

    [TestMethod]
    public void StandardEasingNamesAndSplinesCompile()
    {
        var named = Style("""<Animation Property="opacity" Duration="0:0:0.1" Easing="SineEaseOut"><KeyFrame Cue="0%" Value="1" /><KeyFrame Cue="100%" Value="0" /></Animation>""");
        StringAssert.Contains(named, "new global::MicroSugar.Mxui.Animations.NamedEasing(global::MicroSugar.Mxui.Animations.NamedEasingKind.SineEaseOut)");
        Assert.AreEqual(
            Style("""<Animation Property="opacity" Duration="100ms" Easing="cubic-bezier(0.25,0.1,0.25,1)"><KeyFrame Cue="0%" Value="1" /><KeyFrame Cue="100%" Value="0" /></Animation>"""),
            Style("""<Animation Property="opacity" Duration="100ms" Easing="0.25,0.1,0.25,1"><KeyFrame Cue="0%" Value="1" /><KeyFrame Cue="100%" Value="0" /></Animation>"""),
            "The standard spline text form is a cubic Bézier.");
        Assert.ThrowsExactly<FormatException>(() => Style("""<Animation Property="opacity" Duration="100ms" Easing="NotAnEasing"><KeyFrame Cue="0%" Value="1" /><KeyFrame Cue="100%" Value="0" /></Animation>"""));
    }

    [TestMethod]
    public void SpeedRatioKeyTimeAndKeySplineMatchEquivalentForms()
    {
        Assert.AreEqual(
            Style("""<Animation Property="opacity" Duration="100ms" Delay="10ms"><KeyFrame Cue="0%" Value="1" /><KeyFrame Cue="100%" Value="0" /></Animation>"""),
            Style("""<Animation Property="opacity" Duration="0:0:0.2" Delay="0:0:0.02" SpeedRatio="2"><KeyFrame Cue="0%" Value="1" /><KeyFrame Cue="100%" Value="0" /></Animation>"""),
            "SpeedRatio scales duration and delay.");
        Assert.AreEqual(
            Style("""<Animation Property="opacity" Duration="100ms"><KeyFrame Cue="0%" Value="1" /><KeyFrame Cue="50%" Value="0.5" /><KeyFrame Cue="100%" Value="1" /></Animation>"""),
            Style("""<Animation Property="opacity" Duration="100ms"><KeyFrame KeyTime="0:0:0" Value="1" /><KeyFrame KeyTime="0:0:0.05" Value="0.5" /><KeyFrame KeyTime="0:0:0.1" Value="1" /></Animation>"""),
            "KeyTime is converted to a cue within Duration.");
        Assert.AreEqual(
            Style("""<Animation Property="opacity" Duration="100ms"><KeyFrame Cue="0%" Value="1" /><KeyFrame Cue="100%" Value="0" Easing="cubic-bezier(0,0,0.58,1)" /></Animation>"""),
            Style("""<Animation Property="opacity" Duration="100ms"><KeyFrame Cue="0%" Value="1" /><KeyFrame Cue="100%" Value="0" KeySpline="0,0,0.58,1" /></Animation>"""));
        Assert.ThrowsExactly<FormatException>(() => Style("""<Animation Property="opacity" Duration="100ms" SpeedRatio="0"><KeyFrame Cue="0%" Value="1" /><KeyFrame Cue="100%" Value="0" /></Animation>"""));
        Assert.ThrowsExactly<FormatException>(() => Style("""<Animation Property="opacity" Duration="100ms"><KeyFrame KeyTime="0:0:0" Value="1" /><KeyFrame KeyTime="0:0:1" Value="0" /></Animation>"""));
    }

    private static readonly Dictionary<string, DrawingCssPropertySymbol> TransitionProperties = new()
    {
        ["Transitions"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.TransitionsProperty", DrawingCssValueKind.Transitions, true),
        ["RenderTransform"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.RenderTransformProperty", DrawingCssValueKind.Transform),
        ["IsVisible"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.IsVisibleProperty", DrawingCssValueKind.Boolean),
        ["Tint"] = new("global::Tests.Sample.TintProperty", DrawingCssValueKind.Color),
        ["Origin"] = new("global::Tests.Sample.OriginProperty", DrawingCssValueKind.Point),
        ["Extent"] = new("global::Tests.Sample.ExtentProperty", DrawingCssValueKind.Size),
    };

    [TestMethod]
    public void StandardTransitionTypesCompile()
    {
        using var scope = DrawingXamlTransitionCompiler.Enter(TransitionProperties);
        var source = DrawingXamlTransitionCompiler.Compile(XElement.Parse("""
            <Transitions xmlns="urn:mxui:drawing">
              <TransformOperationsTransition Property="RenderTransform" Duration="0:0:0.2" Easing="CubicEaseOut" />
              <BoolTransition Property="IsVisible" Duration="0:0:0.1" />
              <ColorTransition Property="Tint" Duration="0:0:0.1" />
              <PointTransition Property="Origin" Duration="0:0:0.1" />
              <SizeTransition Property="Extent" Duration="0:0:0.1" />
            </Transitions>
            """), false);
        StringAssert.Contains(source, "new global::MicroSugar.Mxui.DrawControls.DrawingTransformTransition { Property = global::MicroSugar.Mxui.DrawControls.DrawingElement.RenderTransformProperty");
        StringAssert.Contains(source, "NamedEasingKind.CubicEaseOut");
        foreach (var type in new[] { "BoolTransition", "ColorTransition", "PointTransition", "SizeTransition" })
            StringAssert.Contains(source, "new global::MicroSugar.Mxui.DrawControls." + type + " {");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTransitionCompiler.Compile(XElement.Parse(
            """<Transitions xmlns="urn:mxui:drawing"><PointTransition Property="IsVisible" Duration="0:0:0.1" /></Transitions>"""), false),
            "A transition type must match its property's value kind.");
    }

    [TestMethod]
    public void NewTransitionsInterpolateLikeTheStandard()
    {
        static Func<double, object?> Create(TransitionBase transition, object from, object to)
        {
            Assert.IsTrue(transition.TryCreate(from, to, out var interpolate));
            return interpolate;
        }
        var flag = Create(new BoolTransition(), false, true);
        Assert.AreEqual(false, flag(0.99), "BoolTransition switches at the end of the transition.");
        Assert.AreEqual(true, flag(1));
        Assert.AreEqual(new Point(5, 10), Create(new PointTransition(), new Point(0, 0), new Point(10, 20))(0.5));
        Assert.AreEqual(new Size(15, 5), Create(new SizeTransition(), new Size(10, 0), new Size(20, 10))(0.5));
        Assert.AreEqual(Color.FromArgb(255, 128, 0, 128), Create(new ColorTransition(), Color.FromArgb(255, 255, 0, 0), Color.FromArgb(255, 0, 0, 255))(0.5));
    }
}
