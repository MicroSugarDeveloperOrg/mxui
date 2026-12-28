using MicroSugar.Mxui.Drawing.Css.Compiler;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTypographyCompilerContractTests
{
    [TestMethod]
    public void SelectableTextAndOwnerSpecificSelectionBrushCompileForXamlAndCss()
    {
        var xaml = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingTextBlock xmlns="urn:mxui:drawing" IsSelectable="True" SelectionBrush="#804080FF" IsSelectionHandlesEnabled="True" SelectionHandleBrush="#FF4080FF" SelectionHandleSize="12" SelectionHandleHitTestPadding="2,3,4,5" IsSelectionMagnifierEnabled="False" Text="copy me"/>
            """);
        Assert.AreEqual(0, xaml.Code, xaml.Errors);
        StringAssert.Contains(xaml.Generated, "IsSelectable");
        var css = BuiltInCompilerMetadataContractTests.Compile("""
            DrawingTextBlock { is-selectable: true; selection-brush: #804080FF; is-selection-handles-enabled: true; selection-handle-brush: #FF4080FF; selection-handle-size: 12; selection-handle-hit-test-padding: 2 3 4 5; is-selection-magnifier-enabled: false; }
            DrawingTextBox { selection-brush: #805080FF; is-selection-magnifier-enabled: false; selection-handle-brush: #FF4080FF; selection-handle-size: 18; selection-handle-hit-test-padding: 0; }
            DrawingAccessText { selection-handle-hit-test-padding: 6; }
            """, extension: ".mxcss");
        Assert.AreEqual(0, css.Code, css.Errors);
        StringAssert.Contains(css.Generated, "DrawingTextBlock.SelectionBrushProperty");
        StringAssert.Contains(css.Generated, "DrawingTextBox.SelectionBrushProperty");
        StringAssert.Contains(css.Generated, "DrawingTextBox.IsSelectionMagnifierEnabledProperty");
        StringAssert.Contains(css.Generated, "DrawingTextBox.SelectionHandleBrushProperty");
        StringAssert.Contains(css.Generated, "DrawingTextBox.SelectionHandleHitTestPaddingProperty");
        var box = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingTextBox xmlns="urn:mxui:drawing" IsSelectionMagnifierEnabled="False" SelectionHandleBrush="#FF4080FF" SelectionHandleSize="18" SelectionHandleHitTestPadding="0"/>
            """);
        Assert.AreEqual(0, box.Code, box.Errors);
        var presenter = BuiltInCompilerMetadataContractTests.Compile("""
            <ResourceDictionary xmlns="urn:mxui:drawing-resources" xmlns:d="using:MicroSugar.Mxui.DrawControls" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <ControlTheme x:Key="{x:Type d:DrawingTextBox}" TargetType="{x:Type d:DrawingTextBox}"><Setter Property="SelectionHandlePresenter" Value="{x:Static DrawingTextSelectionHandlePresenter.Default}" /></ControlTheme>
            </ResourceDictionary>
            """);
        Assert.AreEqual(0, presenter.Code, presenter.Errors);
        StringAssert.Contains(presenter.Generated, "SelectionHandlePresenterProperty");
    }
    private static readonly IReadOnlyDictionary<string, string> Types = new Dictionary<string, string>
    { ["DrawingButton"] = "global::MicroSugar.Mxui.DrawControls.DrawingButton" };
    private static readonly IReadOnlyDictionary<string, DrawingCssPropertySymbol> Properties =
        new Dictionary<string, DrawingCssPropertySymbol>
        {
            ["font-family"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.FontFamilyProperty", DrawingCssValueKind.FontFamily),
            ["font-size"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.FontSizeProperty", DrawingCssValueKind.Double),
            ["font-weight"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.FontWeightProperty", DrawingCssValueKind.FontWeight),
            ["font-style"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.FontStyleProperty", DrawingCssValueKind.FontStyle)
        };

    [TestMethod]
    public void ApplicationDefaultCompilesForCssAndXaml()
    {
        var css = DrawingCssCompiler.Compile("DrawingButton { font-family: application, \"Arial\", system; }", "Generated", "Fonts", Types, Properties);
        StringAssert.Contains(css, "FontFamily.Application.WithFallback(");
        var xaml = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingTextBlock xmlns="urn:mxui:drawing" FontFamily="application"/>
            """);
        Assert.AreEqual(0, xaml.Code, xaml.Errors);
        StringAssert.Contains(xaml.Generated, "FontFamily.Application");
        Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile("DrawingButton { font-family: \"Arial\", application; }", "Generated", "Fonts", Types, Properties));
    }

    [TestMethod]
    public void FontAssetCandidatesCompileWithoutRuntimeParsing()
    {
        var css = DrawingCssCompiler.Compile("DrawingButton { font-family: embedded(\"body\"), \"Example Sans\", system; }", "Generated", "Fonts", Types, Properties);
        StringAssert.Contains(css, "FontFamily.Embedded(\"body\")");
        StringAssert.Contains(css, ".WithFallback(");
        var xaml = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingTextBlock xmlns="urn:mxui:drawing" FontFamily="embedded(&quot;body&quot;), Example Sans, system"/>
            """);
        Assert.AreEqual(0, xaml.Code, xaml.Errors);
        StringAssert.Contains(xaml.Generated, "FontFamilySourceKind.Installed");
    }
    [TestMethod]
    public void TypedCssResourcePreservesAssetAndFallbackCandidates()
    {
        var css = DrawingCssCompiler.Compile(
            ":root { --body: font-family(embedded(\"body\"), \"Example Sans\", system); } DrawingButton { font-family: var(--body, system); }",
            "Generated", "Fonts", Types, Properties);
        StringAssert.Contains(css, "FontFamily.Embedded(\"body\")");
        StringAssert.Contains(css, "FontFamilySourceKind.Installed");
        StringAssert.Contains(css, "Example Sans");
    }
    [TestMethod]
    [DataRow("embedded()")]
    [DataRow("system, \"Arial\"")]
    [DataRow("\"Arial\", ")]
    [DataRow("embedded(\"body\"")]
    public void MalformedCandidateListsFailAtBuildTime(string value)
        => Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile("DrawingButton { font-family: " + value + "; }", "Generated", "Fonts", Types, Properties));
    [TestMethod]
    public void CssAndXamlEmitStronglyTypedFontValues()
    {
        var css = DrawingCssCompiler.Compile(
            "DrawingButton { font-family: \"Example Sans\"; font-size: 17px; font-weight: bold; font-style: italic; }",
            "Generated", "Fonts", Types, Properties);
        StringAssert.Contains(css, "FontFamily.Installed(\"Example Sans\")");
        StringAssert.Contains(css, "FontWeight.Bold");
        StringAssert.Contains(css, "FontStyle.Italic");

        var xaml = DrawingXamlStyleCompiler.Compile("""
            <StyleSheet xmlns="urn:mxui:drawing-style">
              <Style Selector="DrawingButton">
                <Setter Property="font-family" Value="Example Sans" />
                <Setter Property="font-weight" Value="bold" />
              </Style>
            </StyleSheet>
            """, "Generated", "Fonts", Types, Properties);
        StringAssert.Contains(xaml, "FontFamily.Installed(\"Example Sans\")");
        StringAssert.Contains(xaml, "FontWeight.Bold");

        Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile(
            "DrawingButton { font-weight: unknown-weight; }", "Generated", "Invalid", Types, Properties));
    }
}
