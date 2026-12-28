using System.Text.Json.Nodes;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingStringNullabilityContractTests
{
    [TestMethod]
    public void BuiltInNullableStringsCompileForTheirOwnersAndAliases()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingScene xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingTextBlock Text="{x:Null}"/>
              <DrawingTextBlock text="{x:Null}"/>
              <DrawingButton Content="{x:Null}" AutomationName="{x:Null}"/>
              <DrawingTextBox Text="" Placeholder="{x:Null}" AutomationName="{x:Null}"/>
              <DrawingImageView AlternativeText="{x:Null}"/>
            </DrawingScene>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        foreach (var member in new[] { "DrawingTextBlock.TextProperty, null", "DrawingButton.ContentProperty, null",
            "DrawingTextBox.PlaceholderProperty, null", "DrawingTextBox.AutomationNameProperty, null",
            "DrawingButton.AutomationNameProperty, null", "DrawingImageView.AlternativeTextProperty, null",
            "DrawingTextBox.TextProperty, \"\"" }) StringAssert.Contains(result.Generated, member);
    }

    [TestMethod]
    public void CssSelectorListRejectsNullIfAnyTargetIsNonNullable()
    {
        var valid = BuiltInCompilerMetadataContractTests.Compile("""
            DrawingTextBlock { text: null; }
            DrawingButton, DrawingTextBox { automation-name: null; }
            DrawingTextBox { text: ""; placeholder: null; }
            DrawingImageView { alternative-text: null; }
            """, extension: ".mxcss");
        Assert.AreEqual(0, valid.Code, valid.Errors);
        StringAssert.Contains(valid.Generated, "DrawingTextBlock.TextProperty, null");
        StringAssert.Contains(valid.Generated, "DrawingTextBox.TextProperty, \"\"");
        foreach (var selector in new[] { "DrawingTextBox", "DrawingTextBlock, DrawingTextBox", "DrawingScene > DrawingTextBox", ".caption" })
        {
            var invalid = BuiltInCompilerMetadataContractTests.Compile(selector + " { text: null; }", extension: ".mxcss");
            Assert.AreNotEqual(0, invalid.Code, invalid.Generated);
        }
    }

    [TestMethod]
    public void XamlStyleThemeAndTemplateUseTargetOwnerNullability()
    {
        foreach (var target in new[] { "DrawingTextBlock", "DrawingTextBox" })
        foreach (var input in new[] {
            $"<Styles xmlns=\"urn:mxui:drawing-style\"><Style Selector=\"{target}\"><Setter Property=\"Text\" Value=\"{{x:Null}}\"/></Style></Styles>",
            $"<ControlTheme xmlns=\"urn:mxui:drawing-theme\" TargetType=\"{target}\"><Setter Property=\"Text\" Value=\"{{x:Null}}\"/></ControlTheme>",
            $"<ControlTemplate xmlns=\"urn:mxui:drawing-template\" xmlns:d=\"urn:mxui:drawing\" TargetType=\"DrawingButton\"><d:{target} Text=\"{{x:Null}}\"/></ControlTemplate>" })
        {
            var result = BuiltInCompilerMetadataContractTests.Compile(input);
            if (target == "DrawingTextBlock") Assert.AreEqual(0, result.Code, result.Errors);
            else Assert.AreNotEqual(0, result.Code, result.Generated);
        }
    }

    [TestMethod]
    [DataRow("{x:Null}")]
    [DataRow("{Binding Caption, FallbackValue={x:Null}}")]
    [DataRow("{Binding Caption, TargetNullValue={x:Null}}")]
    public void ObjectAndBindingOptionsRejectNullOnlyForTextBox(string value)
    {
        const string symbols = """{"bindingSources":{"Caption":{"type":"Example.Model","property":"Caption","kind":"String","nullable":true}}}""";
        foreach (var target in new[] { "DrawingTextBlock", "DrawingTextBox" })
        {
            var result = BuiltInCompilerMetadataContractTests.Compile($"<{target} xmlns=\"urn:mxui:drawing\" Text=\"{value}\"/>", symbols);
            if (target == "DrawingTextBlock") Assert.AreEqual(0, result.Code, result.Errors);
            else Assert.AreNotEqual(0, result.Code, result.Generated);
        }
    }

    [TestMethod]
    public void OwnerSelectionIsStableAcrossPrefixesAndRepeatedResolution()
    {
        var property = new DrawingCssPropertySymbol("", DrawingCssValueKind.String, false,
            new Dictionary<string, string> { ["global::Example.Block"] = "Example.Block.TextProperty", ["Example.Editor"] = "Example.Editor.TextProperty" },
            new Dictionary<string, bool> { ["Example.Block"] = true, ["global::Example.Editor"] = false });
        Assert.IsTrue(property.ForOwner("global::Example.Block").IsNullable);
        var editor = property.ForOwner("Example.Block").ForOwner("global::Example.Editor");
        Assert.IsFalse(editor.IsNullable);
        Assert.AreEqual("Example.Editor.TextProperty", editor.FieldName);
        var partial = property with { OwnerNullable = new Dictionary<string, bool> { ["Example.Block"] = true } };
        Assert.IsFalse(partial.ForOwner("Example.Block").ForOwner("Example.Editor").IsNullable);
    }

    [TestMethod]
    public void LibraryOwnerNullableSurvivesExportMergeAndNormalization()
    {
        var root = Path.Combine(Path.GetTempPath(), "mxui-string-owner-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var indexes = new List<string>();
            foreach (var (owner, nullable) in new[] { ("Optional", true), ("Required", false) })
            {
                var body = new JsonObject { ["types"] = new JsonObject { [owner] = "global::Example." + owner },
                    ["objects"] = new JsonObject { [owner] = new JsonObject { ["type"] = "global::Example." + owner, ["content"] = "None", ["properties"] = new JsonArray("Caption") } },
                    ["properties"] = new JsonObject { ["Caption"] = new JsonObject { ["field"] = "", ["kind"] = "String",
                        ["owners"] = new JsonObject { ["Example." + owner] = "Example." + owner + ".CaptionProperty" },
                        ["ownerNullable"] = new JsonObject { ["global::Example." + owner] = nullable } } } };
                var symbols = Path.Combine(root, owner + ".json");
                var index = Path.Combine(root, owner + ".mxuimetadata.json");
                File.WriteAllText(symbols, body.ToJsonString());
                MxuiCompilerMetadata.Export(owner, index, [symbols]);
                File.Delete(symbols);
                indexes.Add(index);
            }
            foreach (var owner in new[] { "Optional", "Required" })
            {
                var result = BuiltInCompilerMetadataContractTests.Compile($"<{owner} xmlns=\"using:Example\" Caption=\"{{x:Null}}\"/>", metadataIndexes: indexes.ToArray());
                if (owner == "Optional") Assert.AreEqual(0, result.Code, result.Errors);
                else Assert.AreNotEqual(0, result.Code);
            }
        }
        finally { Directory.Delete(root, true); }
    }

    [TestMethod]
    [DataRow("{\"Example.Block\":\"yes\"}")]
    [DataRow("{\"Example.Other\":true}")]
    [DataRow("{\"Example.Block\":true,\"global::Example.Block\":false}")]
    [DataRow("true")]
    public void InvalidOwnerNullableMetadataFailsInApplicationAndLibrary(string flags)
    {
        var symbols = "{\"properties\":{\"Caption\":{\"field\":\"\",\"kind\":\"String\",\"owners\":{\"Example.Block\":\"Example.Block.CaptionProperty\"},\"ownerNullable\":" + flags + "}}}";
        var result = BuiltInCompilerMetadataContractTests.Compile("<DrawingTextBlock xmlns=\"urn:mxui:drawing\"/>", symbols);
        Assert.AreNotEqual(0, result.Code);
        var root = Path.Combine(Path.GetTempPath(), "mxui-invalid-owner-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var file = Path.Combine(root, "symbols.json");
            File.WriteAllText(file, symbols);
            Assert.ThrowsExactly<FormatException>(() => MxuiCompilerMetadata.Export("Invalid", Path.Combine(root, "index.json"), [file]));
        }
        finally { Directory.Delete(root, true); }
    }

    [TestMethod]
    public void OwnerMergeRejectsDifferentNullabilityForTheSameField()
    {
        var left = JsonNode.Parse("""{"field":"","kind":"String","owners":{"global::Example.Block":"Example.Block.TextProperty"},"ownerNullable":{"global::Example.Block":true}}""");
        var right = JsonNode.Parse("""{"field":"","kind":"String","owners":{"global::Example.Block":"Example.Block.TextProperty"}}""");
        Assert.IsFalse(MxuiCompilerMetadata.TryCombineOwners(left, right, out _));
    }

    [TestMethod]
    public void RuntimeNullAndStyleWithdrawalPreserveDifferentTextContracts()
    {
        using var block = new DrawingTextBlock();
        using var box = new DrawingTextBox();
        block.Text = "caption";
        block.SetValue(DrawingTextBlock.TextProperty, null);
        Assert.IsNull(block.Text);
        box.Text = "input";
        box.SetValue((MicroSugar.Mxui.Data.BindableProperty)DrawingTextBox.TextProperty, null);
        Assert.AreEqual("input", box.Text);
        block.ClearValue(DrawingTextBlock.TextProperty);
        var text = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingTextBlock>(), [new DrawingStyleSetter(DrawingTextBlock.TextProperty, "styled")])]);
        var clear = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingTextBlock>(), [new DrawingStyleSetter(DrawingTextBlock.TextProperty, null)])]);
        using (text.Attach(block))
        {
            Assert.AreEqual("styled", block.Text);
            using (clear.Attach(block)) Assert.IsNull(block.Text);
            Assert.AreEqual("styled", block.Text);
        }
        Assert.IsNull(block.Text);
    }
}
