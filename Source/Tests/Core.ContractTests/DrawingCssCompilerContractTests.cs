using MicroSugar.Mxui.Drawing.Css.Compiler;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingCssCompilerContractTests
{
    [TestMethod]
    public void ImageSourceLiteralIsStaticallyConstructed()
    {
        var types = new Dictionary<string, string> { ["DrawingImageView"] =
            "global::MicroSugar.Mxui.DrawControls.DrawingImageView" };
        var properties = new Dictionary<string, DrawingCssPropertySymbol>
        {
            ["source"] = new("global::MicroSugar.Mxui.DrawControls.DrawingImageView.SourceProperty", DrawingCssValueKind.ImageSource),
            ["alternative-text"] = new("global::MicroSugar.Mxui.DrawControls.DrawingImageView.AlternativeTextProperty", DrawingCssValueKind.String),
            ["is-decorative"] = new("global::MicroSugar.Mxui.DrawControls.DrawingImageView.IsDecorativeProperty", DrawingCssValueKind.Boolean)
        };
        var code = DrawingCssCompiler.Compile("DrawingImageView { source: asset(\"assets/photo.png\"); alternative-text: \"Route map\"; is-decorative: false; }",
            "Generated", "Images", types, properties);
        StringAssert.Contains(code, "ImageSource.FromAsset(\"assets/photo.png\")");
        StringAssert.Contains(code, "DrawingImageView.AlternativeTextProperty");
        StringAssert.Contains(code, "DrawingImageView.IsDecorativeProperty");
        var invalid = Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile(
            "DrawingImageView { source: https://example.org/a.png; }", "Generated", "Images", types, properties));
        StringAssert.Contains(invalid.Message, "Invalid CSS declaration");
    }
    private static readonly IReadOnlyDictionary<string, string> Types =
        new Dictionary<string, string>
        {
            ["DrawingButton"] = "global::MicroSugar.Mxui.DrawControls.DrawingButton",
            ["DrawingPanel"] = "global::MicroSugar.Mxui.DrawControls.DrawingPanel"
        };

    private static readonly IReadOnlyDictionary<string, DrawingCssPropertySymbol> Properties =
        new Dictionary<string, DrawingCssPropertySymbol>
        {
            ["content"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty", DrawingCssValueKind.String),
            ["width"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty", DrawingCssValueKind.Double),
            ["opacity"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.OpacityProperty", DrawingCssValueKind.Opacity),
            ["effects"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.EffectsProperty", DrawingCssValueKind.Effects),
            ["focusable"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.FocusableProperty", DrawingCssValueKind.Boolean),
            ["foreground"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton.ForegroundProperty", DrawingCssValueKind.Color),
            ["render-transform"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.RenderTransformProperty", DrawingCssValueKind.Transform),
            ["background"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.BackgroundProperty", DrawingCssValueKind.Brush)
        };

    [TestMethod]
    public void InlineKeyframesCompileToTypedStaticAnimationIr()
    {
        var css = "DrawingButton.pulse { " +
            "animation-opacity: keyframes(100ms, 0%=1, 50%=0.5, 100%=1); " +
            "animation-foreground: keyframes(0.2s, 0%=#000000, 100%=#ff0000); " +
            "animation-render-transform: keyframes(100ms, 0%=translate(0, 0), 100%=translate(20, 0)); }";
        var generated = DrawingCssCompiler.Compile(css, "Generated", "Animations", Types, Properties);
        StringAssert.Contains(generated, "DrawingStyleAnimation.ForDouble(");
        StringAssert.Contains(generated, "DrawingStyleAnimation.ForColor(");
        StringAssert.Contains(generated, "DrawingStyleAnimation.ForTransform(");
        StringAssert.Contains(generated, "DrawingKeyframe<double>(0.5d, 0.5d)");
        StringAssert.Contains(generated, "TimeSpan.FromMilliseconds(200d)");
        Assert.IsFalse(generated.Contains("Type.GetType", StringComparison.Ordinal));
        var options = DrawingCssCompiler.Compile(
            "DrawingButton { animation-opacity: keyframes(100ms, delay=10ms, repeat=2, reverse=true, easing=EaseOut, 0%=1, 100%=0); }",
            "Generated", "Options", Types, Properties);
        StringAssert.Contains(options, "TimeSpan.FromMilliseconds(10d), 2, true, global::MicroSugar.Mxui.DrawControls.DrawingEasing.EaseOut");
        foreach (var invalid in new[]
        {
            "keyframes(0ms, 0%=1, 100%=0)",
            "keyframes(100ms, 20%=1, 100%=0)",
            "keyframes(100ms, 0%=1, 0%=0.5, 100%=0)",
            "keyframes(100ms, 0%=1, 100%=2)",
            "keyframes(100ms, 0%=1, repeat=-1, 100%=0)"
        })
            Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile(
                $"DrawingButton {{ animation-opacity: {invalid}; }}", "Generated", "Invalid", Types, Properties));
        Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile(
            "DrawingButton { animation-render-transform: keyframes(100ms, 0%=scale(1, 1), 100%=scale(-1, 1)); }",
            "Generated", "Singular", Types, Properties));
    }

    [TestMethod]
    public void CssCompilesToStaticallyReferencedSharedStyleIr()
    {
        var code = DrawingCssCompiler.Compile(
            "DrawingButton.primary:pressed { content: \"active\"; width: 40.5; focusable: true; } " +
            "#save { content: \"Save\"; }",
            "GeneratedStyles", "ButtonStyles", Types, Properties);

        StringAssert.Contains(code, "DrawingStyleSelector.ForType<global::MicroSugar.Mxui.DrawControls.DrawingButton>()");
        StringAssert.Contains(code, "DrawingStyleSelector.ForClass(\"primary\")");
        StringAssert.Contains(code, "DrawingStyleSelector.ForState(\"pressed\")");
        StringAssert.Contains(code, "BindableValuePriority.StyleTrigger");
        StringAssert.Contains(code, "DrawingButton.ContentProperty, \"active\"");
        StringAssert.Contains(code, "DrawingElement.WidthProperty, 40.5d");
        StringAssert.Contains(code, "DrawingElement.FocusableProperty, true");
        StringAssert.Contains(code, "DrawingStyleSelector.ForId(\"save\")");
        Assert.AreEqual(2, code.Split("new global::MicroSugar.Mxui.DrawControls.DrawingStyleRule(").Length - 1);
        Assert.IsFalse(code.Contains("Type.GetType", StringComparison.Ordinal));
        Assert.IsFalse(code.Contains("Reflection", StringComparison.Ordinal));
    }

    [TestMethod]
    public void UnsupportedCssFailsAtBuildTime()
    {
        void Fails(string css) => Assert.ThrowsExactly<FormatException>(() =>
            DrawingCssCompiler.Compile(css, "GeneratedStyles", "ButtonStyles", Types, Properties));

        Fails("Unknown { width: 1; }");
        Fails("DrawingButton > > DrawingButton { width: 1; }");
        Fails("DrawingButton, { width: 1; }");
        Fails("DrawingButton,, DrawingPanel { width: 1; }");
        Fails("DrawingButton { missing: 1; }");
        Fails("DrawingButton { width: 1vmin; }");
        Fails("DrawingButton { width: NaN; }");
        Fails("DrawingButton { width: 1; width: 2; }");
        Fails("DrawingButton { content: \"line\n2\"; }");
        Fails("DrawingButton { }");
        Fails("DrawingButton { width: 1; } unsupported");
    }

    [TestMethod]
    public void OpacityAcceptsOnlyUnitlessOrPercentRangeAtBuildTime()
    {
        var code = DrawingCssCompiler.Compile("DrawingButton { opacity: 75%; }",
            "GeneratedStyles", "OpacityStyles", Types, Properties);
        StringAssert.Contains(code, "DrawingElement.OpacityProperty, 0.75d");
        foreach (var value in new[] { "1.1", "101%", "-0.1", "10px", "NaN" })
            Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile(
                $"DrawingButton {{ opacity: {value}; }}", "GeneratedStyles", "OpacityStyles", Types, Properties));
    }

    [TestMethod]
    public void EffectChainLiteralIsOrderedAndRejectsUnknownOrInvalidEffects()
    {
        var code = DrawingCssCompiler.Compile(
            "DrawingButton { effects: opacity(75%) clip(1, 2, 30, 40) blur(2px) drop-shadow(1px, 3px, 4px, #0008); } " +
            "DrawingButton:pressed { effects: none; }",
            "GeneratedStyles", "EffectStyles", Types, Properties);
        StringAssert.Contains(code, "DrawingElement.EffectsProperty, new global::MicroSugar.Mxui.Rendering.DrawingEffectChain(" +
            "new global::MicroSugar.Mxui.Rendering.DrawingOpacityEffect(0.75d), " +
            "new global::MicroSugar.Mxui.Rendering.DrawingClipEffect(new global::MicroSugar.Mxui.Rect(1d, 2d, 30d, 40d))");
        StringAssert.Contains(code, "new global::MicroSugar.Mxui.Rendering.DrawingBlurEffect(2d)");
        StringAssert.Contains(code, "new global::MicroSugar.Mxui.Rendering.DrawingDropShadowEffect(1d, 3d, 4d, global::MicroSugar.Mxui.Media.Color.FromArgb(136, 0, 0, 0))");
        var nestedColor = DrawingCssCompiler.Compile(
            "DrawingButton { effects: drop-shadow(1, 2, 3, rgba(4, 5, 6, 0.5)); }",
            "GeneratedStyles", "NestedShadow", Types, Properties);
        StringAssert.Contains(nestedColor, "Color.FromArgb(128, 4, 5, 6)");
        StringAssert.Contains(code, "DrawingElement.EffectsProperty, global::MicroSugar.Mxui.Rendering.DrawingEffectChain.Empty");
        foreach (var value in new[] { "blur(65)", "blur(-1)", "drop-shadow(1,2,3)",
                     "drop-shadow(1,2,3,#zzzzzz)", "opacity(110%)", "clip(0,0,-1,1)",
                     "clip(0,0,1)", "opacity(0.5)clip(0,0,1,1)", "" })
            Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile(
                $"DrawingButton {{ effects: {value}; }}", "GeneratedStyles", "EffectStyles", Types, Properties));
    }

    [TestMethod]
    public void SelectorListsAndCombinatorsGenerateDistinctOrderedRules()
    {
        var code = DrawingCssCompiler.Compile(
            "DrawingPanel.form > DrawingButton.primary, DrawingPanel.form DrawingButton.deep:pressed { content: \"selected\"; }",
            "Generated", "Factory", Types, Properties);
        Assert.AreEqual(2, code.Split("new global::MicroSugar.Mxui.DrawControls.DrawingStyleRule(").Length - 1);
        StringAssert.Contains(code, ".ChildOf(");
        StringAssert.Contains(code, ".DescendantOf(");
        Assert.AreEqual(1, code.Split("BindableValuePriority.StyleTrigger").Length - 1);
        StringAssert.Contains(code, "DrawingStyleSelector.ForClass(\"form\")");
    }

    [TestMethod]
    public void RootVariablesAndPxUnitsResolveAtBuildTime()
    {
        var code = DrawingCssCompiler.Compile(
            ":root { --label: \"Ready\"; --size: var(--missing, 24px); } " +
            "DrawingButton { content: var(--label); width: var(--size); }",
            "Generated", "Factory", Types, Properties);
        StringAssert.Contains(code, "DrawingStyleVariable(\"--label\", \"Ready\")");
        StringAssert.Contains(code, "DrawingStyleVariable(\"--size\", new global::MicroSugar.Mxui.DrawControls.DrawingStyleVariableReference(\"--missing\", new global::MicroSugar.Mxui.DrawControls.DrawingCssLengthValue(");
        StringAssert.Contains(code, "DrawingLength(0d, true, 24d, 0d, 0d)");
        StringAssert.Contains(code, "DrawingButton.ContentProperty, new global::MicroSugar.Mxui.DrawControls.DrawingStyleVariableReference(\"--label\")");
        StringAssert.Contains(code, "DrawingElement.WidthProperty, new global::MicroSugar.Mxui.DrawControls.DrawingStyleVariableReference(\"--size\")");
        Assert.IsFalse(code.Contains("var(", StringComparison.Ordinal));

        void Reject(string css, string detail)
        {
            var error = Assert.ThrowsExactly<FormatException>(() =>
                DrawingCssCompiler.Compile(css, "Generated", "Factory", Types, Properties));
            StringAssert.Contains(error.Message, detail);
        }
        Reject(":root { --a: var(--b); --b: var(--a); } DrawingButton { width: var(--a); }",
            "Cyclic CSS variable");
        StringAssert.Contains(DrawingCssCompiler.Compile("DrawingButton { width: var(--external); }",
            "Generated", "Factory", Types, Properties), "DrawingStyleVariableReference(\"--external\")");
        Reject(":root { --x: 1; --x: 2; } DrawingButton { width: var(--x); }", "duplicate CSS variable");
        Reject("DrawingButton { width: 1; } :root { --x: 2; }", "must precede style rules");
        Reject("DrawingButton { width: 1vmin; }", "Unsupported CSS unit");
    }

    [TestMethod]
    public void CommentsAndQuotedDeclarationPunctuationPreserveSourceLocations()
    {
        var code = DrawingCssCompiler.Compile(
            "/* header */\n:root { --label: \"Ready; now: /* literal */\"; }\n" +
            "DrawingButton /* selector */ { content: var(--label); width /* property */: 24px; } /* tail */",
            "Generated", "Factory", Types, Properties);
        StringAssert.Contains(code, "DrawingStyleVariable(\"--label\", \"Ready; now: /* literal */\")");
        StringAssert.Contains(code, "DrawingElement.WidthProperty, 24d");

        var invalid = Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile(
            "/* first line */\n/* unterminated", "Generated", "Factory", Types, Properties));
        Assert.AreEqual("MXUI1001", invalid.Data["Mxui.DiagnosticCode"]);
        StringAssert.Contains(invalid.Message, "line 2, column 1");

        var missing = Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile(
            "/* first line */\nUnknown { width: 1; }", "Generated", "Factory", Types, Properties));
        Assert.AreEqual("MXUI1002", missing.Data["Mxui.DiagnosticCode"]);
        StringAssert.Contains(missing.Message, "line 2, column 1");
    }

    [TestMethod]
    public void QuotedBracesDoNotTerminateRulesAndNestedBlocksFail()
    {
        var code = DrawingCssCompiler.Compile(
            "DrawingButton { content: \"{Saved}\"; } DrawingButton.primary { content: \"}\"; }",
            "Generated", "Factory", Types, Properties);
        StringAssert.Contains(code, "DrawingButton.ContentProperty, \"{Saved}\"");
        StringAssert.Contains(code, "DrawingButton.ContentProperty, \"}\"");

        var nested = Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile(
            "DrawingButton { width: 1; nested { width: 2; } }",
            "Generated", "Factory", Types, Properties));
        Assert.AreEqual("MXUI1001", nested.Data["Mxui.DiagnosticCode"]);
    }

    [TestMethod]
    public void DeclarationScannerKeepsNestedFallbackAndRejectsUnbalancedValues()
    {
        var code = DrawingCssCompiler.Compile(
            "DrawingButton { content: var(--missing, \"A; B: C\"); width: var(--size, var(--other, 12px)); }",
            "Generated", "Factory", Types, Properties);
        StringAssert.Contains(code, "DrawingStyleVariableReference(\"--missing\", \"A; B: C\")");
        StringAssert.Contains(code, "DrawingStyleVariableReference(\"--other\", 12d)");

        var invalid = Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile(
            "DrawingButton { width: var(--size, 12px; }", "Generated", "Factory", Types, Properties));
        Assert.AreEqual("MXUI1003", invalid.Data["Mxui.DiagnosticCode"]);
        StringAssert.Contains(invalid.Message, "Unterminated CSS declaration value");
    }

    [TestMethod]
    public void CssPropertyDiagnosticsPointToTheFailingDeclaration()
    {
        var property = Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile(
            "DrawingButton {\n width: 2;\n content: bad;\n}",
            "Generated", "Factory", Types, Properties));
        Assert.AreEqual("MXUI1003", property.Data["Mxui.DiagnosticCode"]);
        Assert.AreEqual(3, property.Data["Mxui.DiagnosticLine"]);
        Assert.AreEqual(11, property.Data["Mxui.DiagnosticColumn"]);

        var variable = Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile(
            ":root {\n --label: \"first\";\n --label: \"second\";\n}\nDrawingButton { content: var(--label); }",
            "Generated", "Factory", Types, Properties));
        Assert.AreEqual("MXUI1003", variable.Data["Mxui.DiagnosticCode"]);
        Assert.AreEqual(3, variable.Data["Mxui.DiagnosticLine"]);
        Assert.AreEqual(2, variable.Data["Mxui.DiagnosticColumn"]);
    }

    [TestMethod]
    public void LocalVariablesEmitTypedCascadeIrWithoutRuntimeCssParsing()
    {
        var code = DrawingCssCompiler.Compile(
            ":root { --caption: \"global\"; } " +
            "DrawingPanel.theme { --caption: \"parent\"; } " +
            "DrawingButton { content: var(--caption); } " +
            "DrawingButton.local { --caption: var(--other, \"local\"); }",
            "Generated", "Factory", Types, Properties);
        StringAssert.Contains(code, "DrawingStyleVariable(\"--caption\", \"global\")");
        StringAssert.Contains(code, "DrawingStyleVariable(\"--caption\", \"parent\")");
        StringAssert.Contains(code, "DrawingStyleVariableReference(\"--caption\")");
        StringAssert.Contains(code, "DrawingStyleVariableReference(\"--other\", \"local\")");
        Assert.IsFalse(code.Contains("CssCompiler.Compile", StringComparison.Ordinal));

        var invalid = Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile(
            "DrawingButton { --x: unknown; content: var(--x); }",
            "Generated", "Factory", Types, Properties));
        Assert.AreEqual("MXUI1003", invalid.Data["Mxui.DiagnosticCode"]);
    }

    [TestMethod]
    public void ResourceValuedVariablesAndFallbacksEmitStaticResourceReferences()
    {
        var code = DrawingCssCompiler.Compile(
            ":root { --caption: resource(globalCaption); } " +
            "DrawingPanel.theme { --caption: resource(localCaption); } " +
            "DrawingButton { content: var(--caption, resource(backupCaption)); }",
            "Generated", "Factory", Types, Properties);
        StringAssert.Contains(code, "DrawingStyleVariable(\"--caption\", new global::MicroSugar.Mxui.DrawControls.DrawingStyleResourceReference(\"globalCaption\"))");
        StringAssert.Contains(code, "DrawingStyleResourceReference(\"localCaption\")");
        StringAssert.Contains(code, "DrawingStyleVariableReference(\"--caption\", new global::MicroSugar.Mxui.DrawControls.DrawingStyleResourceReference(\"backupCaption\"))");

        var invalid = Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile(
            "DrawingButton { --caption: resource(); content: var(--caption); }",
            "Generated", "Factory", Types, Properties));
        Assert.AreEqual("MXUI1003", invalid.Data["Mxui.DiagnosticCode"]);
    }

    [TestMethod]
    public void RootVariableReferencesStayDynamicForLocalAndCrossSheetOverrides()
    {
        var code = DrawingCssCompiler.Compile(
            ":root { --caption: var(--brand, \"default\"); } " +
            "DrawingPanel.brand { --brand: \"local\"; } " +
            "DrawingButton { content: var(--caption); }",
            "Generated", "Factory", Types, Properties);
        StringAssert.Contains(code, "DrawingStyleVariable(\"--caption\", new global::MicroSugar.Mxui.DrawControls.DrawingStyleVariableReference(\"--brand\", \"default\"))");
        Assert.IsFalse(code.Contains("DrawingStyleVariable(\"--caption\", \"default\")", StringComparison.Ordinal));
    }

    [TestMethod]
    public void TemplatePseudoClassCompilesAsNonStateSelector()
    {
        var code = DrawingCssCompiler.Compile(
            "DrawingButton:template { content: \"part\"; } DrawingButton:pressed:template { content: \"down\"; }",
            "Generated", "Factory", Types, Properties);
        Assert.AreEqual(2, code.Split("DrawingStyleSelector.ForTemplatePart").Length - 1);
        Assert.AreEqual(1, code.Split("BindableValuePriority.StyleTrigger").Length - 1);
    }

    [TestMethod]
    public void ColorsUnitsAndConstantCalcGenerateTypedStaticValues()
    {
        var code = DrawingCssCompiler.Compile(
            ":root { --accent: #1234; --space: calc(2 * (12px + 1pt)); } " +
            "DrawingButton { foreground: var(--accent); background: #01020380; width: var(--space, 1in); } " +
            "DrawingButton:pressed { foreground: rgba(1, 2, 3, 0.5); width: 2.54cm; }",
            "Generated", "Factory", Types, Properties);
        StringAssert.Contains(code, "Color.FromArgb(68, 17, 34, 51)");
        StringAssert.Contains(code, "SolidColorBrush(global::MicroSugar.Mxui.Media.Color.FromArgb(128, 1, 2, 3))");
        StringAssert.Contains(code, "DrawingStyleVariable(\"--space\", new global::MicroSugar.Mxui.DrawControls.DrawingCssLengthValue(");
        StringAssert.Contains(code, "DrawingLength(0d, true, 26.666666666666668d, 0d, 0d)");
        StringAssert.Contains(code, "DrawingStyleVariableReference(\"--space\", 96d)");
        StringAssert.Contains(code, "Color.FromArgb(128, 1, 2, 3)");
        StringAssert.Contains(code, "DrawingElement.WidthProperty, 96d");

        void Reject(string value) => Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile(
            $"DrawingButton {{ width: {value}; }}", "Generated", "Factory", Types, Properties));
        Reject("1vmin");
        Reject("calc(50% + 2)");
        Reject("calc(1px + 2)");
        Reject("calc(1px / 0)");
        StringAssert.Contains(DrawingCssCompiler.Compile("DrawingButton {width:calc(var(--size,1px) + 2px);}","Generated","Factory",Types,Properties),"DrawingLengthExpression.Variable(\"--size\"");
        Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile(
            "DrawingButton { foreground: #xyz; }", "Generated", "Factory", Types, Properties));
    }

    [TestMethod]
    public void CssExpressionDiagnosticsPointInsideValueAndSelector()
    {
        var expression = Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile(
            "DrawingButton {\n  width: calc(1px + 2);\n}",
            "Generated", "Factory", Types, Properties));
        Assert.AreEqual("MXUI1003", expression.Data["Mxui.DiagnosticCode"]);
        Assert.AreEqual(2, expression.Data["Mxui.DiagnosticLine"]);
        Assert.IsGreaterThan(10, (int)expression.Data["Mxui.DiagnosticColumn"]!);

        var color = Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile(
            "DrawingButton { foreground: #12xz; }", "Generated", "Factory", Types, Properties));
        Assert.AreEqual("MXUI1003", color.Data["Mxui.DiagnosticCode"]);
        Assert.IsGreaterThan(29, (int)color.Data["Mxui.DiagnosticColumn"]!);

        var selector = Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile(
            "DrawingButton, Missing { width: 1; }", "Generated", "Factory", Types, Properties));
        Assert.AreEqual("MXUI1002", selector.Data["Mxui.DiagnosticCode"]);
        Assert.AreEqual(16, selector.Data["Mxui.DiagnosticColumn"]);

        var root = Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile(
            ":root {\n  --size: calc(2px + 1);\n} DrawingButton { width: var(--size); }",
            "Generated", "Factory", Types, Properties));
        Assert.AreEqual("MXUI1003", root.Data["Mxui.DiagnosticCode"]);
        Assert.AreEqual(2, root.Data["Mxui.DiagnosticLine"]);
        Assert.IsGreaterThan(11, (int)root.Data["Mxui.DiagnosticColumn"]!);
    }

    [TestMethod]
    public void ResourceReferenceGeneratesSharedDynamicStyleValue()
    {
        var code = DrawingCssCompiler.Compile(
            "DrawingButton { content: resource(caption); }", "Generated", "Factory", Types, Properties);
        StringAssert.Contains(code, "DrawingStyleResourceReference(\"caption\")");
        Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile(
            "DrawingButton { content: resource(); }", "Generated", "Factory", Types, Properties));
    }
}
