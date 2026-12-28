using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingNullableDeclarationContractTests
{
    [TestMethod]
    public void BuiltInNullableTextAttributesAndNullCompileWithoutSymbols()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingScene xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingTextBlock MaxLines="2" LineHeight="24" Language="en-US"/>
              <DrawingTextBlock MaxLines="{x:Null}" LineHeight="{x:Null}" Language="{x:Null}"/>
            </DrawingScene>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        foreach (var text in new[] { "MaxLinesProperty, 2", "LineHeightProperty, 24d", "LanguageProperty, \"en-US\"",
            "MaxLinesProperty, null", "LineHeightProperty, null", "LanguageProperty, null" })
            StringAssert.Contains(result.Generated, text);
    }

    [TestMethod]
    public void TemplatesStylesAndThemesSupportNullableSetters()
    {
        foreach (var input in new[] {
            """<ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DrawingButton"><d:DrawingTextBlock MaxLines="{x:Null}" LineHeight="24"/></ControlTemplate>""",
            """<Styles xmlns="urn:mxui:drawing-style" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"><Style Selector="DrawingTextBlock"><Setter Property="MaxLines" Value="{x:Null}"/><Setter Property="LineHeight" Value="24"/></Style></Styles>""",
            """<ControlTheme xmlns="urn:mxui:drawing-theme" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DrawingTextBlock"><Setter Property="MaxLines" Value="{x:Null}"/><Setter Property="LineHeight" Value="24"/></ControlTheme>""" })
        {
            var result = BuiltInCompilerMetadataContractTests.Compile(input);
            Assert.AreEqual(0, result.Code, result.Errors);
            StringAssert.Contains(result.Generated, "MaxLinesProperty, null");
            StringAssert.Contains(result.Generated, "LineHeightProperty, 24d");
        }
    }

    [TestMethod]
    public void NullableBindingOptionsAndWriteBackKeepSourceType()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingTextBlock xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
              MaxLines="{Binding Lines, Mode=TwoWay, FallbackValue={x:Null}, TargetNullValue={x:Null}}"
              LineHeight="{Binding Height, Mode=TwoWay}"/>
            """, """
            {"bindingSources":{"Lines":{"type":"Example.Model","property":"Lines","kind":"Integer","nullable":true},
                               "Height":{"type":"Example.Model","property":"Height","kind":"Double","nullable":true}}}
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, ".Lines = (int?)value!");
        StringAssert.Contains(result.Generated, ".Height = (double?)value!");
        StringAssert.Contains(result.Generated, "DrawingBindingValueOptions(true, null, true, null");
    }

    [TestMethod]
    public void NullableConverterParameterUsesNullableCast()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingTextBlock xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
              MaxLines="{Binding Lines, Converter=Optional, ConverterParameter={x:Null}}"/>
            """, """
            {"bindingSources":{"Lines":{"type":"Example.Model","property":"Lines","kind":"Integer"}},
             "bindingConverters":{"Optional":{"type":"Example.Converters","method":"Convert","from":"Integer","to":"Integer",
                                                  "parameterKind":"Double","parameterNullable":true}}}
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "double? argument = (double?)parameter");
    }

    [TestMethod]
    public void NullableResourcesPreserveTheirScalarKinds()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingScene xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingScene.Resources><x:Int32 x:Key="lines">2</x:Int32><x:Double x:Key="height">24</x:Double></DrawingScene.Resources>
              <DrawingTextBlock MaxLines="{StaticResource lines}" LineHeight="{DynamicResource height}"/>
            </DrawingScene>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "MaxLinesProperty");
        StringAssert.Contains(result.Generated, "LineHeightProperty");
        var invalid = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingScene xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingScene.Resources><x:Double x:Key="lines">2</x:Double></DrawingScene.Resources>
              <DrawingTextBlock MaxLines="{StaticResource lines}"/>
            </DrawingScene>
            """);
        Assert.AreNotEqual(0, invalid.Code);
    }

    [TestMethod]
    public void CssNullIsExplicitAndDoesNotConvertQuotedStrings()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            DrawingTextBlock { max-lines: null; line-height: 24; language: "null"; }
            DrawingTextBlock.compact { max-lines: 2; line-height: null; language: null; }
            """, extension: ".mxcss");
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "MaxLinesProperty, null");
        StringAssert.Contains(result.Generated, "LanguageProperty, \"null\"");
        StringAssert.Contains(result.Generated, "LineHeightProperty, null");
        Assert.AreNotEqual(0, BuiltInCompilerMetadataContractTests.Compile("DrawingTextBlock { z-index: null; }", extension: ".mxcss").Code);
    }

    [TestMethod]
    [DataRow("Integer")]
    [DataRow("Double")]
    [DataRow("Boolean")]
    [DataRow("Orientation")]
    [DataRow("FontWeight")]
    [DataRow("FontStyle")]
    [DataRow("Thickness")]
    public void LibraryMetadataCarriesNullableScalarAndAttachedDeclarations(string kind)
    {
        var root = Path.Combine(Path.GetTempPath(), "mxui-nullable-library-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var symbols = Path.Combine(root, "symbols.json");
            var index = Path.Combine(root, "library.mxuimetadata.json");
            File.WriteAllText(symbols, """
                {"types":{"Control":"global::Example.Control"},"properties":{"Optional":{"field":"Example.Control.OptionalProperty","kind":"KIND","nullable":true}},
                 "objects":{"Control":{"type":"global::Example.Control","content":"None","properties":["Optional"]}},
                 "attachedProperties":{"Owner.Optional":{"field":"Example.Owner.OptionalProperty","kind":"KIND","nullable":true,"targets":["Control"]}}}
                """.Replace("KIND", kind, StringComparison.Ordinal));
            MxuiCompilerMetadata.Export("OptionalLibrary", index, [symbols]);
            File.Delete(symbols);
            var result = BuiltInCompilerMetadataContractTests.Compile("""
                <Control xmlns="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" Optional="{x:Null}" Owner.Optional="{x:Null}"/>
                """, metadataIndexes: [index]);
            Assert.AreEqual(0, result.Code, result.Errors);
            StringAssert.Contains(result.Generated, "Example.Control.OptionalProperty, null");
            StringAssert.Contains(result.Generated, "Example.Owner.OptionalProperty, null");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [TestMethod]
    [DataRow("ZIndex", "{x:Null}")]
    [DataRow("MaxLines", "1.5")]
    [DataRow("MaxLines", "2147483648")]
    [DataRow("LineHeight", "Infinity")]
    public void InvalidDeclarationsFailAtBuildTime(string property, string value)
    {
        var result = BuiltInCompilerMetadataContractTests.Compile($"<DrawingTextBlock xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" {property}=\"{value}\"/>");
        Assert.AreNotEqual(0, result.Code);
    }

    // NaN / Auto on a nullable double is its own "automatic" value (null), as XAML keywords compile per property.
    [TestMethod]
    public void NullableLengthTakesNaNAsNull()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("<DrawingTextBlock xmlns=\"urn:mxui:drawing\" LineHeight=\"NaN\"/>");
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "LineHeightProperty, null)");
    }

    [TestMethod]
    public void NullableStyleCanClearValueAndWithdrawalRestoresLocalPriority()
    {
        using var block = new DrawingTextBlock();
        var sheet = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingTextBlock>(), [
            new DrawingStyleSetter(DrawingTextBlock.MaxLinesProperty, 2),
            new DrawingStyleSetter(DrawingTextBlock.LineHeightProperty, 24d)])]);
        using (sheet.Attach(block))
        {
            Assert.AreEqual(2, block.MaxLines);
            Assert.AreEqual(24d, block.LineHeight);
            block.SetValue(DrawingTextBlock.MaxLinesProperty, null);
            Assert.IsNull(block.MaxLines);
        }
        Assert.IsNull(block.LineHeight);
        Assert.IsNull(block.MaxLines);
        var clear = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingTextBlock>(), [
            new DrawingStyleSetter(DrawingTextBlock.LineHeightProperty, null)])]);
        using (clear.Attach(block)) Assert.IsNull(block.LineHeight);
        block.MaxLines = 0;
        block.LineHeight = -1;
        Assert.IsNull(block.MaxLines);
        Assert.IsNull(block.LineHeight);
    }

    [TestMethod]
    public void GeneratedSampleUsesNullableTextLayoutProperties()
    {
        TestAppContext.EnsureInitialized();
        using var window = new RenderSampleWindow();
        // 样例里有两个 native Grid（布局演示 + NativeDynamicGrid），按名字排除后者。
        var grid = ((StackPanel)window.Content!).Children.OfType<Grid>()
            .Single(grid => !ReferenceEquals(grid, window.NativeDynamicGrid));
        var scene = (DrawingScene)grid.Children.OfType<DrawingContentView>().Single().Content!;
        var text = ((DrawingGrid)scene.Children.Single()).Children.OfType<DrawingStack>().Last().Children.OfType<DrawingTextBlock>().Single();
        Assert.AreEqual(2, text.MaxLines);
        Assert.AreEqual(24d, text.LineHeight);
        Assert.IsNull(text.Language);
        text.LineHeight = null;
        text.MaxLines = null;
        Assert.IsNull(text.LineHeight);
        Assert.IsNull(text.MaxLines);
    }
}
