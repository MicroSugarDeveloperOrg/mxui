using MicroSugar.Mxui.Drawing.Css.Compiler;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingXamlThemeCompilerContractTests
{
    private static readonly IReadOnlyDictionary<string, string> Types = new Dictionary<string, string>
    { ["DrawingButton"] = "global::MicroSugar.Mxui.DrawControls.DrawingButton" };

    private static readonly IReadOnlyDictionary<string, DrawingCssPropertySymbol> Properties =
        new Dictionary<string, DrawingCssPropertySymbol>
        {
            ["content"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty",
                DrawingCssValueKind.String, true),
            ["width"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty",
                DrawingCssValueKind.Double)
        };

    [TestMethod]
    public void ThemeTargetAcceptsUsingNamespace()
    {
        var code = DrawingXamlThemeCompiler.Compile("""
            <ControlTheme xmlns="urn:mxui:drawing-theme"
                          xmlns:u="using:MicroSugar.Mxui.DrawControls"
                          TargetType="u:DrawingButton">
              <Setter Property="width" Value="12" />
            </ControlTheme>
            """, "Sample", "UsingTheme", Types, Properties);
        StringAssert.Contains(code, "typeof(global::MicroSugar.Mxui.DrawControls.DrawingButton)");
    }

    [TestMethod]
    public void GeneratesThemeFactoryWithBaseTemplateDefaultAndStateRules()
    {
        const string xaml = """
            <ControlTheme xmlns="urn:mxui:drawing-theme" TargetType="DrawingButton"
                          TemplateFactory="global::Sample.ButtonTemplate.Create"
                          BasedOnFactory="global::Sample.BaseTheme.Create">
              <Setter Property="content" Value="Normal" />
              <Style Selector=":disabled"><Setter Property="content" Value="Disabled" /></Style>
            </ControlTheme>
            """;
        var code = DrawingXamlThemeCompiler.Compile(xaml, "Sample", "ButtonTheme", Types, Properties);
        StringAssert.Contains(code, "DrawingControlTheme Create()");
        StringAssert.Contains(code, "typeof(global::MicroSugar.Mxui.DrawControls.DrawingButton)");
        StringAssert.Contains(code, "global::Sample.ButtonTemplate.Create()");
        StringAssert.Contains(code, "global::Sample.BaseTheme.Create()");
        StringAssert.Contains(code, "BindableValuePriority.StyleTrigger");
        StringAssert.Contains(code, "DrawingStyleSelector.Any");
    }

    [TestMethod]
    public void RejectsUnknownSymbolsFactoriesAndDuplicateSetters()
    {
        const string xaml = """
            <ControlTheme xmlns="urn:mxui:drawing-theme" TargetType="DrawingButton">
              <Setter Property="width" Value="12" />
            </ControlTheme>
            """;
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlThemeCompiler.Compile(
            xaml.Replace("DrawingButton", "Unknown", StringComparison.Ordinal),
            "Sample", "Theme", Types, Properties));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlThemeCompiler.Compile(
            xaml.Replace("width", "unknown", StringComparison.Ordinal),
            "Sample", "Theme", Types, Properties));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlThemeCompiler.Compile(
            xaml.Replace("</ControlTheme>", "<Setter Property=\"width\" Value=\"13\" /></ControlTheme>",
                StringComparison.Ordinal),
            "Sample", "Theme", Types, Properties));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlThemeCompiler.Compile(
            xaml.Replace("TargetType=", "TemplateFactory=\"Danger()\" TargetType=", StringComparison.Ordinal),
            "Sample", "Theme", Types, Properties));
    }

    [TestMethod]
    public void TemplateOnlyThemeIsAllowedButEmptyThemeIsNot()
    {
        const string xaml = """
            <ControlTheme xmlns="urn:mxui:drawing-theme" TargetType="DrawingButton"
                          TemplateFactory="global::Sample.ButtonTemplate.Create" />
            """;
        var code = DrawingXamlThemeCompiler.Compile(xaml, "Sample", "Theme", Types, Properties);
        StringAssert.Contains(code, ", null, global::Sample.ButtonTemplate.Create(), null)");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlThemeCompiler.Compile(
            xaml.Replace(" TemplateFactory=\"global::Sample.ButtonTemplate.Create\"", "", StringComparison.Ordinal),
            "Sample", "Theme", Types, Properties));
    }

    [TestMethod]
    public void NestedSetterFailureKeepsItsSourceLocation()
    {
        const string xaml = """
            <ControlTheme xmlns="urn:mxui:drawing-theme" TargetType="DrawingButton">
              <Style Selector=":disabled">
                <Setter Property="unknown" Value="1" />
              </Style>
            </ControlTheme>
            """;
        var error = Assert.ThrowsExactly<FormatException>(() => DrawingXamlThemeCompiler.Compile(
            xaml, "Sample", "Theme", Types, Properties));
        StringAssert.Contains(error.Message, "line 3");
        StringAssert.Contains(error.Message, "<Setter>");
    }
}
