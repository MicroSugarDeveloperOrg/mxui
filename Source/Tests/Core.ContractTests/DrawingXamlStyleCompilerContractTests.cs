using MicroSugar.Mxui.Drawing.Css.Compiler;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingXamlStyleCompilerContractTests
{
    // XAML type selectors match StyleKey exactly; CSS retains its assignable-type extension.
    // Class/pseudo-class selectors are StyleTrigger in XAML; CSS specificity is an extension.
    // Compare the shared setter/animation IR independently from these deliberate frontend distinctions.
    private static string CompileCss(string css, string ns, string name,
        IReadOnlyDictionary<string, string> types, IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties)
        => string.Join("\n", DrawingCssCompiler.Compile(css, ns, name, types, properties)
            .Replace("DrawingStyleSelector.ForType<", "DrawingStyleSelector.OfType<", StringComparison.Ordinal)
            .Split('\n').Select(line =>
            {
                if (!line.TrimStart().StartsWith("new global::MicroSugar.Mxui.DrawControls.DrawingStyleRule(", StringComparison.Ordinal)) return line;
                var priority = "";
                if (line.Contains(".ForClass(", StringComparison.Ordinal) && !line.Contains("BindableValuePriority.StyleTrigger", StringComparison.Ordinal))
                {
                    if (line.Contains("BindableValuePriority.Style,", StringComparison.Ordinal))
                        line = line.Replace("BindableValuePriority.Style,", "BindableValuePriority.StyleTrigger,", StringComparison.Ordinal);
                    else priority = ", global::MicroSugar.Mxui.Data.BindableValuePriority.StyleTrigger";
                }
                return line.Insert(line.LastIndexOf(')'), priority + ", useSelectorSpecificity: false");
            }));
    private static readonly IReadOnlyDictionary<string, string> Types =
        new Dictionary<string, string>
        {
            ["DrawingButton"] = "global::MicroSugar.Mxui.DrawControls.DrawingButton",
            ["DrawingPanel"] = "global::MicroSugar.Mxui.DrawControls.DrawingPanel"
        };

    [TestMethod]
    public void XamlAndCssKeyframesProduceTheSameStaticIr()
    {
        const string css = "DrawingButton.pulse { animation-opacity: keyframes(100ms, 0%=1, 50%=0.5, 100%=1); }";
        const string xaml = """
            <StyleSheet xmlns="urn:mxui:drawing-style">
              <Style Selector="DrawingButton.pulse">
                <Animation Property="opacity" Duration="100ms">
                  <Keyframe Position="0%" Value="1" />
                  <Keyframe Position="50%" Value="0.5" />
                  <Keyframe Position="100%" Value="1" />
                </Animation>
              </Style>
            </StyleSheet>
            """;
        Assert.AreEqual(
            CompileCss(css, "Generated", "Animation", Types, Properties),
            DrawingXamlStyleCompiler.Compile(xaml, "Generated", "Animation", Types, Properties));
        var cssOptions = "DrawingButton.pulse { animation-opacity: keyframes(100ms, delay=10ms, repeat=2, reverse=true, easing=EaseOut, 0%=1, 100%=0); }";
        var xamlOptions = """
            <StyleSheet xmlns="urn:mxui:drawing-style">
              <Style Selector="DrawingButton.pulse">
                <Animation Property="opacity" Duration="100ms" Delay="10ms" RepeatCount="2" AutoReverse="true" Easing="EaseOut">
                  <Keyframe Position="0%" Value="1" /><Keyframe Position="100%" Value="0" />
                </Animation>
              </Style>
            </StyleSheet>
            """;
        Assert.AreEqual(
            CompileCss(cssOptions, "Generated", "Animation", Types, Properties),
            DrawingXamlStyleCompiler.Compile(xamlOptions, "Generated", "Animation", Types, Properties));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlStyleCompiler.Compile(
            xaml.Replace("Position=\"50%\"", "Position=\"0%\"", StringComparison.Ordinal),
            "Generated", "Invalid", Types, Properties));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlStyleCompiler.Compile(
            xaml.Replace("Duration=\"100ms\"", "Duration=\"0ms\"", StringComparison.Ordinal),
            "Generated", "Invalid", Types, Properties));
    }

    private static readonly IReadOnlyDictionary<string, DrawingCssPropertySymbol> Properties =
        new Dictionary<string, DrawingCssPropertySymbol>
        {
            ["content"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty", DrawingCssValueKind.String, true),
            ["width"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty", DrawingCssValueKind.Double),
            ["opacity"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.OpacityProperty", DrawingCssValueKind.Opacity),
            ["effects"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.EffectsProperty", DrawingCssValueKind.Effects),
            ["foreground"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton.ForegroundProperty", DrawingCssValueKind.Color),
            ["render-transform"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.RenderTransformProperty", DrawingCssValueKind.Transform),
            ["background"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.BackgroundProperty", DrawingCssValueKind.Brush)
        };

    [TestMethod]
    public void StaticMemberStyleSetterRequiresRegisteredMatchingKind()
    {
        const string xaml = """
            <StyleSheet xmlns="urn:mxui:drawing-style">
              <Style Selector="DrawingButton.static"><Setter Property="content" Value="{x:Static Labels.Caption}" /></Style>
            </StyleSheet>
            """;
        var members = new Dictionary<string, DrawingXamlStaticMemberSymbol>
        { ["Labels.Caption"] = new("global::Smoke.Labels", "Caption", DrawingCssValueKind.String) };
        var generated = DrawingXamlStyleCompiler.Compile(xaml, "Generated", "Factory", Types, Properties, members);
        StringAssert.Contains(generated, "DrawingStyleSetter(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, global::Smoke.Labels.Caption)");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlStyleCompiler.Compile(
            xaml, "Generated", "Factory", Types, Properties));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlStyleCompiler.Compile(
            xaml.Replace("Labels.Caption", "Labels.Unknown", StringComparison.Ordinal),
            "Generated", "Factory", Types, Properties, members));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlStyleCompiler.Compile(
            xaml.Replace("Property=\"content\"", "Property=\"width\"", StringComparison.Ordinal),
            "Generated", "Factory", Types, Properties, members));
    }

    [TestMethod]
    public void XamlAndCssGenerateTheSameOrderedStyleIr()
    {
        const string css = "DrawingButton.primary { content: \"save\"; width: 31; } " +
            "DrawingButton.primary:focus-visible { content: \"focused\"; }";
        const string xaml = """
            <StyleSheet xmlns="urn:mxui:drawing-style">
              <Style Selector="DrawingButton.primary">
                <Setter Property="content" Value="save" />
                <Setter Property="width" Value="31" />
              </Style>
              <Style Selector="DrawingButton.primary:focus-visible">
                <Setter Property="content" Value="focused" />
              </Style>
            </StyleSheet>
            """;

        var fromCss = CompileCss(css, "GeneratedStyles", "SharedStyles", Types, Properties);
        var fromXaml = DrawingXamlStyleCompiler.Compile(xaml, "GeneratedStyles", "SharedStyles", Types, Properties);

        Assert.AreEqual(fromCss, fromXaml, "Both frontends must emit exactly the same Style IR construction.");
        StringAssert.Contains(fromXaml, "BindableValuePriority.StyleTrigger");
    }

    [TestMethod]
    public void StringStyleSetterAcceptsNullAndMarkupEscape()
    {
        const string xaml = """
            <StyleSheet xmlns="urn:mxui:drawing-style">
              <Style Selector="DrawingButton.empty"><Setter Property="content" Value="{x:Null}" /></Style>
              <Style Selector="DrawingButton.literal"><Setter Property="content" Value="{}{Binding Caption}" /></Style>
            </StyleSheet>
            """;
        var generated = DrawingXamlStyleCompiler.Compile(xaml, "Generated", "Factory", Types, Properties);
        StringAssert.Contains(generated, "DrawingStyleSetter(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, null)");
        StringAssert.Contains(generated, "DrawingStyleSetter(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, \"{Binding Caption}\")");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlStyleCompiler.Compile(
            xaml.Replace("Property=\"content\" Value=\"{x:Null}\"", "Property=\"width\" Value=\"{x:Null}\"", StringComparison.Ordinal),
            "Generated", "Factory", Types, Properties));
        var nonNullable = new Dictionary<string, DrawingCssPropertySymbol>(Properties)
        { ["content"] = Properties["content"] with { IsNullable = false } };
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlStyleCompiler.Compile(
            xaml, "Generated", "Factory", Types, nonNullable));
    }

    [TestMethod]
    public void EffectChainLiteralSharesCssAndXamlStaticIr()
    {
        const string css = "DrawingButton { effects: opacity(0.5) clip(1, 2, 3, 4); }";
        const string xaml = "<StyleSheet xmlns=\"urn:mxui:drawing-style\"><Style Selector=\"DrawingButton\">" +
            "<Setter Property=\"effects\" Value=\"opacity(0.5) clip(1, 2, 3, 4)\" />" +
            "</Style></StyleSheet>";
        Assert.AreEqual(CompileCss(css, "Generated", "Factory", Types, Properties),
            DrawingXamlStyleCompiler.Compile(xaml, "Generated", "Factory", Types, Properties));
    }

    [TestMethod]
    public void ColorAndBrushLiteralsShareCssAndXamlStyleIr()
    {
        // Background now has CSS-specific longhand composition. Compare a plain
        // brush property to test the shared literal IR independently of that cascade.
        var literals = new Dictionary<string, DrawingCssPropertySymbol>(Properties)
        { ["stroke"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.BorderBrushProperty", DrawingCssValueKind.Brush) };
        const string css = "DrawingButton { foreground: #1234; stroke: #01020380; }";
        const string xaml = "<StyleSheet xmlns=\"urn:mxui:drawing-style\"><Style Selector=\"DrawingButton\">" +
            "<Setter Property=\"foreground\" Value=\"#4123\" />" +
            "<Setter Property=\"stroke\" Value=\"#80010203\" />" +
            "</Style></StyleSheet>";
        Assert.AreEqual(CompileCss(css, "Generated", "Factory", Types, literals),
            DrawingXamlStyleCompiler.Compile(xaml, "Generated", "Factory", Types, literals));
    }

    [TestMethod]
    public void UnsupportedOrUnsafeXamlFailsAtBuildTime()
    {
        void Fails(string xaml) => Assert.ThrowsExactly<FormatException>(() =>
            DrawingXamlStyleCompiler.Compile(xaml, "GeneratedStyles", "SharedStyles", Types, Properties));

        Fails("<StyleSheet><Style Selector=\"DrawingButton\"><Setter Property=\"width\" Value=\"1\" /></Style></StyleSheet>");
        Fails("<StyleSheet xmlns=\"urn:mxui:drawing-style\"><Style Selector=\"Unknown\"><Setter Property=\"width\" Value=\"1\" /></Style></StyleSheet>");
        Fails("<StyleSheet xmlns=\"urn:mxui:drawing-style\"><Style Selector=\"DrawingButton > > DrawingButton\"><Setter Property=\"width\" Value=\"1\" /></Style></StyleSheet>");
        Fails("<StyleSheet xmlns=\"urn:mxui:drawing-style\"><Style Selector=\"DrawingButton\"><Setter Property=\"missing\" Value=\"1\" /></Style></StyleSheet>");
        Fails("<StyleSheet xmlns=\"urn:mxui:drawing-style\"><Style Selector=\"DrawingButton\"><Setter Property=\"width\" Value=\"abc\" /></Style></StyleSheet>");
        Fails("<StyleSheet xmlns=\"urn:mxui:drawing-style\"><Style Selector=\"DrawingButton\" /></StyleSheet>");
        Fails("<!DOCTYPE StyleSheet [<!ENTITY x SYSTEM 'file:///secret'>]><StyleSheet xmlns=\"urn:mxui:drawing-style\" />");
    }

    [TestMethod]
    public void SelectorListsAndCombinatorsShareCssAndXamlIr()
    {
        const string selectors = "DrawingPanel.form > DrawingButton.primary, DrawingPanel.form DrawingButton.deep:pressed";
        var css = $"{selectors} {{ content: \"selected\"; }}";
        var xaml = $"<StyleSheet xmlns=\"urn:mxui:drawing-style\"><Style Selector=\"{selectors.Replace(">", "&gt;", StringComparison.Ordinal)}\"><Setter Property=\"content\" Value=\"selected\" /></Style></StyleSheet>";
        Assert.AreEqual(CompileCss(css, "Generated", "Factory", Types, Properties),
            DrawingXamlStyleCompiler.Compile(xaml, "Generated", "Factory", Types, Properties));
    }

    [TestMethod]
    public void DynamicResourceStyleSetterSharesCssIr()
    {
        const string css = "DrawingButton { content: resource(caption); }";
        const string xaml = "<StyleSheet xmlns=\"urn:mxui:drawing-style\"><Style Selector=\"DrawingButton\"><Setter Property=\"content\" Value=\"{DynamicResource caption}\" /></Style></StyleSheet>";
        Assert.AreEqual(CompileCss(css, "Generated", "Factory", Types, Properties),
            DrawingXamlStyleCompiler.Compile(xaml, "Generated", "Factory", Types, Properties));
    }
}
