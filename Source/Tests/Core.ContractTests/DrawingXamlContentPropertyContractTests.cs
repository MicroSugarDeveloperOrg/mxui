using MicroSugar.Mxui.Drawing.Css.Compiler;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingXamlContentPropertyContractTests
{
    private const string ContentField =
        "global::MicroSugar.Mxui.DrawControls.DrawingContentControl.ContentProperty";

    private static readonly IReadOnlyDictionary<string, DrawingXamlObjectSymbol> Objects =
        new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["AliasHost"] = new("global::MicroSugar.Mxui.DrawControls.DrawingContentControl",
                DrawingXamlContentKind.Content, [], ContentField, "Child"),
            ["DrawingContentControl"] = new("global::MicroSugar.Mxui.DrawControls.DrawingContentControl",
                DrawingXamlContentKind.Content, [], ContentField),
            ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton",
                DrawingXamlContentKind.None, [])
        };

    [TestMethod]
    public void ObjectTreeUsesRegisteredFieldForImplicitAndExplicitAlias()
    {
        var implicitChild = DrawingXamlObjectCompiler.Compile("""
            <AliasHost xmlns="urn:mxui:drawing"><DrawingButton /></AliasHost>
            """, "Generated", "Factory", Objects,
            new Dictionary<string, DrawingCssPropertySymbol>());
        StringAssert.Contains(implicitChild, $"node0.SetValue({ContentField}, node1);");

        var explicitChild = DrawingXamlObjectCompiler.Compile("""
            <AliasHost xmlns="urn:mxui:drawing">
              <AliasHost.Child><DrawingButton /></AliasHost.Child>
            </AliasHost>
            """, "Generated", "Factory", Objects,
            new Dictionary<string, DrawingCssPropertySymbol>());
        StringAssert.Contains(explicitChild, $"node0.SetValue({ContentField}, node1);");

        var defaultContent = DrawingXamlObjectCompiler.Compile("""
            <DrawingContentControl xmlns="urn:mxui:drawing"><DrawingButton /></DrawingContentControl>
            """, "Generated", "Factory", Objects,
            new Dictionary<string, DrawingCssPropertySymbol>());
        StringAssert.Contains(defaultContent, "node0.Content = node1;");
    }

    [TestMethod]
    public void TemplateImplicitLeafUsesInstanceOwnershipAndRegisteredField()
    {
        var generated = DrawingXamlTemplateCompiler.Compile("""
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             TargetType="DrawingContentControl">
              <d:AliasHost><d:DrawingButton /></d:AliasHost>
            </ControlTemplate>
            """, "Generated", "Factory", Objects,
            new Dictionary<string, DrawingCssPropertySymbol>());
        StringAssert.Contains(generated, "context.OwnGeneratedElement(owned0);");
        StringAssert.Contains(generated, $"context.Set(node0, {ContentField}, owned0);");
    }

    [TestMethod]
    public void TemplateOwnedContentSupportsNestedImplicitAndExplicitAlias()
    {
        var generated = DrawingXamlTemplateCompiler.Compile("""
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             TargetType="DrawingContentControl">
              <d:AliasHost>
                <d:AliasHost.Child>
                  <d:AliasHost><d:DrawingButton /></d:AliasHost>
                </d:AliasHost.Child>
              </d:AliasHost>
            </ControlTemplate>
            """, "Generated", "Factory", Objects,
            new Dictionary<string, DrawingCssPropertySymbol>());
        StringAssert.Contains(generated, "context.OwnGeneratedElement(owned0);");
        StringAssert.Contains(generated, "context.OwnGeneratedElement(owned1);");
        StringAssert.Contains(generated, $"owned0.SetValue({ContentField}, owned1);");
        StringAssert.Contains(generated, $"context.Set(node0, {ContentField}, owned0);");

        var invalid = Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile("""
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             TargetType="DrawingContentControl">
              <d:AliasHost><d:AliasHost><d:DrawingButton /><d:DrawingButton /></d:AliasHost></d:AliasHost>
            </ControlTemplate>
            """, "Generated", "Factory", Objects,
            new Dictionary<string, DrawingCssPropertySymbol>()));
        StringAssert.Contains(invalid.Message, "requires one Content value");
    }

    [TestMethod]
    public void ExplicitAliasSupportsSingleUseObjectResource()
    {
        var generated = DrawingXamlObjectCompiler.Compile("""
            <AliasHost xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <AliasHost.Resources><DrawingButton x:Key="action" /></AliasHost.Resources>
              <AliasHost.Child>{StaticResource action}</AliasHost.Child>
            </AliasHost>
            """, "Generated", "Factory", Objects,
            new Dictionary<string, DrawingCssPropertySymbol>());
        StringAssert.Contains(generated, $"node0.SetStaticResource({ContentField}, \"action\");");
        StringAssert.Contains(generated, "AttachGeneratedResourceOwnership");
    }

    [TestMethod]
    public void InvalidContentMetadataAndDuplicateAssignmentsFail()
    {
        var missingField = new Dictionary<string, DrawingXamlObjectSymbol>(Objects)
        {
            ["AliasHost"] = new("global::MicroSugar.Mxui.DrawControls.DrawingContentControl",
                DrawingXamlContentKind.Content, [], ContentPropertyName: "Child")
        };
        var error = Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            "<AliasHost xmlns=\"urn:mxui:drawing\"><DrawingButton /></AliasHost>",
            "Generated", "Factory", missingField, new Dictionary<string, DrawingCssPropertySymbol>()));
        StringAssert.Contains(error.Message, "requires a registered property field");

        var duplicate = Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile("""
            <AliasHost xmlns="urn:mxui:drawing">
              <AliasHost.Child><DrawingButton /></AliasHost.Child>
              <DrawingButton />
            </AliasHost>
            """, "Generated", "Factory", Objects,
            new Dictionary<string, DrawingCssPropertySymbol>()));
        StringAssert.Contains(duplicate.Message, "Explicit and implicit Content cannot be combined");
    }
}
