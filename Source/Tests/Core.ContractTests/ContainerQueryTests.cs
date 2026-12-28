using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard container queries (ContainerSizing, StyleQueryComparisonOperator).</summary>
[TestClass]
public sealed class ContainerQueryTests
{
    private static (DrawingScene Scene, DrawingPanel Container, DrawingButton Child) Create(DrawingStyleSelector query)
    {
        var scene = new DrawingScene(null);
        scene.Styles.Add(new DrawingStyleSheet([new DrawingStyleRule(query.And(DrawingStyleSelector.ForType<DrawingButton>()),
            [new DrawingStyleSetter(DrawingElement.OpacityProperty, 0.5)])]));
        var container = new DrawingPanel(); DrawingContainer.SetName(container, "card");
        var child = new DrawingButton { Theme = null };
        container.Children.Add(child); scene.Children.Add(container);
        DrawingContainer.SetSizing(container, ContainerSizing.Width);
        scene.Arrange(new Rect(0, 0, 800, 600));
        return (scene, container, child);
    }

    [TestMethod]
    public void TheQueryFollowsTheContainerWidth()
    {
        var (scene, container, child) = Create(DrawingStyleSelector.ContainerQuery(null, false, StyleQueryComparisonOperator.LessThan, 300));
        using (scene)
        {
            container.Arrange(new Rect(0, 0, 500, 200));
            Assert.AreEqual(500, DrawingContainer.GetWidth(container));
            Assert.AreEqual(1d, child.Opacity, "500 is not < 300.");
            container.Arrange(new Rect(0, 0, 250, 200));
            Assert.AreEqual(0.5, child.Opacity, "Resizing the container re-evaluates the query.");
            container.Arrange(new Rect(0, 0, 400, 200));
            Assert.AreEqual(1d, child.Opacity, "The query value is withdrawn when it stops matching.");
            Assert.IsTrue(double.IsNaN(DrawingContainer.GetHeight(container)), "Width sizing does not publish the height.");
        }
    }

    [TestMethod]
    public void NamedQueriesOnlyMatchThatContainerAndNormalIsNotAContainer()
    {
        var (scene, container, child) = Create(DrawingStyleSelector.ContainerQuery("other", false, StyleQueryComparisonOperator.GreaterThanOrEquals, 0));
        using (scene)
        {
            container.Arrange(new Rect(0, 0, 250, 200));
            Assert.AreEqual(1d, child.Opacity, "A query naming another container does not match.");
        }
        var (scene2, container2, child2) = Create(DrawingStyleSelector.ContainerQuery("card", false, StyleQueryComparisonOperator.GreaterThanOrEquals, 0));
        using (scene2)
        {
            container2.Arrange(new Rect(0, 0, 250, 200));
            Assert.AreEqual(0.5, child2.Opacity);
            DrawingContainer.SetSizing(container2, ContainerSizing.Normal);
            Assert.AreEqual(1d, child2.Opacity, "Normal sizing is not a query container.");
        }
    }

    [TestMethod]
    public void NoneNeverMatchesAndOnlyDoublePropertiesCompare()
    {
        var none = DrawingStyleSelector.PropertyCompare(DrawingContainer.WidthProperty, StyleQueryComparisonOperator.None, 0);
        var (scene, container, child) = Create(none.DescendantOf(DrawingStyleSelector.Any).Or(DrawingStyleSelector.ForClass("never")));
        using (scene) { container.Arrange(new Rect(0, 0, 100, 100)); Assert.AreEqual(1d, child.Opacity); }
        Assert.ThrowsExactly<ArgumentException>(() => DrawingStyleSelector.PropertyCompare(DrawingContainer.NameProperty, StyleQueryComparisonOperator.Equals, 1));
    }
}

[TestClass]
public sealed class ContainerQueryCssTests
{
    private static string Compile(string css)
    {
        var types = new Dictionary<string, string> { ["DrawingButton"] = "global::MicroSugar.Mxui.DrawControls.DrawingButton" };
        var properties = new Dictionary<string, MicroSugar.Mxui.Drawing.Css.Compiler.DrawingCssPropertySymbol>
        { ["opacity"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.OpacityProperty", MicroSugar.Mxui.Drawing.Css.Compiler.DrawingCssValueKind.Double) };
        return MicroSugar.Mxui.Drawing.Css.Compiler.DrawingCssCompiler.Compile(css, "Sample", "Css", types, properties);
    }

    [TestMethod]
    public void ContainerBlocksAndPseudoClassesCompileToContainerQueries()
    {
        var block = Compile("@container card (min-width: 200px) and (max-width: 400px) { DrawingButton, DrawingButton.primary { opacity: 0.5; } }");
        StringAssert.Contains(block, "ContainerQuery(\"card\", false, global::MicroSugar.Mxui.DrawControls.StyleQueryComparisonOperator.GreaterThanOrEquals, 200)");
        StringAssert.Contains(block, "StyleQueryComparisonOperator.LessThanOrEquals, 400)");
        var pseudo = Compile("DrawingButton:container(max-height: 120) { opacity: 0.5; }");
        StringAssert.Contains(pseudo, "ContainerQuery(null, true, global::MicroSugar.Mxui.DrawControls.StyleQueryComparisonOperator.LessThanOrEquals, 120)");
        Assert.ThrowsExactly<FormatException>(() => Compile("DrawingButton:container(depth: 3) { opacity: 0.5; }"), "Unknown features are build errors.");
    }
}

[TestClass]
public sealed class ContainerQueryXamlTests
{
    [TestMethod]
    public void ContainerSettingsCompileFromXaml()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing" DrawingContainer.Name="card" DrawingContainer.Sizing="WidthAndHeight" />
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "ContainerSizing.WidthAndHeight");
    }
}
