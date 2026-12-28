using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingReferenceNullabilityContractTests
{
    [TestMethod]
    public void BuiltInBrushAndImageNullsCompileWithoutSymbols()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingScene xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingButton Background="{x:Null}" BorderBrush="{x:Null}" Foreground="{x:Null}" FocusIndicatorBrush="{x:Null}"/>
              <DrawingTextBox Foreground="{x:Null}" CaretBrush="{x:Null}" SelectionBrush="{x:Null}" PlaceholderBrush="{x:Null}"/>
              <DrawingTextBlock Foreground="{x:Null}"/>
              <DrawingImageView Source="{x:Null}"/>
            </DrawingScene>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        foreach (var field in new[] { "Background", "BorderBrush", "Foreground", "FocusIndicatorBrush", "CaretBrush", "SelectionBrush", "PlaceholderBrush", "Source" })
            StringAssert.Contains(result.Generated, field + "Property, null");
    }

    [TestMethod]
    public void PropertyElementNullUsesTheSameRulesAsAttributes()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingButton xmlns="urn:mxui:drawing">
              <DrawingButton.Background>{x:Null}</DrawingButton.Background>
              <DrawingButton.Foreground>{x:Null}</DrawingButton.Foreground>
            </DrawingButton>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "BackgroundProperty, null");
        StringAssert.Contains(result.Generated, "ForegroundProperty, null");
    }

    [TestMethod]
    public void CssSupportsNullAcrossOwnerAwareAndLegacyBrushAliases()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            DrawingButton, DrawingTextBox, DrawingTextBlock { background: null; foreground: null; border-brush: null; }
            DrawingTextBox { caret-brush: null; selection-brush: null; placeholder-brush: null; }
            DrawingImageView { source: null; }
            .button { button-foreground: null; button-focus-brush: null; }
            .editor { editor-foreground: null; }
            .caption { text-foreground: null; }
            """, extension: ".mxcss");
        Assert.AreEqual(0, result.Code, result.Errors);
        foreach (var type in new[] { "DrawingButton", "DrawingTextBox", "DrawingTextBlock" })
            StringAssert.Contains(result.Generated, type + ".ForegroundProperty, null");
        StringAssert.Contains(result.Generated, "DrawingImageView.SourceProperty, null");
    }

    [TestMethod]
    public void TemplateStyleAndThemePreserveNullContributions()
    {
        foreach (var input in new[] {
            """<ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing" TargetType="DrawingButton"><d:DrawingTextBlock Background="{x:Null}" Foreground="{x:Null}"/></ControlTemplate>""",
            """<Styles xmlns="urn:mxui:drawing-style"><Style Selector="DrawingTextBlock"><Setter Property="Background" Value="{x:Null}"/><Setter Property="Foreground" Value="{x:Null}"/></Style></Styles>""",
            """<ControlTheme xmlns="urn:mxui:drawing-theme" TargetType="DrawingTextBlock"><Setter Property="Background" Value="{x:Null}"/><Setter Property="Foreground" Value="{x:Null}"/></ControlTheme>""" })
        {
            var result = BuiltInCompilerMetadataContractTests.Compile(input);
            Assert.AreEqual(0, result.Code, result.Errors);
            StringAssert.Contains(result.Generated, "BackgroundProperty, null");
            StringAssert.Contains(result.Generated, "ForegroundProperty, null");
        }
    }

    [TestMethod]
    public void NullableBrushStillAcceptsResourcesAndInlineGradients()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingScene xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingScene.Resources><Brush x:Key="accent">Red</Brush></DrawingScene.Resources>
              <DrawingTextBlock Foreground="{DynamicResource accent}" Background="{x:Null}"/>
              <DrawingButton Foreground="{StaticResource accent}">
                <DrawingButton.Background><LinearGradientBrush><GradientStop Offset="0" Color="Red"/><GradientStop Offset="1" Color="Blue"/></LinearGradientBrush></DrawingButton.Background>
              </DrawingButton>
            </DrawingScene>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "SetDynamicResource");
        StringAssert.Contains(result.Generated, "SetStaticResource");
        StringAssert.Contains(result.Generated, "LinearGradientBrush");
    }

    [TestMethod]
    [DataRow("FontFamily")]
    [DataRow("Effects")]
    [DataRow("RenderTransform")]
    [DataRow("Width")]
    public void NonNullableBuiltinPropertiesStillRejectNull(string property)
    {
        var result = BuiltInCompilerMetadataContractTests.Compile($"<DrawingButton xmlns=\"urn:mxui:drawing\" {property}=\"{{x:Null}}\"/>");
        Assert.AreNotEqual(0, result.Code);
    }

    [TestMethod]
    [DataRow("Brush")]
    [DataRow("ImageSource")]
    public void ReferenceKindsSurviveLibraryMetadataAndAttachedPropertyCompilation(string kind)
    {
        var root = Path.Combine(Path.GetTempPath(), "mxui-reference-null-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var symbols = Path.Combine(root, "symbols.json");
            var index = Path.Combine(root, "index.mxuimetadata.json");
            File.WriteAllText(symbols, """
                {"types":{"Optional":"global::Example.Optional","Required":"global::Example.Required"},
                 "objects":{"Optional":{"type":"global::Example.Optional","content":"None","properties":["Value"]},
                            "Required":{"type":"global::Example.Required","content":"None","properties":["Value"]}},
                 "properties":{"Value":{"field":"","kind":"KIND","owners":{"Example.Optional":"Example.Optional.ValueProperty","Example.Required":"Example.Required.ValueProperty"},
                                           "ownerNullable":{"Example.Optional":true}}},
                 "attachedProperties":{"Owner.Value":{"field":"Example.Owner.ValueProperty","kind":"KIND","nullable":true,"targets":["Optional"]}}}
                """.Replace("KIND", kind, StringComparison.Ordinal));
            MxuiCompilerMetadata.Export("ReferenceLibrary", index, [symbols]);
            File.Delete(symbols);
            var valid = BuiltInCompilerMetadataContractTests.Compile("""<Optional xmlns="using:Example" Value="{x:Null}" Owner.Value="{x:Null}"/>""", metadataIndexes: [index]);
            Assert.AreEqual(0, valid.Code, valid.Errors);
            StringAssert.Contains(valid.Generated, "ValueProperty, null");
            var invalid = BuiltInCompilerMetadataContractTests.Compile("""<Required xmlns="using:Example" Value="{x:Null}"/>""", metadataIndexes: [index]);
            Assert.AreNotEqual(0, invalid.Code);
        }
        finally { Directory.Delete(root, true); }
    }

    [TestMethod]
    [DataRow("Brush")]
    [DataRow("ImageSource")]
    public void ReferenceBindingKindsAreNowAccepted(string kind)
    {
        var symbols = "{\"bindingSources\":{\"Value\":{\"type\":\"Example.Model\",\"property\":\"Value\",\"kind\":\"" + kind + "\",\"nullable\":true}}}";
        var result = BuiltInCompilerMetadataContractTests.Compile("<DrawingButton xmlns=\"urn:mxui:drawing\"/>", symbols);
        Assert.AreEqual(0, result.Code, result.Errors);
    }

    [TestMethod]
    public void OwnerMergeRetainsDifferentDefaultsWithoutReplacingBuiltinFields()
    {
        var left = System.Text.Json.Nodes.JsonNode.Parse("""{"field":"","kind":"Brush","nullable":true,"owners":{"global::Example.Optional":"Example.Optional.ValueProperty"}}""");
        var right = System.Text.Json.Nodes.JsonNode.Parse("""{"field":"","kind":"Brush","owners":{"global::Example.Required":"Example.Required.ValueProperty"}}""");
        Assert.IsTrue(MxuiCompilerMetadata.TryCombineOwners(left, right, out var merged));
        Assert.AreEqual(2, ((System.Text.Json.Nodes.JsonObject)merged["owners"]!).Count);
        Assert.IsTrue(merged["ownerNullable"]!["global::Example.Optional"]!.GetValue<bool>());
        Assert.IsFalse(merged["ownerNullable"]!["global::Example.Required"]!.GetValue<bool>());
        Assert.IsFalse(MxuiCompilerMetadata.TryCombineOwners(left,
            System.Text.Json.Nodes.JsonNode.Parse("""{"field":"","kind":"Brush","owners":{"global::Example.Optional":"Example.Optional.ValueProperty"}}"""), out _));
    }

    [TestMethod]
    public void CssNullAndTransparentAreDifferentValues()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            DrawingTextBlock { background: null; border-brush: transparent; }
            """, extension: ".mxcss");
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "DrawingCssBackgroundPart(null, true, true)");
        StringAssert.Contains(result.Generated, "DrawingCssBackgroundPart(null, false, true)");
        Assert.IsFalse(result.Generated.Contains("BorderBrushProperty, null", StringComparison.Ordinal));
        Assert.AreNotEqual(0, BuiltInCompilerMetadataContractTests.Compile("DrawingButton { background: \"null\"; }", extension: ".mxcss").Code);
    }

    [TestMethod]
    public void NullStyleAndLocalClearHaveDistinctPrioritySemantics()
    {
        using var block = new DrawingTextBlock();
        Brush red = Colors.Red;
        Brush transparent = Colors.Transparent;
        var lower = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingTextBlock>(), [
            new DrawingStyleSetter(DrawingElement.BackgroundProperty, red)])]);
        var empty = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingTextBlock>(), [
            new DrawingStyleSetter(DrawingElement.BackgroundProperty, null)])]);
        using (lower.Attach(block))
        {
            Assert.AreSame(red, block.Background);
            using (empty.Attach(block)) Assert.IsNull(block.Background);
            Assert.AreSame(red, block.Background);
            block.Background = transparent;
            Assert.AreSame(transparent, block.Background);
            block.Background = null;
            Assert.IsNull(block.Background);
            block.ClearValue(DrawingElement.BackgroundProperty);
            Assert.AreSame(red, block.Background);
        }
        Assert.IsNull(block.Background);
    }

    [TestMethod]
    public void ImageSourceNullReleasesCurrentSourceWithoutChangingVisibility()
    {
        using var view = new DrawingImageView();
        view.Source = ImageSource.FromFile("not-loaded.png");
        view.Source = null;
        Assert.IsNull(view.Source);
        Assert.IsTrue(view.IsVisible);
    }
}
