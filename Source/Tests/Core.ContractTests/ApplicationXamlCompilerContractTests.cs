using System.Xml.Linq;
using MicroSugar.Mxui.Drawing.Css.Compiler;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class ApplicationXamlCompilerContractTests
{
    private static string Compile(string body, Func<string, string>? read = null)
        => ApplicationXamlCompiler.Compile(XDocument.Parse("""
            <Application xmlns="urn:mxui:application" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                         xmlns:t="using:MicroSugar.Mxui.DrawControls.Styles" x:Class="Example.App">
            """ + body + "</Application>"), "Example", "App",
            new Dictionary<string, string> { ["AntDesignTheme"] = "global::MicroSugar.Mxui.DrawControls.Styles.AntDesignTheme",
                ["DrawingButton"] = "global::MicroSugar.Mxui.DrawControls.DrawingButton" },
            new Dictionary<string, DrawingXamlObjectSymbol>(),
            new Dictionary<string, DrawingCssPropertySymbol> { ["Background"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.BackgroundProperty", DrawingCssValueKind.Brush) },
            new Dictionary<string, DrawingXamlFactoryResourceSymbol>(),
            new Dictionary<string, DrawingXamlStaticMemberSymbol>(),
            Path.GetFullPath("App.mxaml"), read ?? (_ => throw new FileNotFoundException()));

    [TestMethod]
    [DataRow("StaticResource")]
    [DataRow("DynamicResource")]
    public void IncludedSetterReportsKnownResourceTypeMismatch(string reference)
    {
        var error = Assert.ThrowsExactly<FormatException>(() => Compile("""
            <Application.Resources><ResourceDictionary>
              <ResourceDictionary.MergedDictionaries><ResourceInclude Source="/Tokens.mxaml" /></ResourceDictionary.MergedDictionaries>
            </ResourceDictionary></Application.Resources>
            <Application.Styles><StyleInclude Source="/Common.mxaml" /></Application.Styles>
            """, path => Path.GetFileName(path) == "Tokens.mxaml" ? """
            <ResourceDictionary xmlns="urn:mxui:drawing-resources" xmlns:d="urn:mxui:drawing"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <x:Double x:Key="accent">1</x:Double>
            </ResourceDictionary>
            """ : $$"""
            <Styles xmlns="urn:mxui:application"><Style Selector="DrawingButton">
              <Setter Property="Background" Value="{{{reference}} accent}" />
            </Style></Styles>
            """));
        StringAssert.Contains(error.Message, "accent");
        StringAssert.Contains(error.Message, "double");
        StringAssert.Contains(error.Message, "Brush");
    }

    [TestMethod]
    public void ApplicationCompilesResourcesThemePackageAndIncludedStylesToStaticCalls()
    {
        var generated = Compile("""
            <Application.Resources><ResourceDictionary>
              <ResourceDictionary.MergedDictionaries><ResourceInclude Source="/Brushes.mxaml" /></ResourceDictionary.MergedDictionaries>
            </ResourceDictionary></Application.Resources>
            <Application.Styles><t:AntDesignTheme /><StyleInclude Source="/Common.mxaml" /></Application.Styles>
            """, path => Path.GetFileName(path) == "Brushes.mxaml" ? """
            <ResourceDictionary xmlns="urn:mxui:drawing-resources" xmlns:d="urn:mxui:drawing"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <d:Brush x:Key="accent">Red</d:Brush>
            </ResourceDictionary>
            """ : """
            <Styles xmlns="urn:mxui:application"><Style Selector="DrawingButton">
              <Setter Property="Background" Value="{DynamicResource accent}" />
            </Style></Styles>
            """);
        StringAssert.Contains(generated, "private void InitializeModule()");
        StringAssert.Contains(generated, "new global::MicroSugar.Mxui.DrawControls.Styles.AntDesignTheme()");
        StringAssert.Contains(generated, "resources.MergedDictionaries.Add(");
        StringAssert.Contains(generated, "Resources.MergedDictionaries.Add(");
        StringAssert.Contains(generated, "DrawingStyleResourceReference(\"accent\")");
    }

    [TestMethod]
    public void ApplicationRejectsUnknownPackageDuplicatePropertiesAndIncludeCycles()
    {
        Assert.ThrowsExactly<FormatException>(() => Compile("<Application.Styles><UnknownTheme /></Application.Styles>"));
        Assert.ThrowsExactly<FormatException>(() => Compile("<Application.Resources><ResourceDictionary/><ResourceDictionary/></Application.Resources>"));
        Assert.ThrowsExactly<FormatException>(() => Compile("<Application.Styles/><Application.Styles/>"));
        Assert.ThrowsExactly<FormatException>(() => Compile("<Application.Styles><StyleInclude Source=\"Loop.mxaml\"/></Application.Styles>",
            _ => "<Styles><StyleInclude Source=\"Loop.mxaml\"/></Styles>"));
    }

    [TestMethod]
    public void InlineThemeNormalizesOwnerStateAndAnimationNamespaces()
    {
        var theme = XElement.Parse("""
            <ControlTheme xmlns="urn:mxui:application" TargetType="DrawingButton">
              <Style Selector="^:pointerover">
                <Animation Property="opacity" Duration="100ms">
                  <Keyframe Position="0%" Value="1" />
                  <Keyframe Position="100%" Value="0.5" />
                </Animation>
              </Style>
            </ControlTheme>
            """);
        var generated = DrawingXamlInlineThemeCompiler.Compile(theme, "Example", "Theme",
            new Dictionary<string, string> { ["DrawingButton"] = "global::MicroSugar.Mxui.DrawControls.DrawingButton" },
            new Dictionary<string, DrawingXamlObjectSymbol>(),
            new Dictionary<string, DrawingCssPropertySymbol> { ["opacity"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.OpacityProperty", DrawingCssValueKind.Opacity) },
            new Dictionary<string, DrawingXamlStaticMemberSymbol>(), out _);
        StringAssert.Contains(generated, "DrawingStyleAnimation.ForDouble");
        StringAssert.Contains(generated, "DrawingStyleSelector.ForState(\"pointerover\")");
        StringAssert.Contains(generated, "Create(global::MicroSugar.Mxui.DrawControls.DrawingResourceDictionary resources)");
    }

    [TestMethod]
    public void InlineThemeRejectsConflictingTemplateDeclarationsAndNonStaticBasedOn()
    {
        var types = new Dictionary<string, string> { ["DrawingButton"] = "global::MicroSugar.Mxui.DrawControls.DrawingButton" };
        var objects = new Dictionary<string, DrawingXamlObjectSymbol> {
            ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton", DrawingXamlContentKind.None, []) };
        void Fails(string content, string attributes = "")
        {
            var theme = XElement.Parse("<ControlTheme TargetType=\"DrawingButton\" " + attributes + ">" + content + "</ControlTheme>");
            Assert.ThrowsExactly<FormatException>(() => DrawingXamlInlineThemeCompiler.Compile(theme, "Example", "Theme", types,
                objects, new Dictionary<string, DrawingCssPropertySymbol>(), new Dictionary<string, DrawingXamlStaticMemberSymbol>(), out _));
        }
        Fails("", "BasedOn=\"{DynamicResource base}\"");
        Fails("<Setter Property=\"Template\" Value=\"{DynamicResource template}\"/>");
        Fails("<Setter Property=\"Template\" Value=\"{StaticResource template}\"/>", "TemplateFactory=\"global::Example.Template.Create\"");
        Fails("<Setter Property=\"Template\" Value=\"{StaticResource template}\" Extra=\"ignored\"/>");
    }
}
