using MicroSugar.Mxui.Drawing.Css.Compiler;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingXamlNamespaceMappingContractTests
{
    private const string CustomNamespace = "urn:sample:drawing";
    private static readonly IReadOnlyDictionary<string, DrawingCssPropertySymbol> Properties =
        new Dictionary<string, DrawingCssPropertySymbol>
        {
            ["width"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty",
                DrawingCssValueKind.Double)
        };

    private static readonly IReadOnlyDictionary<string, DrawingXamlObjectSymbol> Objects =
        new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingPanel"] = new("global::MicroSugar.Mxui.DrawControls.DrawingPanel",
                DrawingXamlContentKind.Children, []),
            ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton",
                DrawingXamlContentKind.None, ["width"]),
            ["{" + CustomNamespace + "}FancyButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton",
                DrawingXamlContentKind.None, ["width"])
        };

    [TestMethod]
    public void ExplicitNamespaceKeysResolveRootChildAndPropertyElement()
    {
        var root = DrawingXamlObjectCompiler.Compile(
            "<c:FancyButton xmlns:c=\"urn:sample:drawing\" width=\"12\" />",
            "Generated", "Factory", Objects, Properties);
        StringAssert.Contains(root, "DrawingButton Create()");
        StringAssert.Contains(root, "new global::MicroSugar.Mxui.DrawControls.DrawingButton()");

        var child = DrawingXamlObjectCompiler.Compile("""
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:c="urn:sample:drawing">
              <c:FancyButton><c:FancyButton.width>12</c:FancyButton.width></c:FancyButton>
            </DrawingPanel>
            """, "Generated", "Factory", Objects, Properties);
        StringAssert.Contains(child, "node0.Children.Add(node1)");
        StringAssert.Contains(child, "12d");
    }

    [TestMethod]
    public void UsingNamespaceResolvesObjectAndTemplateTargetWithoutReflection()
    {
        var generated = DrawingXamlObjectCompiler.Compile("""
            <u:DrawingButton xmlns:u="using:MicroSugar.Mxui.DrawControls" width="12" />
            """, "Generated", "UsingButton", Objects, Properties);
        StringAssert.Contains(generated, "new global::MicroSugar.Mxui.DrawControls.DrawingButton()");
        var template = DrawingXamlTemplateCompiler.Compile("""
            <ControlTemplate xmlns="urn:mxui:drawing-template"
                             xmlns:u="using:MicroSugar.Mxui.DrawControls"
                             TargetType="u:DrawingButton">
              <u:DrawingPanel><u:DrawingButton width="12" /></u:DrawingPanel>
            </ControlTemplate>
            """, "Generated", "UsingTemplate", Objects, Properties);
        StringAssert.Contains(template, "owner is not global::MicroSugar.Mxui.DrawControls.DrawingButton");
    }

    [TestMethod]
    public void TemplateTargetAndVisualNodeResolveRegisteredNamespace()
    {
        var generated = DrawingXamlTemplateCompiler.Compile("""
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:c="urn:sample:drawing" TargetType="c:FancyButton">
              <d:DrawingPanel><c:FancyButton width="12" /></d:DrawingPanel>
            </ControlTemplate>
            """, "Generated", "Factory", Objects, Properties);
        StringAssert.Contains(generated, "owner is not global::MicroSugar.Mxui.DrawControls.DrawingButton");
        StringAssert.Contains(generated, "node0.Children.Add(node1)");
    }

    [TestMethod]
    public void ObjectAndTemplateResourcesAcceptRegisteredForeignLeaf()
    {
        var objectTree = DrawingXamlObjectCompiler.Compile("""
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:c="urn:sample:drawing"
                          xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingPanel.Resources><c:FancyButton x:Key="action" /></DrawingPanel.Resources>
            </DrawingPanel>
            """, "Generated", "Factory", Objects, Properties);
        StringAssert.Contains(objectTree, "Resources.Add(\"action\", node1)");

        var template = DrawingXamlTemplateCompiler.Compile("""
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:c="urn:sample:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                             TargetType="DrawingButton">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources><c:FancyButton x:Key="action" /></d:DrawingPanel.Resources>
              </d:DrawingPanel>
            </ControlTemplate>
            """, "Generated", "Factory", Objects, Properties);
        StringAssert.Contains(template, "context.AddOwnedResource(node0, \"action\", owned0)");
    }

    [TestMethod]
    public void UnregisteredNamespaceDoesNotFallBackToLocalName()
    {
        var error = Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            "<c:DrawingButton xmlns:c=\"urn:unregistered\" />", "Generated", "Factory", Objects, Properties));
        StringAssert.Contains(error.Message, "Unknown or invalid drawing object");

        var targetError = Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            "<ControlTemplate xmlns=\"urn:mxui:drawing-template\" TargetType=\"c:FancyButton\"><DrawingPanel xmlns=\"urn:mxui:drawing\" /></ControlTemplate>",
            "Generated", "Factory", Objects, Properties));
        StringAssert.Contains(targetError.Message, "Unknown template target type");
    }
}
