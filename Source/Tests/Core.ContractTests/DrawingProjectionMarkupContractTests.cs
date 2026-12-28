using MicroSugar.Mxui.Drawing.Css.Compiler;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>3D phase 4 front ends: XAML style keyframes on Rotate3DTransform.AngleX / AngleY and CSS animation-rotate-x / -y
/// compile to DrawingStyleAnimation.ForProjection (degrees), so markup flips can reach the platform compositor.</summary>
[TestClass]
public sealed class DrawingProjectionMarkupContractTests
{
    private static readonly IReadOnlyDictionary<string, string> Types = new Dictionary<string, string>
    { ["DrawingBorder"] = "global::MicroSugar.Mxui.DrawControls.DrawingBorder" };
    private static readonly IReadOnlyDictionary<string, DrawingCssPropertySymbol> Properties = new Dictionary<string, DrawingCssPropertySymbol>
    { ["opacity"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.OpacityProperty", DrawingCssValueKind.Opacity) };
    private const string AngleY = "DrawingStyleAnimation.ForProjection(global::MicroSugar.Mxui.Rendering.Rotate3DTransform.AngleYProperty, ";

    [TestMethod]
    [DataRow("Rotate3DTransform.AngleY")] [DataRow("(Rotate3DTransform.AngleY)")]
    public void XamlKeyframesOnARotate3DAngleCompileToAProjection(string property)
    {
        var code = DrawingXamlStyleCompiler.Compile($"""
            <StyleSheet xmlns="urn:mxui:drawing-style"><Style Selector="DrawingBorder.flipped">
              <Style.Animations><Animation Duration="0:0:0.6" Easing="EaseInOut" FillMode="Forward">
                <KeyFrame Cue="0%"><Setter Property="{property}" Value="0" /><Setter Property="opacity" Value="1" /></KeyFrame>
                <KeyFrame Cue="100%"><Setter Property="{property}" Value="180" /><Setter Property="opacity" Value="0.8" /></KeyFrame>
              </Animation></Style.Animations>
            </Style></StyleSheet>
            """, "Generated", "Flip", Types, Properties);
        StringAssert.Contains(code, AngleY);
        StringAssert.Contains(code, "DrawingKeyframe<double>(1d, 180d)");
        StringAssert.Contains(code, "DrawingAnimationFillMode.Forward");
        Assert.AreEqual(1, code.Split("DrawingStyleAnimation.ForDouble(").Length - 1, "Opacity stays an ordinary member of the same group.");
    }

    [TestMethod]
    public void CssRotateKeyframesCompileToProjectionsAndAcceptDegrees()
    {
        var code = DrawingCssCompiler.Compile(
            "DrawingBorder { animation-rotate-y: keyframes(600ms, easing=EaseInOut, 0%=0deg, 100%=180deg); }", "Generated", "FlipY", Types, Properties);
        StringAssert.Contains(code, AngleY);
        StringAssert.Contains(code, "DrawingKeyframe<double>(1d, 180d)");
        var x = DrawingCssCompiler.Compile("DrawingBorder { animation-rotate-x: keyframes(1s, 0%=-30, 100%=30); }", "Generated", "FlipX", Types, Properties);
        StringAssert.Contains(x, "DrawingStyleAnimation.ForProjection(global::MicroSugar.Mxui.Rendering.Rotate3DTransform.AngleXProperty, ");
        Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile(
            "DrawingBorder { animation-rotate-z: keyframes(1s, 0%=0, 100%=30); }", "Generated", "Invalid", Types, Properties),
            "AngleZ is not a projection flip (an ordinary rotate() RenderTransform covers it).");
    }
}
