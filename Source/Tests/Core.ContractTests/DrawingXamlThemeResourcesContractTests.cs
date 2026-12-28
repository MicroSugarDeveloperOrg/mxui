using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Typography;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingXamlThemeResourcesContractTests
{
    private static readonly IReadOnlyDictionary<string, DrawingXamlObjectSymbol> Objects =
        new Dictionary<string, DrawingXamlObjectSymbol>
        { ["DrawingScene"] = new("global::MicroSugar.Mxui.DrawControls.DrawingScene", DrawingXamlContentKind.Children, []) };
    private static readonly IReadOnlyDictionary<string, DrawingCssPropertySymbol> Properties =
        new Dictionary<string, DrawingCssPropertySymbol>();

    [TestMethod]
    public void ThemeDictionariesAndTypedTokensGenerateStaticResourceAssignments()
    {
        var generated = DrawingXamlObjectCompiler.Compile("""
            <DrawingScene xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingScene.Resources>
                <FontFamily x:Key="body-font">system</FontFamily>
                <ThemeDictionary Variant="light">
                  <Brush x:Key="surface">#ffffff</Brush>
                  <Color x:Key="text">#111111</Color>
                </ThemeDictionary>
                <ThemeDictionary Variant="dark">
                  <Brush x:Key="surface">#111111</Brush>
                </ThemeDictionary>
              </DrawingScene.Resources>
            </DrawingScene>
            """, "Generated", "ThemeResources", Objects, Properties);
        StringAssert.Contains(generated, "FontFamily.System");
        StringAssert.Contains(generated, "ThemeDictionaries.Add(\"light\"");
        StringAssert.Contains(generated, "ThemeDictionaries.Add(\"dark\"");
        StringAssert.Contains(generated, "SolidColorBrush");
    }

    [TestMethod]
    public void DuplicateVariantsAndInvalidThemedEntriesFailAtBuildTime()
    {
        const string start = "<DrawingScene xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><DrawingScene.Resources>";
        const string end = "</DrawingScene.Resources></DrawingScene>";
        var duplicate = start + "<ThemeDictionary Variant=\"dark\"/><ThemeDictionary Variant=\"dark\"/>" + end;
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            duplicate, "Generated", "Duplicate", Objects, Properties));
        var badValue = start + "<ThemeDictionary Variant=\"dark\"><Color x:Key=\"text\">not-a-color</Color></ThemeDictionary>" + end;
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            badValue, "Generated", "BadColor", Objects, Properties));
    }

    [TestMethod]
    public void GeneratedSampleResourcesSwitchWithThemeAndPreserveEditor()
    {
        using var scene = RenderSampleScene.Create();
        using var island = new DrawingPanel();
        using var box = new DrawingTextBox { Text = "keep me" };
        using var button = new DrawingButton { Content = "Theme button" };
        // The sample deliberately leaves buttons without a body-font CSS setter.
        // Bind explicitly so this test covers resource updates, not product appearance.
        button.SetDynamicResource(DrawingElement.FontFamilyProperty, "body-font");
        island.Children.Add(box);
        scene.Children.Add(island);
        scene.Children.Add(button);
        using var styles = RenderSampleAppearance.Create().AttachScope(scene);
        using var theme = new DrawingThemeSession(scene, preference: DrawingThemePreference.Light);

        Assert.AreEqual(new SolidColorBrush(Color.FromArgb(255, 25, 35, 48)), box.Foreground);
        Assert.AreEqual(FontFamily.System, box.FontFamily);
        Assert.AreEqual(FontFamily.System, button.FontFamily);
        island.ThemeVariant = DrawingThemeVariants.Dark;
        Assert.AreEqual(new SolidColorBrush(Color.FromArgb(255, 235, 241, 248)), box.Foreground);
        island.ClearValue(DrawingElement.ThemeVariantProperty);
        Assert.AreEqual(new SolidColorBrush(Color.FromArgb(255, 25, 35, 48)), box.Foreground);
        theme.Preference = DrawingThemePreference.Dark;
        Assert.AreEqual(new SolidColorBrush(Color.FromArgb(255, 235, 241, 248)), box.Foreground);
        Assert.AreEqual("keep me", box.Text);
        scene.Resources["body-font"] = FontFamily.Installed("Example Sans");
        Assert.AreEqual("Example Sans", box.TextStyle.FontFamily);
        Assert.AreEqual("Example Sans", button.FontFamily.FirstInstalledName);
    }
}
