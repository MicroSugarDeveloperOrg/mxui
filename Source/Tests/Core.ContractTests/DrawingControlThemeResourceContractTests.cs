using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingControlThemeResourceContractTests
{
    [TestMethod]
    public void ClearingExplicitNullThemeResumesLatestImplicitResourceLookup()
    {
        using var scene = new DrawingScene(null);
        using var button = new DrawingButton { Theme = null };
        scene.Children.Add(button);
        scene.Resources[typeof(DrawingButton)] = Theme(Brushes.Red);
        Assert.IsNull(button.Template);
        scene.Resources[typeof(DrawingButton)] = Theme(Brushes.Blue);
        button.ClearValue(DrawingControl.ThemeProperty);
        Assert.AreEqual(Brushes.Blue, button.Background);
        scene.Resources[typeof(DrawingButton)] = Theme(Brushes.Green);
        Assert.AreEqual(Brushes.Green, button.Background);
    }

    private static DrawingControlTheme Theme(Brush brush, DrawingControlTheme? basedOn = null)
        => new(typeof(DrawingButton), new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.Any, [
                new DrawingStyleSetter(DrawingElement.BackgroundProperty, new DrawingStyleResourceReference("accent"))])]),
            new DrawingControlTemplate(_ => new DrawingPanel(), c => c.BindResource(
                (DrawingElement)c.Root, DrawingElement.BackgroundProperty, "accent")), basedOn,
            new DrawingResourceDictionary { ["accent"] = brush });

    [TestMethod]
    public void FailingThemeConstructionRollsBackItsResourceScopeAndKeepsOldTemplate()
    {
        using var scene = new DrawingScene(null);
        using var button = new DrawingButton(); scene.Children.Add(button);
        var theme = Theme(Brushes.Red);
        button.Theme = theme;
        var oldRoot = button.TemplateRoot;
        var bad = new DrawingControlTheme(typeof(DrawingButton), template: new DrawingControlTemplate(
            _ => throw new InvalidOperationException("factory failed")), resources: new DrawingResourceDictionary { ["accent"] = Brushes.Blue });
        Assert.ThrowsExactly<InvalidOperationException>(() => button.Theme = bad);
        Assert.AreSame(oldRoot, button.TemplateRoot);
        Assert.AreEqual(1, button.Resources.MergedDictionaries.Count);
        Assert.AreEqual(Brushes.Red, button.Background);
        button.Theme = theme;
        theme.Resources["accent"] = Brushes.Green;
        Assert.AreEqual(Brushes.Green, button.Background);
    }

    [TestMethod]
    public void DefaultLightVariantAndSharedThemeResourcesKeepPerControlLocalOverrides()
    {
        using var scene = new DrawingScene(null);
        using var first = new DrawingButton(); using var second = new DrawingButton();
        scene.Children.Add(first); scene.Children.Add(second);
        var theme = Theme(Brushes.Blue);
        theme.Resources.ThemeDictionaries["light"] = new DrawingResourceDictionary { ["accent"] = Brushes.Red };
        scene.Resources.ThemeDictionaries["light"] = new DrawingResourceDictionary { [typeof(DrawingButton)] = theme };
        Assert.AreEqual(Brushes.Red, first.Background); Assert.AreEqual(Brushes.Red, second.Background);
        first.Resources["accent"] = Brushes.Green;
        Assert.AreEqual(Brushes.Green, first.Background); Assert.AreEqual(Brushes.Red, second.Background);
        theme.Resources.ThemeDictionaries["light"]["accent"] = Brushes.Gold;
        Assert.AreEqual(Brushes.Green, first.Background); Assert.AreEqual(Brushes.Gold, second.Background);
        first.Dispose();
        theme.Resources.ThemeDictionaries["light"]["accent"] = Brushes.Black;
        Assert.AreEqual(Brushes.Black, second.Background);
    }

    [TestMethod]
    public void ThemeResourcesOverrideAncestorsButLocalResourcesWinAndReplacementUnsubscribes()
    {
        using var scene = new DrawingScene(null);
        using var button = new DrawingButton(); scene.Children.Add(button);
        scene.Resources["accent"] = Brushes.Gold;
        var first = Theme(Brushes.Blue);
        scene.Resources[typeof(DrawingButton)] = first;
        Assert.AreEqual(Brushes.Blue, button.Background);
        Assert.AreEqual(Brushes.Blue, ((DrawingElement)button.TemplateRoot!).Background);
        first.Resources["accent"] = Brushes.Red;
        Assert.AreEqual(Brushes.Red, button.Background);
        Assert.AreEqual(Brushes.Red, ((DrawingElement)button.TemplateRoot!).Background);
        var local = new DrawingResourceDictionary { ["accent"] = Brushes.Green };
        button.Resources.MergedDictionaries.Add(local);
        Assert.AreEqual(Brushes.Green, button.Background);
        button.Resources.MergedDictionaries.Remove(local);
        var second = Theme(Brushes.Black);
        button.Theme = second;
        first.Resources["accent"] = Brushes.White;
        Assert.AreEqual(Brushes.Black, button.Background);
        button.Theme = null;
        Assert.IsTrue(button.TryFindResource("accent", out var value));
        Assert.AreEqual(Brushes.Gold, value);
        Assert.AreEqual(0, button.Resources.MergedDictionaries.Count);
    }

    [TestMethod]
    public void BasedOnResourcesFallbackAndThemePrivateTypeKeysDoNotReselectOwner()
    {
        using var scene = new DrawingScene(null);
        using var button = new DrawingButton(); scene.Children.Add(button);
        var baseTheme = Theme(Brushes.Red);
        var derived = new DrawingControlTheme(typeof(DrawingButton), basedOn: baseTheme);
        derived.Resources[typeof(DrawingButton)] = Theme(Brushes.Gold);
        scene.Resources[typeof(DrawingButton)] = derived;
        Assert.AreEqual(Brushes.Red, button.Background);
        baseTheme.Resources["accent"] = Brushes.Blue;
        Assert.AreEqual(Brushes.Blue, button.Background);
        derived.Resources["accent"] = Brushes.Green;
        Assert.AreEqual(Brushes.Green, button.Background);
        derived.Resources.Remove("accent");
        Assert.AreEqual(Brushes.Blue, button.Background);
        scene.Resources.Remove(typeof(DrawingButton));
        Assert.IsNull(button.Background); Assert.IsNull(button.TemplateRoot);
    }

    [TestMethod]
    public void GeneratedDrawingPageUsesInlineThemeResourcesAndTemplate()
    {
        using var page = new MicroSugar.Mxui.RenderSample.RenderSampleDrawingUserControl();
        var button = page.PageButton;
        Assert.AreEqual(new Thickness(2d), button.BorderThickness);
        Assert.IsNotNull(button.BorderBrush);
        Assert.AreSame(button.TemplateRoot, button.TemplateNameScope!.Find("PART_Chrome"));
        page.ThemeVariant = "dark";
        Assert.AreEqual(new SolidColorBrush(Color.FromArgb(255, 0x43, 0x77, 0xa8)), button.BorderBrush);
    }
}
