using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingResourceIncludeContractTests
{
    private static readonly Dictionary<string, DrawingXamlObjectSymbol> Objects = new()
    {
        ["DrawingScene"] = new("global::MicroSugar.Mxui.DrawControls.DrawingScene", DrawingXamlContentKind.Children, []),
        ["DrawingUserControl"] = new("global::MicroSugar.Mxui.DrawControls.DrawingUserControl", DrawingXamlContentKind.Children, []),
        ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton", DrawingXamlContentKind.None, ["Background"])
    };
    private static readonly Dictionary<string, DrawingCssPropertySymbol> Properties = new()
    { ["Background"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.BackgroundProperty", DrawingCssValueKind.Brush) };
    private const string Xaml = """
        <DrawingScene xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <DrawingScene.Resources><ResourceDictionary>
            <ResourceDictionary.MergedDictionaries><ResourceInclude Source="Assets/Colors.mxaml" /></ResourceDictionary.MergedDictionaries>
            <ResourceDictionary.ThemeDictionaries>
              <ResourceDictionary x:Key="Default"><Brush x:Key="fallback">Green</Brush></ResourceDictionary>
              <ResourceDictionary x:Key="Dark"><Brush x:Key="accent">Black</Brush></ResourceDictionary>
            </ResourceDictionary.ThemeDictionaries>
          </ResourceDictionary></DrawingScene.Resources>
          <DrawingButton Background="{StaticResource accent}" />
        </DrawingScene>
        """;

    [TestMethod]
    public void RecursiveIncludesResolveAgainstTheirContainingFile()
    {
        var visited = new List<string>();
        DrawingXamlObjectCompiler.Compile(Xaml, "Example", "Scene", Objects, Properties,
            sourcePath: Path.GetFullPath("Views/Scene.mxaml"), readSource: path =>
            {
                visited.Add(path);
                return Path.GetFileName(path) == "Colors.mxaml"
                    ? "<ResourceDictionary><ResourceDictionary.MergedDictionaries><ResourceInclude Source=\"../Shared/Tokens.mxaml\"/></ResourceDictionary.MergedDictionaries></ResourceDictionary>"
                    : "<ResourceDictionary xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><Brush x:Key=\"accent\">Red</Brush></ResourceDictionary>";
            });
        Assert.IsTrue(visited.Contains(Path.GetFullPath("Views/Assets/Colors.mxaml")));
        Assert.IsTrue(visited.Contains(Path.GetFullPath("Views/Shared/Tokens.mxaml")));
    }

    [TestMethod]
    public void GeneratedSamplePageReleasesIncludesWithoutRemovingUserDictionaries()
    {
        using var page = new MicroSugar.Mxui.RenderSample.RenderSampleDrawingUserControl();
        var user = new DrawingResourceDictionary { ["user"] = Brushes.Red };
        page.Resources.MergedDictionaries.Add(user);
        Assert.IsTrue(page.Resources.MergedDictionaries.Count > 1);
        page.Dispose();
        Assert.AreEqual(1, page.Resources.MergedDictionaries.Count);
        Assert.AreSame(user, page.Resources.MergedDictionaries[0]);
    }

    [TestMethod]
    public void ThemeVariantDictionariesCanContainInlineControlThemes()
    {
        var xaml = Xaml.Replace("<Brush x:Key=\"accent\">Black</Brush>", "<ControlTheme x:Key=\"{x:Type DrawingButton}\" TargetType=\"DrawingButton\"><Setter Property=\"Background\" Value=\"Black\"/></ControlTheme>");
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Example", "Scene", Objects, Properties,
            sourcePath: Path.GetFullPath("Scene.mxaml"), readSource: _ => "<ResourceDictionary xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><Brush x:Key=\"accent\">Red</Brush></ResourceDictionary>");
        StringAssert.Contains(generated, "typeof(global::MicroSugar.Mxui.DrawControls.DrawingButton)");
        StringAssert.Contains(generated, "ThemeDictionaries.Add(\"dark\"");
    }

    [TestMethod]
    public void GeneratedLeaseOwnerDisposalKeepsUnrelatedMergedResources()
    {
        using var scene = new DrawingScene(null);
        var unrelated = new DrawingResourceDictionary { ["keep"] = Brushes.Red };
        var generated = new DrawingResourceDictionary { ["generated"] = Brushes.Blue };
        scene.Resources.MergedDictionaries.Add(unrelated);
        using var lease = DrawingTree.AttachGeneratedResourceDictionary(scene, generated);
        scene.Dispose();
        Assert.IsTrue(scene.Resources.MergedDictionaries.Contains(unrelated));
        Assert.IsFalse(scene.Resources.MergedDictionaries.Contains(generated));
    }

    [TestMethod]
    public void IncludesShareAssetCompilerAndExposeTypedStaticResources()
    {
        var visited = new List<string>();
        var code = DrawingXamlObjectCompiler.Compile(Xaml, "Example", "Scene", Objects, Properties,
            sourcePath: Path.GetFullPath("Views/Scene.mxaml"), readSource: path =>
            {
                visited.Add(path);
                return "<ResourceDictionary xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><Brush x:Key=\"accent\">Red</Brush></ResourceDictionary>";
            });
        Assert.IsTrue(visited.All(p => p == Path.GetFullPath("Views/Assets/Colors.mxaml")));
        StringAssert.Contains(code, "AttachGeneratedResourceDictionary");
        StringAssert.Contains(code, "SetStaticResource");
        StringAssert.Contains(code, "ThemeDictionaries.Add(\"default\"");
        StringAssert.Contains(code, "ThemeDictionaries.Add(\"dark\"");
    }

    [TestMethod]
    public void IncludesRejectCyclesAndDuplicateOrMalformedVariants()
    {
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(Xaml, "Example", "Scene", Objects, Properties,
            sourcePath: Path.GetFullPath("Views/Scene.mxaml"), readSource: _ =>
                "<ResourceDictionary><ResourceDictionary.MergedDictionaries><ResourceInclude Source=\"Colors.mxaml\"/></ResourceDictionary.MergedDictionaries></ResourceDictionary>"));
        foreach (var malformed in new[] { Xaml.Replace("x:Key=\"Dark\"", "x:Key=\"Default\""), Xaml.Replace("x:Key=\"Dark\"", "Variant=\"Dark\"") })
            Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(malformed, "Example", "Scene", Objects, Properties,
                sourcePath: Path.GetFullPath("Scene.mxaml"), readSource: _ => "<ResourceDictionary/>"));
    }

    [TestMethod]
    public void GeneratedDrawingPageRollsBackAndDisposesItsRootDictionaryLeases()
    {
        var page = Xaml.Replace("DrawingScene", "DrawingUserControl").Replace("<DrawingUserControl xmlns=", "<DrawingUserControl x:Class=\"Example.Page\" xmlns=");
        var code = DrawingXamlObjectCompiler.CompilePage(page, "Example", "Page", Objects, Properties,
            sourcePath: Path.GetFullPath("Page.mxaml"), readSource: _ => "<ResourceDictionary xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><Brush x:Key=\"accent\">Red</Brush></ResourceDictionary>");
        StringAssert.Contains(code, "_generatedResourceLeases.Add(");
        Assert.IsTrue(code.Split("foreach (var lease in _generatedResourceLeases)").Length >= 3);
    }

    [TestMethod]
    public void DefaultDictionaryUpdatesDynamicResourcesAndGeneratedLeaseIsRevocable()
    {
        using var scene = new DrawingScene(null);
        using var button = new DrawingButton(); scene.Children.Add(button);
        var dictionary = new DrawingResourceDictionary();
        dictionary.ThemeDictionaries["default"] = new DrawingResourceDictionary { ["accent"] = Brushes.Red };
        dictionary.ThemeDictionaries["dark"] = new DrawingResourceDictionary { ["accent"] = Brushes.Black };
        button.SetDynamicResource(DrawingElement.BackgroundProperty, "accent");
        using var lease = DrawingTree.AttachGeneratedResourceDictionary(scene, dictionary);
        Assert.AreEqual(Brushes.Red, button.Background);
        dictionary.ThemeDictionaries["default"]["accent"] = Brushes.Green;
        Assert.AreEqual(Brushes.Green, button.Background);
        scene.ThemeVariant = "dark"; Assert.AreEqual(Brushes.Black, button.Background);
        scene.ThemeVariant = "custom"; Assert.AreEqual(Brushes.Green, button.Background);
        lease.Dispose(); Assert.IsNull(button.Background);
        dictionary.ThemeDictionaries["default"]["accent"] = Brushes.Gold; Assert.IsNull(button.Background);
        Assert.AreEqual(0, scene.Resources.MergedDictionaries.Count);
    }
}
