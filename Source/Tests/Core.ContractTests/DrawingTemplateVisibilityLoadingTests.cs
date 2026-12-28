using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Drawing.Css.Compiler;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DrawingTemplateVisibilityLoadingTests
{
    [TestMethod]
    public void OptInHiddenTemplateWaitsForVisibleMeasurementAndReadsLatestOwnerValues()
    {
        using var owner = new DrawingButton { Theme = null, IsVisible = false, Width = 17 };
        var builds = 0;
        owner.Template = new DrawingControlTemplate(_ => { builds++; return new DrawingBorder { Theme = null }; },
            c => c.Bind((DrawingElement)c.Root, DrawingElement.WidthProperty, DrawingElement.WidthProperty))
            { DeferUntilVisible = true };
        owner.Measure(100, 100); Assert.AreEqual(0, builds); Assert.IsNull(owner.TemplateRoot);
        owner.Width = 29; owner.IsVisible = true; owner.Measure(100, 100);
        Assert.AreEqual(1, builds); Assert.AreEqual(29d, ((DrawingElement)owner.TemplateRoot!).Width);
        var root = owner.TemplateRoot;
        owner.IsVisible = false; owner.Measure(100, 100);
        owner.IsVisible = true; owner.Measure(100, 100);
        Assert.AreSame(root, owner.TemplateRoot); Assert.AreEqual(1, builds);
        owner.Width = 31; Assert.AreEqual(31d, ((DrawingElement)root).Width);
    }

    [TestMethod]
    public void ExplicitApplyAndLiveReplacementRemainSynchronousWhileHidden()
    {
        using var owner = new DrawingButton { Theme = null, IsVisible = false };
        var builds = 0;
        DrawingControlTemplate Template() => new(_ => { builds++; return new DrawingBorder { Theme = null }; })
            { DeferUntilVisible = true };
        owner.Template = Template(); Assert.AreEqual(0, builds);
        Assert.IsTrue(owner.ApplyTemplate()); Assert.AreEqual(1, builds);
        var old = owner.TemplateRoot!;
        owner.Template = Template(); Assert.AreEqual(2, builds);
        Assert.IsTrue(old.IsDisposed); Assert.AreNotSame(old, owner.TemplateRoot);
        Assert.IsTrue(owner.ReapplyTemplate()); Assert.AreEqual(3, builds);
    }

    [TestMethod]
    public void ExistingEagerTemplatesStillBuildWhileHidden()
    {
        using var owner = new DrawingButton { Theme = null, IsVisible = false };
        owner.Template = new DrawingControlTemplate(_ => new DrawingBorder { Theme = null });
        Assert.IsNotNull(owner.TemplateRoot);
    }

    [TestMethod]
    public void FinalHiddenStateCancelsColdRealizationButDisposalNeverInvokesTheFactory()
    {
        var builds = 0; var owner = new DrawingButton { Theme = null };
        using (DrawingStyles.BeginUpdate())
        {
            owner.Template = new DrawingControlTemplate(_ => { builds++; return new DrawingBorder { Theme = null }; })
                { DeferUntilVisible = true };
            owner.IsVisible = false;
        }
        Assert.AreEqual(0, builds); owner.Dispose(); Assert.AreEqual(0, builds);
    }

    [TestMethod]
    public void ResourceScopedWrappersKeepTheLoadingPolicyAndUseFreshInstances()
    {
        var template = new DrawingControlTemplate(_ => new DrawingBorder { Theme = null })
            { DeferUntilVisible = true };
        var scoped = template.WithResources(new DrawingResourceDictionary { ["width"] = 17d });
        Assert.IsTrue(scoped.DeferUntilVisible);
        using var first = new DrawingButton { Theme = null, IsVisible = false, Template = scoped };
        using var second = new DrawingButton { Theme = null, IsVisible = false, Template = scoped };
        first.ApplyTemplate(); second.ApplyTemplate();
        Assert.AreNotSame(first.TemplateRoot, second.TemplateRoot);
        Assert.AreNotSame(first.TemplateNameScope, second.TemplateNameScope);
    }

    [TestMethod]
    public void HiddenInputActionGlyphsInitializeTheirCurrentStateOnFirstShow()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        using var box = new DrawingTextBox { Text = "keep" };
        scene.Children.Add(box); scene.OnLoaded(); box.Measure(400, 100);
        var clear = box.TemplateNameScope!.Get<DrawingButton>("PART_ClearButton");
        var reveal = box.TemplateNameScope.Get<DrawingButton>("PART_RevealButton");
        Assert.IsFalse(clear.IsVisible); Assert.IsFalse(reveal.IsVisible);
        Assert.IsNull(clear.TemplateRoot); Assert.IsNull(reveal.TemplateRoot);
        InputAssist.SetAllowClear(box, true); box.Measure(400, 100);
        Assert.IsTrue(clear.IsVisible);
        Assert.IsInstanceOfType<AntDesignInputGlyph>(clear.TemplateRoot);
        Assert.IsNotNull(((AntDesignInputGlyph)clear.TemplateRoot!).Foreground);
        box.IsPassword = true; box.IsPasswordRevealed = true; box.Measure(400, 100);
        Assert.IsTrue(reveal.IsVisible);
        Assert.IsTrue(((AntDesignInputGlyph)reveal.TemplateRoot!).IsRevealed);
        var glyph = reveal.TemplateRoot;
        box.IsPassword = false; box.Measure(400, 100);
        box.IsPassword = true; box.Measure(400, 100);
        Assert.AreSame(glyph, reveal.TemplateRoot);
    }

    [TestMethod]
    public void CompilerEmitsOptInAndRejectsInvalidLoadingDeclarations()
    {
        const string xml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             TargetType="DrawingButton" DeferUntilVisible="True">
              <d:DrawingPanel />
            </ControlTemplate>
            """;
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton", DrawingXamlContentKind.None, []),
            ["DrawingPanel"] = new("global::MicroSugar.Mxui.DrawControls.DrawingPanel", DrawingXamlContentKind.Children, [])
        };
        var properties = new Dictionary<string, DrawingCssPropertySymbol>();
        string Compile(string text) => DrawingXamlTemplateCompiler.Compile(text, "Generated", "VisibleTemplate", objects, properties);
        StringAssert.Contains(Compile(xml), "DeferUntilVisible = true");
        Assert.IsFalse(Compile(xml.Replace("True", "False")).Contains("DeferUntilVisible = true"));
        Assert.ThrowsExactly<FormatException>(() => Compile(xml.Replace("True", "Sometimes")));
        Assert.ThrowsExactly<FormatException>(() => Compile(xml.Replace("DeferUntilVisible", "UnknownPolicy")));
    }
}
