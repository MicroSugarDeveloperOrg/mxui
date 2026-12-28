using System.Text.Json;
using MicroSugar.Mxui.Drawing.Css.Compiler;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public partial class BuiltInCompilerMetadataContractTests
{
    [TestMethod]
    public void DiscoveredObjectPlaceholderPreservesStringPlaceholderOwners()
    {
        var discovered = System.Text.Json.Nodes.JsonNode.Parse("""
            { "properties": { "Placeholder": {
              "field": "", "kind": "Object",
              "owners": {
                "global::MicroSugar.Mxui.DrawControls.DrawingImageView": "global::MicroSugar.Mxui.DrawControls.DrawingImageView.PlaceholderProperty",
                "global::MicroSugar.Mxui.DrawControls.DrawingNumericUpDown": "global::MicroSugar.Mxui.DrawControls.DrawingNumericUpDown.PlaceholderProperty"
              },
              "ownerKinds": {
                "global::MicroSugar.Mxui.DrawControls.DrawingImageView": "Object",
                "global::MicroSugar.Mxui.DrawControls.DrawingNumericUpDown": "String"
              }
            } } }
            """)!.AsObject();
        using var catalog = BuiltInCompilerMetadata.Merge(discovered: discovered);
        var property = catalog.RootElement.GetProperty("properties").GetProperty("Placeholder");
        var symbol = new DrawingCssPropertySymbol(property.GetProperty("field").GetString()!, DrawingCssValueKind.String,
            OwnerFields: property.GetProperty("owners").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!),
            OwnerKinds: property.GetProperty("ownerKinds").EnumerateObject().ToDictionary(p => p.Name, p => Enum.Parse<DrawingCssValueKind>(p.Value.GetString()!)));
        var number = symbol.ForOwner("global::MicroSugar.Mxui.DrawControls.DrawingNumericUpDown");
        StringAssert.EndsWith(number.FieldName, "DrawingNumericUpDown.PlaceholderProperty");
        Assert.AreEqual(DrawingCssValueKind.String, number.ValueKind);
        Assert.AreEqual(DrawingCssValueKind.Object, symbol.ForOwner("global::MicroSugar.Mxui.DrawControls.DrawingImageView").ValueKind);
    }

    [TestMethod]
    public void CatalogFieldsMatchActualPublicBindableFields()
    {
        using var catalog = BuiltInCompilerMetadata.Merge();
        var assembly = typeof(MicroSugar.Mxui.DrawControls.DrawingElement).Assembly;
        void Check(string field)
        {
            var dot = field.LastIndexOf('.');
            var owner = assembly.GetType(field[..dot].Replace("global::", "", StringComparison.Ordinal));
            Assert.IsNotNull(owner, field);
            var member = owner.GetField(field[(dot + 1)..], System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.FlattenHierarchy);
            Assert.IsNotNull(member, field);
            Assert.IsInstanceOfType<MicroSugar.Mxui.Data.BindableProperty>(member.GetValue(null), field);
        }
        foreach (var property in catalog.RootElement.GetProperty("properties").EnumerateObject())
        {
            var field = property.Value.GetProperty("field").GetString()!;
            if (field.Length > 0) Check(field);
            if (property.Value.TryGetProperty("owners", out var owners))
                foreach (var owner in owners.EnumerateObject()) Check(owner.Value.GetString()!);
        }
    }

    [TestMethod]
    public void StandardObjectTreeNeedsNoSymbolsAndResolvesSameNamedFieldsPerOwner()
    {
        var result = Compile("""
            <DrawingScene xmlns="urn:mxui:drawing">
              <DrawingButton Content="Button" Foreground="Red" Padding="4"/>
              <DrawingTextBox Text="中文" Foreground="Blue"/>
              <DrawingTextBlock Text="Label" Foreground="Green"/>
            </DrawingScene>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        foreach (var owner in new[] { "DrawingButton", "DrawingTextBox", "DrawingTextBlock" })
            StringAssert.Contains(result.Generated, owner + ".ForegroundProperty");
        StringAssert.Contains(result.Generated, "DrawingTextBlock.TextProperty");
        StringAssert.Contains(result.Generated, "DrawingTextBox.TextProperty");
    }

    [TestMethod]
    public void TypedCssSelectorListsResolveEachOwnersProperty()
    {
        var result = Compile("DrawingButton, DrawingTextBox { foreground: Red; font-size: 15; }", extension: ".mxcss");
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "DrawingButton.ForegroundProperty");
        StringAssert.Contains(result.Generated, "DrawingTextBox.ForegroundProperty");
        var ambiguous = Compile(".accent { foreground: Red; }", extension: ".mxcss");
        Assert.AreNotEqual(0, ambiguous.Code);
        var legacy = Compile(".accent { button-foreground: Red; }", extension: ".mxcss");
        Assert.AreEqual(0, legacy.Code, legacy.Errors);
    }

    [TestMethod]
    public void XamlStyleListsAndThemeStateSettersResolveOwners()
    {
        var styles = Compile("""
            <Styles xmlns="urn:mxui:application">
              <Style Selector="DrawingButton, DrawingTextBox"><Setter Property="Foreground" Value="Red"/></Style>
            </Styles>
            """);
        Assert.AreEqual(0, styles.Code, styles.Errors);
        StringAssert.Contains(styles.Generated, "DrawingButton.ForegroundProperty");
        StringAssert.Contains(styles.Generated, "DrawingTextBox.ForegroundProperty");
        var theme = Compile("""
            <ControlTheme xmlns="urn:mxui:drawing-theme" TargetType="DrawingTextBox">
              <Setter Property="Foreground" Value="Red"/>
              <Style Selector=":disabled"><Setter Property="Foreground" Value="Gray"/></Style>
            </ControlTheme>
            """);
        Assert.AreEqual(0, theme.Code, theme.Errors);
        StringAssert.Contains(theme.Generated, "DrawingTextBox.ForegroundProperty");
        Assert.IsFalse(theme.Generated.Contains("DrawingButton.ForegroundProperty", StringComparison.Ordinal));
    }

    [TestMethod]
    public void TemplateBindingResolvesVisualAndTemplatedOwnerSeparately()
    {
        var result = Compile("""
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing" TargetType="DrawingButton">
              <d:DrawingTextBlock Text="Label" Foreground="{TemplateBinding Foreground}"/>
            </ControlTemplate>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "DrawingTextBlock.ForegroundProperty");
        StringAssert.Contains(result.Generated, "DrawingButton.ForegroundProperty");
    }

    [TestMethod]
    public void NativeDrawingBoundaryWorksWithoutAnXmlnsAssemblyOrSymbols()
    {
        var result = Compile("""
            <Window xmlns="using:MicroSugar.Mxui" xmlns:d="using:MicroSugar.Mxui.DrawControls"
                    xmlns:r="urn:mxui:render" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:Class="Example.Generated">
              <StackPanel><r:DrawingContentView><d:DrawingScene><d:DrawingTextBox Text="中文"/></d:DrawingScene></r:DrawingContentView></StackPanel>
            </Window>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "InitializeModule");
        var invalid = Compile("""
            <Window xmlns="using:MicroSugar.Mxui" xmlns:d="using:MicroSugar.Mxui.DrawControls"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:Class="Example.Generated"><d:DrawingButton/></Window>
            """);
        Assert.AreNotEqual(0, invalid.Code);
    }

    [TestMethod]
    public void ExtensionEntriesOverrideBuiltinEntriesAndOptOutIsExplicit()
    {
        var result = Compile("DrawingButton { background: Red; }", """
            {"properties":{"background":{"field":"global::Example.Custom.BackgroundProperty","kind":"Brush"}}}
            """, ".mxcss");
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "global::Example.Custom.BackgroundProperty");
        var disabled = Compile("DrawingButton { background: Red; }", "{\"useBuiltInSymbols\":false}", ".mxcss");
        Assert.AreNotEqual(0, disabled.Code);
        using var merged = BuiltInCompilerMetadata.Merge("""
            {"types":{"Custom":"global::Example.Custom"},"xmlnsDefinitions":[{"xmlNamespace":"urn:custom","clrNamespace":"Example"}]}
            """);
        Assert.IsTrue(merged.RootElement.GetProperty("types").TryGetProperty("DrawingButton", out _));
        Assert.IsTrue(merged.RootElement.GetProperty("types").TryGetProperty("Custom", out _));
        Assert.AreEqual(2, merged.RootElement.GetProperty("xmlnsDefinitions").GetArrayLength());
        Assert.ThrowsExactly<FormatException>(() => BuiltInCompilerMetadata.Merge("{\"useBuiltInSymbols\":null}"));
    }

    [TestMethod]
    public void SourceBindingsAndBrushElementsUseTheSourceAndTargetOwners()
    {
        var result = Compile("""
            <DrawingScene xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingTextBox x:Name="Editor" Text="Source" Foreground="Blue"/>
              <DrawingTextBlock Text="{Binding Text, ElementName=Editor}"/>
              <DrawingTextBlock><DrawingTextBlock.Foreground><SolidColorBrush Color="Red"/></DrawingTextBlock.Foreground></DrawingTextBlock>
            </DrawingScene>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "DrawingTextBox.ForegroundProperty");
        StringAssert.Contains(result.Generated, "DrawingTextBlock.ForegroundProperty");
        StringAssert.Contains(result.Generated, "DrawingTextBox.TextProperty");
        StringAssert.Contains(result.Generated, "DrawingTextBlock.TextProperty");
    }

    [TestMethod]
    public void HierarchicalSelectorsNeverUseTheAncestorsFieldForAnUntypedChild()
    {
        var typed = Compile("DrawingButton > DrawingTextBox { foreground: Red; }", extension: ".mxcss");
        Assert.AreEqual(0, typed.Code, typed.Errors);
        StringAssert.Contains(typed.Generated, "DrawingTextBox.ForegroundProperty");
        Assert.IsFalse(typed.Generated.Contains("DrawingButton.ForegroundProperty", StringComparison.Ordinal));
        var ambiguousTheme = Compile("""
            <ControlTheme xmlns="urn:mxui:drawing-theme" TargetType="DrawingButton">
              <Style Selector="DrawingButton > .part"><Setter Property="Foreground" Value="Red"/></Style>
            </ControlTheme>
            """);
        Assert.AreNotEqual(0, ambiguousTheme.Code);
    }

    [TestMethod]
    public void UnknownPropertiesAndInvalidOwnerMetadataRemainBuildErrors()
    {
        Assert.AreNotEqual(0, Compile("<DrawingButton xmlns=\"urn:mxui:drawing\" Typo=\"Red\"/>").Code);
        var result = Compile("DrawingButton { foreground: Red; }", """
            {"properties":{"foreground":{"field":"","kind":"Brush","owners":{"Invalid":"bad"}}}}
            """, ".mxcss");
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, "owner metadata");
        Assert.ThrowsExactly<FormatException>(() => BuiltInCompilerMetadata.Merge("{\"properties\":[]}"));
    }
}
