using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard Template: a style setter value built afresh for every target.</summary>
[TestClass]
public sealed class StyleTemplateValueTests
{
    private const string Badge = """<Setter Property="Content"><Template><d:DrawingTextBlock Text="New" /></Template></Setter>""";

    [TestMethod]
    public void StyleSettersCompileToAPerTargetFactory()
    {
        var styles = BuiltInCompilerMetadataContractTests.Compile(
            $"""<Styles xmlns="urn:mxui:application" xmlns:d="urn:mxui:drawing"><Style Selector="DrawingButton.badge">{Badge}</Style></Styles>""");
        Assert.AreEqual(0, styles.Code, styles.Errors);
        StringAssert.Contains(styles.Generated, "DrawingStyleValueFactory.Template(static target =>");
        StringAssert.Contains(styles.Generated, "DrawingButton.ContentProperty");

        var wrapped = BuiltInCompilerMetadataContractTests.Compile(
            """<Styles xmlns="urn:mxui:application" xmlns:d="urn:mxui:drawing"><Style Selector="DrawingButton"><Setter Property="Content"><Setter.Value><Template><d:DrawingBorder /></Template></Setter.Value></Setter></Style></Styles>""");
        Assert.AreEqual(0, wrapped.Code, wrapped.Errors);
        StringAssert.Contains(wrapped.Generated, "DrawingStyleValueFactory.Template(");
    }

    [TestMethod]
    public void StandaloneThemesCompileTreeValuedSettersAndMalformedTemplatesFail()
    {
        var theme = BuiltInCompilerMetadataContractTests.Compile(
            $"""<ControlTheme xmlns="urn:mxui:drawing-theme" xmlns:d="urn:mxui:drawing" TargetType="DrawingButton">{Badge}</ControlTheme>""");
        Assert.AreEqual(0, theme.Code, theme.Errors);
        StringAssert.Contains(theme.Generated, "DrawingStyleValueFactory.Template(");
        var items = BuiltInCompilerMetadataContractTests.Compile(
            """<ControlTheme xmlns="urn:mxui:drawing-theme" xmlns:d="urn:mxui:drawing" TargetType="DrawingButton"><Setter Property="ContentTemplate"><d:DataTemplate><d:DrawingTextBlock /></d:DataTemplate></Setter></ControlTheme>""");
        Assert.AreEqual(0, items.Code, items.Errors);

        var stray = BuiltInCompilerMetadataContractTests.Compile(
            """<DrawingContentControl xmlns="urn:mxui:drawing"><DrawingContentControl.Content><Template><DrawingBorder /></Template></DrawingContentControl.Content></DrawingContentControl>""");
        Assert.AreNotEqual(0, stray.Code);

        var twoRoots = BuiltInCompilerMetadataContractTests.Compile(
            """<Styles xmlns="urn:mxui:application" xmlns:d="urn:mxui:drawing"><Style Selector="DrawingButton"><Setter Property="Content"><Template><d:DrawingBorder /><d:DrawingBorder /></Template></Setter></Style></Styles>""");
        Assert.AreNotEqual(0, twoRoots.Code);
    }

    [TestMethod]
    public void EachTargetGetsItsOwnTreeThatInheritsTheDataContext()
    {
        var builds = 0;
        IBindableValueFactory factory = DrawingStyleValueFactory.Template(_ =>
            new DrawingDataTemplate(item => { builds++; return new DrawingTextBlock { Theme = null, DataContext = item, Text = "New" }; }));
        using var first = new DrawingButton { Theme = null };
        using var second = new DrawingButton { Theme = null };
        var a = (DrawingTextBlock)factory.Evaluate(first, DrawingButton.ContentProperty)!;
        var b = (DrawingTextBlock)factory.Evaluate(second, DrawingButton.ContentProperty)!;
        Assert.AreEqual(2, builds); Assert.AreNotSame(a, b);
        using var host = new DrawingPanel { Theme = null, DataContext = "view model" };
        host.Children.Add(a);
        Assert.AreEqual("view model", a.DataContext, "The template item must not shadow the inherited DataContext.");
    }
}
