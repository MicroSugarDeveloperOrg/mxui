using MicroSugar.Mxui.Drawing.Css.Compiler;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingCustomEffectCompilerContractTests
{
    private static readonly IReadOnlyDictionary<string, string> Types = new Dictionary<string, string>
    {
        ["DrawingButton"] = "global::MicroSugar.Mxui.DrawControls.DrawingButton"
    };

    private static readonly IReadOnlyDictionary<string, DrawingCssPropertySymbol> Properties =
        new Dictionary<string, DrawingCssPropertySymbol>
        {
            ["effects"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.EffectsProperty",
                DrawingCssValueKind.Effects)
        };

    private static readonly IReadOnlyDictionary<string, DrawingXamlObjectSymbol> Objects =
        new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton",
                DrawingXamlContentKind.None, ["effects"])
        };

    private static readonly IReadOnlyDictionary<string, DrawingEffectSymbol> Effects =
        new Dictionary<string, DrawingEffectSymbol>
        {
            ["custom-glow"] = new("global::Sample.GlowEffect",
                [DrawingCssValueKind.Double, DrawingCssValueKind.Color]),
            ["custom-factory"] = new("global::Sample.GlowEffect",
                [DrawingCssValueKind.Opacity, DrawingCssValueKind.Color],
                "global::Sample.GlowFactories.Create"),
            ["custom-flags"] = new("global::Sample.FlagEffect",
                [DrawingCssValueKind.String, DrawingCssValueKind.Boolean])
        };

    [TestMethod]
    public void CustomEffectsCompileInCssAndEveryXamlFrontend()
    {
        const string literal = "opacity(0.5) custom-glow(2px, rgba(1, 2, 3, 0.5)) custom-factory(25%, #fff)";
        var css = DrawingCssCompiler.Compile($"DrawingButton {{ effects: {literal}; }}",
            "Sample", "Css", Types, Properties, effects: Effects);
        var style = DrawingXamlStyleCompiler.Compile(
            $"<StyleSheet xmlns=\"urn:mxui:drawing-style\"><Style Selector=\"DrawingButton\"><Setter Property=\"effects\" Value=\"{literal}\" /></Style></StyleSheet>",
            "Sample", "Style", Types, Properties, effects: Effects);
        var theme = DrawingXamlThemeCompiler.Compile(
            $"<ControlTheme xmlns=\"urn:mxui:drawing-theme\" TargetType=\"DrawingButton\"><Setter Property=\"effects\" Value=\"{literal}\" /></ControlTheme>",
            "Sample", "Theme", Types, Properties, effects: Effects);
        var xamlObject = DrawingXamlObjectCompiler.Compile(
            $"<DrawingButton xmlns=\"urn:mxui:drawing\" effects=\"{literal}\" />",
            "Sample", "Object", Objects, Properties, effects: Effects);
        var template = DrawingXamlTemplateCompiler.Compile(
            $"<ControlTemplate xmlns=\"urn:mxui:drawing-template\" xmlns:d=\"urn:mxui:drawing\" TargetType=\"DrawingButton\"><d:DrawingButton effects=\"{literal}\" /></ControlTemplate>",
            "Sample", "Template", Objects, Properties, effects: Effects);

        foreach (var generated in new[] { css, style, theme, xamlObject, template })
        {
            StringAssert.Contains(generated, "DrawingEffectChain.From(new global::MicroSugar.Mxui.Rendering.IDrawingEffect[]");
            StringAssert.Contains(generated, "new global::Sample.GlowEffect(2d, global::MicroSugar.Mxui.Media.Color.FromArgb(128, 1, 2, 3))");
            StringAssert.Contains(generated, "global::Sample.GlowFactories.Create(0.25d, global::MicroSugar.Mxui.Media.Color.FromArgb(255, 255, 255, 255))");
        }
    }

    [TestMethod]
    public void CustomEffectArgumentsAreTypedAndInvalidInputReportsAnError()
    {
        var code = DrawingCssCompiler.Compile(
            "DrawingButton { effects: custom-flags(\"a,b)\", true); }",
            "Sample", "Flags", Types, Properties, effects: Effects);
        StringAssert.Contains(code, "new global::Sample.FlagEffect(\"a,b)\", true)");
        foreach (var literal in new[]
        {
            "custom-glow(2)", "custom-glow(2, #badz)", "custom-glow(NaN, #fff)",
            "custom-flags(\"x\", yes)", "custom-glow(1, #fff); Evil()",
            "unregistered(1)", "custom-glow(1, #fff)unregistered(1)"
        })
            Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile(
                $"DrawingButton {{ effects: {literal}; }}", "Sample", "Invalid", Types, Properties,
                effects: Effects));
    }

    [TestMethod]
    public void CustomEffectSymbolsCannotReplaceBuiltinsOrInjectCode()
    {
        foreach (var table in new IReadOnlyDictionary<string, DrawingEffectSymbol>[]
        {
            new Dictionary<string, DrawingEffectSymbol> { ["blur"] = Effects["custom-glow"] },
            new Dictionary<string, DrawingEffectSymbol> { ["bad();"] = Effects["custom-glow"] },
            new Dictionary<string, DrawingEffectSymbol>
            {
                ["custom"] = new("global::Sample.GlowEffect;Evil()", [DrawingCssValueKind.Double])
            },
            new Dictionary<string, DrawingEffectSymbol>
            {
                ["custom"] = new("global::Sample.GlowEffect", [DrawingCssValueKind.Effects])
            }
        })
            Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile(
                "DrawingButton { effects: none; }", "Sample", "InvalidSymbol", Types, Properties,
                effects: table));
    }
}
