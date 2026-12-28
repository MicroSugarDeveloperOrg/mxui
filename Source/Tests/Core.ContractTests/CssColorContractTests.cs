using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.Media;
using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class CssColorContractTests
{
    [TestMethod]
    public void CurrentColorDoesNotRetainDetachedTargetsThroughAncestorSubscriptions()
    {
        var parent = new DrawingBorder { Foreground = Brushes.Red };
        var weak = MakeTarget(parent);
        for (var pass = 0; pass < 5 && weak.IsAlive; pass++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(weak.IsAlive);
        parent.Foreground = Brushes.Blue; GC.KeepAlive(parent);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference MakeTarget(DrawingBorder parent)
    {
        var child = new DrawingBorder(); parent.Child = child;
        BindableValueSubscription.ApplyLocal(child, DrawingBorder.BackgroundProperty, DrawingCurrentColor.Instance);
        parent.Child = null;
        return new(child);
    }

    private static void Near(string text, Color expected, int tolerance = 1)
    {
        var actual = Color.ParseCss(text);
        Assert.IsTrue(Math.Abs(actual.A - expected.A) <= tolerance && Math.Abs(actual.R - expected.R) <= tolerance &&
            Math.Abs(actual.G - expected.G) <= tolerance && Math.Abs(actual.B - expected.B) <= tolerance, $"{text}: {actual.ToCss()} != {expected.ToCss()}");
        Assert.IsTrue(DrawingColorLiteral.TryParse(text, false, out var literal));
        Assert.AreEqual(new DrawingColorLiteral(actual.A, actual.R, actual.G, actual.B), literal, "The runtime and compiler must use the same conversion.");
    }
    [TestMethod]
    public void NamedColorsAndHexUseCssSemanticsWhileLegacyArgbRemainsStable()
    {
        Assert.AreEqual(149, Color.CssNamedColors.Count);
        foreach (var name in Color.CssNamedColors) Near(name, Color.ParseCss(name), 0);
        Near("RebeccaPurple", Color.FromRgb(102, 51, 153), 0);
        Near("DARKGREY", Color.FromRgb(169, 169, 169), 0);
        Near("darkgray", Color.FromRgb(169, 169, 169), 0);
        Near("hotpink", Color.FromRgb(255, 105, 180), 0);
        Near("transparent", Colors.Transparent, 0);
        Near("#1234", new(68, 17, 34, 51), 0);
        Near("#ff000080", new(128, 255, 0, 0), 0);
        Assert.AreEqual(Color.FromHtml("#80ff0000"), Color.ParseCss("#ff000080"));
        Assert.AreEqual("#FF000080", Color.ParseCss("#ff000080").ToCss());
        Assert.AreEqual("#80FF0000", Color.ParseCss("#ff000080").ToHtml());
        Assert.IsTrue(DrawingColorLiteral.TryParse("DarkGray", true, out var legacy)); Assert.AreEqual((byte)64, legacy.R);
    }
    [TestMethod]
    public void RgbHslAndHwbSupportModernSyntaxAliasesAnglesNoneAndClamping()
    {
        Near("RGBA(100% 0 0 / 50%)", new(128, 255, 0, 0), 0);
        Near("rgb(100%, 0%, 0%, .5)", new(128, 255, 0, 0), 0);
        Near("rgba(255, 0, 0)", Colors.Red, 0);
        Near("rgb(-30 300 2.5 / 200%)", new(255, 0, 255, 3), 0);
        Near("rgb(none 1e2 0 / none)", new(0, 0, 100, 0), 0);
        Near("rgb(255/* gap */0 0)", Colors.Red, 0);
        Near("hsl(120 100% 50%)", Colors.Lime, 0);
        Near("hsla(120,100%,50%,50%)", new(128, 0, 255, 0), 0);
        Near("hsl(-120deg 100 50)", Colors.Blue, 0);
        Near("hsl(.5turn 100% 50%)", Colors.Cyan, 0);
        Near("hsl(200grad 100% 50%)", Colors.Cyan, 0);
        Near("hsl(3.141592653589793rad 100% 50%)", Colors.Cyan, 0);
        Near("hwb(0 20% 30% / .5)", new(128, 179, 51, 51));
        Near("hwb(40 80% 80%)", Color.FromRgb(128, 128, 128), 0);
    }
    [TestMethod]
    public void PerceptualAndPredefinedSpacesConvertToSrgbUsedColors()
    {
        Near("lab(100% 0 0)", Colors.White);
        Near("lab(50% 0 0)", Color.FromRgb(119, 119, 119));
        Near("lab(54.2917 80.8125 69.8851)", Colors.Red);
        Near("oklab(0.6279553606 0.2248630611 0.1258462985)", Colors.Red);
        Near("oklch(62.795536% .2576833 29.233885)", Colors.Red);
        Near("oklch(65% .15 270)", Color.FromRgb(108, 136, 234));
        Near("color(display-p3 .445 .529 .891)", Color.FromRgb(108, 136, 234), 2);
        Near("color(rec2020 .522 .557 .892)", Color.FromRgb(108, 136, 234), 2);
        Near("color(srgb-linear .5 .5 .5)", Color.FromRgb(188, 188, 188));
        Near("color(xyz-d65 .4123907993 .2126390059 .0193308187)", Colors.Red);
        foreach (var profile in new[] { "srgb", "srgb-linear", "display-p3", "display-p3-linear", "a98-rgb", "prophoto-rgb", "rec2020" })
            Near($"color({profile} 1 1 1 / 50%)", new(128, 255, 255, 255));
        Near("color(xyz-d50 .9642956764 1 .8251046025)", Colors.White);
        Near("oklab(200% 0 0)", Colors.White);
        Near("oklch(-1 .2 80)", Colors.Black);
        var mapped = Color.ParseCss("color(display-p3 1 0 0)");
        Assert.IsTrue(mapped.G > 0 || mapped.B > 0, "Out-of-gamut P3 red must use perceptual gamut mapping rather than channel clipping.");
    }
    [TestMethod]
    public void InvalidGrammarIsRejectedWithoutChangingTryParseOutput()
    {
        foreach (var text in new[] { "", "#12", "#12xz", "rgb(1,2,3 / .5)", "rgb(10%,20,30)", "rgb(1 2)", "rgb(1 2 3 4)", "rgb(none,0,0)",
            "hsl(0, 10, 20)", "hsl(nonegrad 1 1)", "hsl(10% 20% 30%)", "hwb(0,10%,20%)", "lab(50 0)", "oklch(50% .2 90 /)",
            "color(unknown 1 0 0)", "color(srgb NaN 0 0)", "rgb(1e999 0 0)", "rgb(from red r g b)", "color-mix(in srgb, red)",
            "rgb(1 2 3)junk", "rgb(1 2 3 / .5 / .5)", "red blue", "currentColor", "lab(50 1e308 1e308)", "color(display-p3 1e308 0 0)" })
        {
            Assert.IsFalse(Color.TryParseCss(text, out var value), text); Assert.AreEqual(default, value);
            Assert.Throws<FormatException>(() => Color.ParseCss(text), text);
        }
        Assert.IsFalse(Color.TryParseCss(null, out _));
        Assert.AreEqual(Colors.Blue, Color.ParseCss("currentColor", Colors.Blue));
        Assert.AreEqual(Colors.Blue, Color.ParseCss("/* context */ currentColor", Colors.Blue));
    }
    [TestMethod]
    public void CompilerUsesStaticConstantsAcrossStylesVariablesShadowsAndXaml()
    {
        var css = BuiltInCompilerMetadataContractTests.Compile("""
            :root { --ink: oklch(65% .15 270); }
            DrawingBorder { color: rebeccapurple; background: var(--ink); border-color: hsl(0 100% 50% / .5); box-shadow: 0 2px 6px hwb(240 0% 0% / .5); }
            """, extension: ".mxcss");
        Assert.AreEqual(0, css.Code, css.Errors);
        StringAssert.Contains(css.Generated, "Color.FromArgb(255, 102, 51, 153)");
        StringAssert.Contains(css.Generated, "Color.FromArgb(128, 255, 0, 0)");
        Assert.IsFalse(css.Generated.Contains("ParseCss(")); Assert.IsFalse(css.Generated.Contains("GetProperty("));
        var xaml = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingBorder xmlns="urn:mxui:drawing" Background="hsl(0 100% 50% / 50%)" BorderBrush="#80ff0000"/>
            """);
        Assert.AreEqual(0, xaml.Code, xaml.Errors); StringAssert.Contains(xaml.Generated, "Color.FromArgb(128, 255, 0, 0)");
        var contextual = BuiltInCompilerMetadataContractTests.Compile(":root { --ink: currentColor; } DrawingBorder { border-color:var(--ink); background: currentColor; }", extension: ".mxcss");
        Assert.AreEqual(0, contextual.Code, contextual.Errors); StringAssert.Contains(contextual.Generated, "DrawingCurrentColor.Instance");
    }
    [TestMethod]
    public void CurrentColorFollowsForegroundLocalPrecedenceAndReparentingWithoutATheme()
    {
        var parent = new DrawingBorder { Foreground = Brushes.Red };
        var child = new DrawingBorder(); parent.Child = child;
        var sheet = new DrawingStyleSheet([new(DrawingStyleSelector.ForType<DrawingBorder>(), [
            new(DrawingBorder.BackgroundProperty, DrawingCurrentColor.Instance),
            new(DrawingBorder.BorderBrushProperty, new DrawingStyleVariableReference("--ink"))])], [new("--ink", DrawingCurrentColor.Instance)]);
        using var scope = sheet.AttachScope(child);
        Assert.AreEqual(Colors.Red, ((SolidColorBrush)child.Background!).Color);
        parent.Foreground = Brushes.Blue; Assert.AreEqual(Colors.Blue, ((SolidColorBrush)child.BorderBrush!).Color);
        child.Foreground = Brushes.Green; Assert.AreEqual(Colors.Green, ((SolidColorBrush)child.Background!).Color);
        child.Background = Brushes.Yellow; child.Foreground = Brushes.Black; Assert.AreSame(Brushes.Yellow, child.Background);
        child.ClearValue(DrawingBorder.BackgroundProperty); Assert.AreEqual(Colors.Black, ((SolidColorBrush)child.Background!).Color);
        child.Foreground = null; var alternate = new DrawingBorder { Foreground = Brushes.Purple };
        parent.Child = null; alternate.Child = child; Assert.AreEqual(Colors.Purple, ((SolidColorBrush)child.Background!).Color);
        scope.Dispose(); Assert.IsNull(child.Background); alternate.Foreground = Brushes.Blue; Assert.IsNull(child.Background);
    }
    [TestMethod]
    public void CurrentColorOnForegroundInheritsAndVariableChangesRetireValueStreams()
    {
        var parent = new DrawingBorder { Foreground = Brushes.Red }; var child = new DrawingBorder(); parent.Child = child;
        var sheet = new DrawingStyleSheet([
            new(DrawingStyleSelector.ForType<DrawingBorder>(), [new(DrawingBorder.ForegroundProperty, DrawingCurrentColor.Instance), new(DrawingBorder.BackgroundProperty, new DrawingStyleVariableReference("--ink"))]),
            new(DrawingStyleSelector.ForClass("fixed"), [], variables: [new("--ink", Colors.Blue)])], [new("--ink", DrawingCurrentColor.Instance)]);
        using var lease = sheet.AttachScope(child);
        Assert.AreEqual(Colors.Red, ((SolidColorBrush)child.Foreground!).Color);
        parent.Foreground = Brushes.Green; Assert.AreEqual(Colors.Green, ((SolidColorBrush)child.Background!).Color);
        child.StyleClasses.Add("fixed"); Assert.AreEqual(Colors.Blue, ((SolidColorBrush)child.Background!).Color);
        parent.Foreground = Brushes.Red; Assert.AreEqual(Colors.Blue, ((SolidColorBrush)child.Background!).Color);
        child.StyleClasses.Remove("fixed"); Assert.AreEqual(Colors.Red, ((SolidColorBrush)child.Background!).Color);
    }
    [TestMethod]
    public void CssCurrentColorUsesTheSharedBrushInkWithoutRequiringASolidOnlyClientProperty()
    {
        using var parent = new DrawingBorder { Foreground = new DrawingLayoutBrush(Brushes.Red) };
        var child = new DrawingBorder(); parent.Child = child;
        BindableValueSubscription.ApplyLocal(child,DrawingElement.BackgroundProperty,DrawingCurrentColor.Instance);
        Assert.AreEqual(Colors.Red,((SolidColorBrush)child.Background!).Color);
        parent.Foreground = new DrawingLayoutBrush(Brushes.Blue);
        Assert.AreEqual(Colors.Blue,((SolidColorBrush)child.Background!).Color);
    }
    [TestMethod]
    public void ColorPickerAcceptsCssFunctionsAndPreservesExistingHexAndHsbContracts()
    {
        var picker = new DrawingColorPicker();
        bool Commit(string text) { picker.Text = text; return picker.CommitText(); }
        Assert.IsTrue(Commit("hsl(120 100% 50%)")); Assert.AreEqual(Colors.Lime, picker.SelectedColor);
        Assert.IsTrue(Commit("rebeccapurple")); Assert.AreEqual(Color.FromRgb(102, 51, 153), picker.SelectedColor);
        Assert.IsTrue(Commit("#80ff0000")); Assert.AreEqual(new Color(128, 255, 0, 0), picker.SelectedColor);
        Assert.IsTrue(Commit("hsb(240, 100%, 100%)")); Assert.AreEqual(Colors.Blue, picker.SelectedColor);
        Assert.IsFalse(Commit("rgb(1 2)")); Assert.AreEqual(Colors.Blue, picker.SelectedColor);
    }
}
