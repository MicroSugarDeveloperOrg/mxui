using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class DrawingThemeVariantLookupWorkTests
{
    private static DrawingControlTheme Theme(double width) => new(typeof(DrawingButton), new DrawingStyleSheet([
        new DrawingStyleRule(DrawingStyleSelector.Any, [new(DrawingElement.WidthProperty, width)])]));

    [TestMethod]
    public void ReturningToAVariantReusesLookupUntilResourcesOrAncestryChange()
    {
        using var parent = new DrawingPanel { Theme = null, ThemeVariant = "light" };
        var light = new DrawingResourceDictionary(); light[typeof(DrawingButton)] = Theme(17);
        var dark = new DrawingResourceDictionary(); dark[typeof(DrawingButton)] = Theme(29);
        parent.Resources.ThemeDictionaries["light"] = light; parent.Resources.ThemeDictionaries["dark"] = dark;
        using var button = new DrawingButton(); parent.Children.Add(button);
        var lookups = 0; using var observer = RenderPerformanceDiagnostics.Subscribe(sample =>
        { if (sample.Stage == "Styles.Theme.Lookup") lookups++; });
        parent.ThemeVariant = "dark"; Assert.AreEqual(29d, button.Width);
        var coldLookups = lookups;
        parent.ThemeVariant = "light"; Assert.AreEqual(17d, button.Width);
        parent.ThemeVariant = "dark"; Assert.AreEqual(29d, button.Width);
        Assert.AreEqual(coldLookups, lookups, "Returning variants reuse only their implicit theme lookup, not styled values.");
        dark[typeof(DrawingButton)] = Theme(31); Assert.AreEqual(31d, button.Width);
        parent.ThemeVariant = "light"; Assert.AreEqual(17d, button.Width);
        dark[typeof(DrawingButton)] = Theme(41);
        parent.ThemeVariant = "dark"; Assert.AreEqual(41d, button.Width);
        using var other = new DrawingPanel { Theme = null, ThemeVariant = "dark" };
        other.Resources[typeof(DrawingButton)] = Theme(43);
        parent.Children.Remove(button); other.Children.Add(button); Assert.AreEqual(43d, button.Width);
        other.ThemeVariant = "light"; Assert.AreEqual(43d, button.Width);
        other.ThemeVariant = "dark"; Assert.AreEqual(43d, button.Width);
    }

    [TestMethod]
    public void MissingVariantEntriesAndExplicitThemesDoNotRetainStaleResults()
    {
        using var parent = new DrawingPanel { Theme = null, ThemeVariant = "light" };
        using var button = new DrawingButton(); parent.Children.Add(button);
        parent.ThemeVariant = "dark"; parent.ThemeVariant = "light";
        parent.Resources[typeof(DrawingButton)] = Theme(19); Assert.AreEqual(19d, button.Width);
        parent.ThemeVariant = "dark"; Assert.AreEqual(19d, button.Width);
        button.Theme = Theme(37); parent.ThemeVariant = "light"; Assert.AreEqual(37d, button.Width);
        button.ClearValue(DrawingControl.ThemeProperty); Assert.AreEqual(19d, button.Width);
        parent.Resources.Remove(typeof(DrawingButton)); parent.ThemeVariant = "dark";
        Assert.IsTrue(double.IsNaN(button.Width));
    }
}
