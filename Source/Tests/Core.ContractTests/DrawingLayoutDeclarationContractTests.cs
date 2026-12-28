using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingLayoutDeclarationContractTests
{
    [TestMethod]
    public void BuiltinLayoutAttributesNeedNoSymbolsAndSupportNestedGrid()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingScene xmlns="urn:mxui:drawing">
              <DrawingGrid><DrawingGrid DrawingGrid.Row="1" DrawingGrid.ColumnSpan="2">
                <DrawingStack DrawingGrid.Column="1" Orientation="Horizontal" ZIndex="-2">
                  <DrawingTextBlock Text="text" Wrapping="Wrap" TextAlignment="Center" Trimming="WordEllipsis" Direction="RightToLeft"/>
                  <DrawingImageView Stretch="UniformToFill" Sampling="Nearest" DecodePixelWidth="128" DecodePixelHeight="64"/>
                </DrawingStack>
              </DrawingGrid></DrawingGrid>
            </DrawingScene>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        foreach (var member in new[] { "DrawingGrid.RowProperty, 1", "DrawingGrid.ColumnSpanProperty, 2", "DrawingElement.ZIndexProperty, -2",
            "MicroSugar.Mxui.Orientation.Horizontal", "TextLayoutTrimming.WordEllipsis", "ImageStretch.UniformToFill", "DecodePixelWidthProperty, 128" })
            StringAssert.Contains(result.Generated, member);
    }

    [TestMethod]
    public void CssSupportsEnumsIntegerVariablesAndAttachedSetters()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            :root { --direction: orientation(horizontal); --layer: integer(-3); }
            DrawingStack { orientation: var(--direction, vertical); z-index: var(--layer, 1); }
            DrawingTextBlock { text-alignment: center; wrapping: no-wrap; trimming: word-ellipsis; grid-column: 1; grid-row-span: 2; }
            DrawingImageView { stretch: uniform-to-fill; sampling: nearest; decode-pixel-width: 128; }
            """, extension: ".mxcss");
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "Orientation.Horizontal");
        StringAssert.Contains(result.Generated, "TextLayoutWrapping.NoWrap");
        StringAssert.Contains(result.Generated, "DrawingGrid.ColumnProperty");
        StringAssert.Contains(result.Generated, "ImageStretch.UniformToFill");
    }

    [TestMethod]
    public void IntegerAndEnumResourcesKeepTheirDeclaredKinds()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingScene xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingScene.Resources><x:Int32 x:Key="layer">2</x:Int32><Orientation x:Key="axis">Horizontal</Orientation></DrawingScene.Resources>
              <DrawingStack Orientation="{StaticResource axis}" ZIndex="{DynamicResource layer}"/>
            </DrawingScene>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "Orientation.Horizontal");
        var invalid = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingScene xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingScene.Resources><x:Double x:Key="layer">2</x:Double></DrawingScene.Resources>
              <DrawingStack ZIndex="{StaticResource layer}"/>
            </DrawingScene>
            """);
        Assert.AreNotEqual(0, invalid.Code, invalid.Generated);
    }

    [TestMethod]
    public void TemplateAllowsAttachedPropertiesOnTheirOwnOwner()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing" TargetType="DrawingContentControl">
              <d:DrawingGrid DrawingGrid.Row="1">
                <d:DrawingStack DrawingGrid.Column="1" Orientation="Vertical" ZIndex="3"/>
              </d:DrawingGrid>
            </ControlTemplate>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "DrawingGrid.RowProperty, 1");
        StringAssert.Contains(result.Generated, "Orientation.Vertical");
    }

    [TestMethod]
    public void NativeStackUsesTheSameOrientationType()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <Window xmlns="using:MicroSugar.Mxui"><StackPanel Orientation="Horizontal"><Button Content="Native"/></StackPanel></Window>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "Orientation.Horizontal");
    }

    [TestMethod]
    public void IntegerAndEnumDataContextBindingsGenerateTypedAccessors()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing" Orientation="{Binding Axis, Mode=TwoWay}" ZIndex="{Binding Layer, Mode=TwoWay}"/>
            """, """
            {"bindingSources":{"Axis":{"type":"Example.Model","property":"Axis","kind":"Orientation"},
                               "Layer":{"type":"Example.Model","property":"Layer","kind":"Integer"}}}
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "MicroSugar.Mxui.Orientation?");
        StringAssert.Contains(result.Generated, "int?");
        StringAssert.Contains(result.Generated, ".Layer = (int)value!");
    }

    [TestMethod]
    [DataRow("ZIndex", "2147483648")]
    [DataRow("ZIndex", "1.5")]
    [DataRow("ZIndex", "1e2")]
    [DataRow("ZIndex", "calc(1 + 2)")]
    [DataRow("Orientation", "Diagonal")]
    [DataRow("Orientation", "0")]
    [DataRow("Orientation", "Horizontal,Vertical")]
    [DataRow("Orientation", "Example.Hack()")]
    public void InvalidIntegerAndEnumLiteralsFailAtBuildTime(string property, string value)
    {
        var result = BuiltInCompilerMetadataContractTests.Compile($"<DrawingStack xmlns=\"urn:mxui:drawing\" {property}=\"{value}\"/>");
        Assert.AreNotEqual(0, result.Code, result.Generated);
        StringAssert.Contains(result.Errors, "MXUI");
    }

    [TestMethod]
    public void GeneratedSampleLayoutInstantiatesAndArrangesCorrectly()
    {
        TestAppContext.EnsureInitialized();
        using var window = new RenderSampleWindow();
        var native = (StackPanel)window.Content!;
        var scene = native.Children.OfType<Grid>().Single(grid => !ReferenceEquals(grid, window.NativeDynamicGrid)).Children.OfType<DrawingContentView>().Select(view => view.Content).OfType<DrawingScene>()
            .Single(content => content.Children.OfType<DrawingGrid>().Any());
        var grid = scene.Children.OfType<DrawingGrid>().Single();
        var stacks = grid.Children.OfType<DrawingStack>().ToArray();
        Assert.AreEqual(Orientation.Horizontal, stacks[0].Orientation);
        Assert.AreEqual(Orientation.Vertical, stacks[1].Orientation);
        Assert.AreEqual(1, DrawingGrid.GetColumn(stacks[1]));
        Assert.AreEqual(2, ((DrawingTextBlock)stacks[0].Children[0]).ZIndex);
        Assert.AreEqual(1, ((DrawingTextBlock)stacks[0].Children[1]).ZIndex);
        Assert.AreEqual(MicroSugar.Mxui.Rendering.TextLayoutAlignment.Center, ((DrawingTextBlock)stacks[0].Children[1]).TextAlignment);
        grid.Measure(620, 80);
        grid.Arrange(new Rect(0, 0, 620, 80));
        Assert.IsTrue(stacks[1].LayoutRect.X > stacks[0].LayoutRect.X);
    }

    [TestMethod]
    public void NamespacedAttachedAttributesValidateTheDeclaringNamespace()
    {
        var valid = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingGrid xmlns="urn:mxui:drawing" xmlns:d="using:MicroSugar.Mxui.DrawControls">
              <DrawingButton d:DrawingGrid.Column="1"/>
            </DrawingGrid>
            """);
        Assert.AreEqual(0, valid.Code, valid.Errors);
        var invalid = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingGrid xmlns="urn:mxui:drawing" xmlns:d="using:Wrong.Namespace">
              <DrawingButton d:DrawingGrid.Column="1"/>
            </DrawingGrid>
            """);
        Assert.AreNotEqual(0, invalid.Code);
        StringAssert.Contains(invalid.Errors, "namespace");
    }

    [TestMethod]
    public void XamlStylesAndThemesAcceptIntegerAndEnumSetters()
    {
        var style = BuiltInCompilerMetadataContractTests.Compile("""
            <Styles xmlns="urn:mxui:drawing-style"><Style Selector="DrawingStack">
              <Setter Property="Orientation" Value="Horizontal"/><Setter Property="ZIndex" Value="2"/>
              <Setter Property="DrawingGrid.Column" Value="1"/>
            </Style></Styles>
            """);
        Assert.AreEqual(0, style.Code, style.Errors);
        StringAssert.Contains(style.Generated, "DrawingGrid.ColumnProperty");
        var theme = BuiltInCompilerMetadataContractTests.Compile("""
            <ControlTheme xmlns="urn:mxui:drawing-theme" TargetType="DrawingTextBlock">
              <Setter Property="Wrapping" Value="Wrap"/><Setter Property="ZIndex" Value="2"/>
            </ControlTheme>
            """);
        Assert.AreEqual(0, theme.Code, theme.Errors);
        StringAssert.Contains(theme.Generated, "TextLayoutWrapping.Wrap");
    }

    [TestMethod]
    public void EnumAndIntegerKindsSurviveLibraryMetadataExport()
    {
        var root = Path.Combine(Path.GetTempPath(), "mxui-layout-library-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var symbols = Path.Combine(root, "symbols.json");
            var index = Path.Combine(root, "library.mxuimetadata.json");
            File.WriteAllText(symbols, """
                {"properties":{"Axis":{"field":"global::MicroSugar.Mxui.DrawControls.DrawingStack.OrientationProperty","kind":"Orientation"},
                               "Layer":{"field":"global::MicroSugar.Mxui.DrawControls.DrawingElement.ZIndexProperty","kind":"Integer"}},
                 "objects":{"DrawingStack":{"type":"global::MicroSugar.Mxui.DrawControls.DrawingStack","content":"Children","properties":["Axis","Layer"]}}}
                """);
            MxuiCompilerMetadata.Export("LayoutLibrary", index, [symbols]);
            File.Delete(symbols);
            var result = BuiltInCompilerMetadataContractTests.Compile("<DrawingStack xmlns=\"urn:mxui:drawing\" Axis=\"Horizontal\" Layer=\"3\"/>", metadataIndexes: [index]);
            Assert.AreEqual(0, result.Code, result.Errors);
            StringAssert.Contains(result.Generated, "Orientation.Horizontal");
            StringAssert.Contains(result.Generated, "ZIndexProperty, 3");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [TestMethod]
    public void TypedStyleVariablesApplyAndWithdrawWithoutReplacingLocalValues()
    {
        using var stack = new DrawingStack();
        var sheet = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingStack>(), [
                new DrawingStyleSetter(DrawingStack.OrientationProperty, new DrawingStyleVariableReference("--axis")),
                new DrawingStyleSetter(DrawingElement.ZIndexProperty, new DrawingStyleVariableReference("--layer"))])
        ], [new DrawingStyleVariable("--axis", Orientation.Horizontal), new DrawingStyleVariable("--layer", 3)]);
        using (sheet.Attach(stack))
        {
            Assert.AreEqual(Orientation.Horizontal, stack.Orientation);
            Assert.AreEqual(3, stack.ZIndex);
            stack.ZIndex = 7;
        }
        Assert.AreEqual(Orientation.Vertical, stack.Orientation);
        Assert.AreEqual(7, stack.ZIndex);
    }
}
