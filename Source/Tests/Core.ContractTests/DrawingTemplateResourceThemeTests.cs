using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using Styles = MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTemplateResourceThemeTests
{
    [TestMethod]
    public void DetachedTemplatesKeepMergedDeclarationResourcesAndReleaseOnlyTheirOwnScopes()
    {
        var declaration = new DrawingResourceDictionary { ["ink"] = Brushes.Red };
        declaration.ThemeDictionaries[ThemeVariant.Dark.Key] = new() { ["ink"] = Brushes.Blue };
        var template = new DrawingControlTemplate(_ => new DrawingTextBlock { Theme = null }, context =>
        {
            context.SetResource((DrawingTextBlock)context.Root, DrawingTextBlock.ForegroundProperty, "ink");
            context.BindResource((DrawingTextBlock)context.Root, DrawingElement.BackgroundProperty, "ink");
        }).WithResources(declaration);
        using var first = new DrawingContentControl { Theme = null, RequestedThemeVariant = ThemeVariant.Dark, Template = template };
        using var second = new DrawingContentControl { Theme = null, RequestedThemeVariant = ThemeVariant.Light, Template = template };
        var dark = (DrawingTextBlock)first.TemplateRoot!; var light = (DrawingTextBlock)second.TemplateRoot!;
        Assert.AreNotSame(dark, light); Assert.AreSame(Brushes.Blue, dark.Foreground); Assert.AreSame(Brushes.Red, light.Foreground);
        declaration["ink"] = Brushes.Gold;
        Assert.AreSame(Brushes.Red, light.Foreground, "Static lookup remains a snapshot.");
        Assert.AreSame(Brushes.Gold, light.Background);
        first.Template = null;
        Assert.IsTrue(dark.IsDisposed); Assert.AreEqual(0, dark.Resources.MergedDictionaries.Count);
        Assert.IsFalse(light.IsDisposed); Assert.AreSame(Brushes.Gold, declaration["ink"]);
        second.RequestedThemeVariant = ThemeVariant.Dark; Assert.AreSame(Brushes.Blue, light.Background);
    }

    [TestMethod]
    public void StandaloneAntDesignInputTemplateContainsItsClearAndRevealGlyphs()
    {
        using var input = new DrawingTextBox { Theme = null, Template = MicroSugar.Mxui.Tests.ThemeParts.Template(Styles.DrawingTextBoxResources.Create(), typeof(DrawingTextBox)) };
        var clear = input.TemplateNameScope!.Get<DrawingButton>("PART_ClearButton");
        var reveal = input.TemplateNameScope.Get<DrawingButton>("PART_RevealButton");
        // Hidden action decorations opt in to lazy loading. Explicit access
        // through ApplyTemplate must still resolve their declaration resources.
        clear.ApplyTemplate(); reveal.ApplyTemplate();
        Assert.IsInstanceOfType<Styles.AntDesignInputGlyph>(clear.TemplateRoot);
        Assert.IsInstanceOfType<Styles.AntDesignInputGlyph>(reveal.TemplateRoot);
        var root = input.TemplateRoot!; input.Template = null;
        Assert.IsTrue(root.IsDisposed); Assert.IsTrue(clear.IsDisposed); Assert.IsTrue(reveal.IsDisposed);
    }

    [TestMethod]
    public void TemplateResourcesFollowInheritedAndLocalVariantsWithoutOverwritingLocalValues()
    {
        using var parent=new DrawingPanel{RequestedThemeVariant=ThemeVariant.Light};
        using var owner=new DrawingContentControl();parent.Children.Add(owner);
        owner.Resources["ink"]=Brushes.Black;
        owner.Resources.ThemeDictionaries[ThemeVariant.Dark.Key]=new DrawingResourceDictionary{["ink"]=Brushes.White};
        owner.Template=new DrawingControlTemplate(_=>new DrawingTextBlock{Text="caption"},context=>context.BindResource((DrawingTextBlock)context.Root,DrawingTextBlock.ForegroundProperty,"ink"));
        var text=(DrawingTextBlock)owner.TemplateRoot!;Assert.AreSame(Brushes.Black,text.Foreground);
        parent.RequestedThemeVariant=ThemeVariant.Dark;Assert.AreSame(Brushes.White,text.Foreground);
        text.Foreground=Brushes.Green;parent.RequestedThemeVariant=ThemeVariant.Light;Assert.AreSame(Brushes.Green,text.Foreground);
        text.ClearValue(DrawingTextBlock.ForegroundProperty);Assert.AreSame(Brushes.Black,text.Foreground);
        text.RequestedThemeVariant=ThemeVariant.Dark;Assert.AreSame(Brushes.White,text.Foreground);
        owner.Template=new DrawingControlTemplate(_=>new DrawingBorder());Assert.IsTrue(text.IsDisposed);
        parent.RequestedThemeVariant=ThemeVariant.Dark;owner.Resources["ink"]=Brushes.Red;
    }
}
