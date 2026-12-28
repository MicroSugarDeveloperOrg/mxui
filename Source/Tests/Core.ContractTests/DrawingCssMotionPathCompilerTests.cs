using MicroSugar.Mxui.Drawing.Css.Compiler;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingCssMotionPathCompilerTests
{
    [TestMethod]
    [DataRow("motion-path('M0 0 C35 -20 85 20 120 0',0,none)", "motion-path('M0 0 C35 -20 85 20 120 0',1,none)")]
    [DataRow("translate(2px,3px) motion-path(\"M0,0 L10,0\",.5,auto) rotate(5deg)", "translate(4px,5px) motion-path(\"M0,0 L10,0\",1,auto) rotate(10deg)")]
    public void NamedCssAnimationCompilesQuotedMotionPathsAsTypedMatrices(string from, string to)
    {
        var code = Compile(from, to);
        StringAssert.Contains(code, "DrawingCssTransformKind.Matrix");
        Assert.IsFalse(code.Contains("motion-path(", StringComparison.Ordinal), "No runtime parser or raw SVG string is needed.");
        if (from.StartsWith("translate", StringComparison.Ordinal))
        { StringAssert.Contains(code, "DrawingCssTransformKind.Translate"); StringAssert.Contains(code, "DrawingCssTransformKind.Rotate"); }
    }
    [TestMethod]
    public void MalformedMotionPathStillProducesABuildTimeDiagnostic()
    {
        var error = Assert.ThrowsExactly<FormatException>(() => Compile("motion-path(M0 0 L10 0,0,none)", "motion-path('M0 0 L10 0',1,none)"));
        StringAssert.Contains(error.Message, "Quote the motion path");
    }
    private static string Compile(string from, string to) => DrawingCssCompiler.Compile(
        "@keyframes travel { from { transform: " + from + "; } to { transform: " + to + "; } } DrawingBorder { animation: travel 1s linear; }",
        "Example", "MotionStyles",
        new Dictionary<string, string> { ["DrawingBorder"] = "global::MicroSugar.Mxui.DrawControls.DrawingBorder" },
        new Dictionary<string, DrawingCssPropertySymbol>
        { ["transform"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.RenderTransformProperty", DrawingCssValueKind.Transform) });
}
