using System.Xml.Linq;
using MicroSugar.Mxui.Drawing.Css.Compiler;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class MxuiResourceAssetContractTests
{
    private sealed class Assets : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "mxui-assets-" + Guid.NewGuid().ToString("N"));
        public string Index => Path.Combine(Root, "Library.mxuiassets.json");
        public Assets() => Directory.CreateDirectory(Root);
        public void Write(string path, string source)
        {
            var full = Path.Combine(Root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, source);
        }
        public void Export() => MxuiResourceAssets.Export("Library", Root, Index,
            Directory.EnumerateFiles(Root, "*.mxaml", SearchOption.AllDirectories)
                .Concat(Directory.EnumerateFiles(Root, "*.mxcss", SearchOption.AllDirectories)));
        public void Dispose() => Directory.Delete(Root, recursive: true);
    }

    private static string CompileResources(string uri)
        => ApplicationXamlCompiler.CompileAsset(XDocument.Parse($"""
            <ResourceDictionary><ResourceDictionary.MergedDictionaries>
              <ResourceInclude Source="{uri}"/>
            </ResourceDictionary.MergedDictionaries></ResourceDictionary>
            """), "Example", "Resources", new Dictionary<string, string>(),
            new Dictionary<string, DrawingXamlObjectSymbol>(), new Dictionary<string, DrawingCssPropertySymbol>(),
            new Dictionary<string, DrawingXamlFactoryResourceSymbol>(), new Dictionary<string, DrawingXamlStaticMemberSymbol>(),
            Path.GetFullPath("App.mxaml"), MxuiResourceAssets.Read, resources: true);

    [TestMethod]
    public void ExportedContentsDoNotRequireLibrarySourcesAtConsumptionTime()
    {
        using var fixture = new Assets();
        fixture.Write("Assets/Palette.mxaml", "<ResourceDictionary><ResourceDictionary.MergedDictionaries><ResourceInclude Source=\"Nested/Tokens.mxaml\"/></ResourceDictionary.MergedDictionaries></ResourceDictionary>");
        fixture.Write("Assets/Nested/Tokens.mxaml", "<ResourceDictionary xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><Brush x:Key=\"accent\">Red</Brush></ResourceDictionary>");
        fixture.Export();
        File.Delete(Path.Combine(fixture.Root, "Assets/Palette.mxaml"));
        File.Delete(Path.Combine(fixture.Root, "Assets/Nested/Tokens.mxaml"));
        using var scope = new MxuiResourceAssets([fixture.Index]).Enter();
        var code = CompileResources("mxuires://Library/Assets/Palette.mxaml");
        StringAssert.Contains(code, "accent");
        Assert.IsFalse(code.Contains("mxuires://", StringComparison.Ordinal));
    }

    [TestMethod]
    public void AbsoluteIncludesInsideAnAssetAreRelativeToTheAssemblyRoot()
    {
        using var fixture = new Assets();
        fixture.Write("Assets/Palette.mxaml", "<ResourceDictionary><ResourceDictionary.MergedDictionaries><ResourceInclude Source=\"/Tokens.mxaml\"/></ResourceDictionary.MergedDictionaries></ResourceDictionary>");
        fixture.Write("Tokens.mxaml", "<ResourceDictionary xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><Brush x:Key=\"root\">Blue</Brush></ResourceDictionary>");
        fixture.Export();
        using var scope = new MxuiResourceAssets([fixture.Index]).Enter();
        StringAssert.Contains(CompileResources("mxuires://Library/Assets/Palette.mxaml"), "root");
    }

    [TestMethod]
    public void AssetIndexChangesOnlyForChangedContentsOrRemovedAssets()
    {
        using var fixture = new Assets();
        fixture.Write("Tokens.mxaml", "<ResourceDictionary/>");
        fixture.Export();
        var original = File.ReadAllText(fixture.Index);
        var timestamp = File.GetLastWriteTimeUtc(fixture.Index);
        fixture.Export();
        Assert.AreEqual(timestamp, File.GetLastWriteTimeUtc(fixture.Index));
        fixture.Write("Tokens.mxaml", "<ResourceDictionary><!-- change --></ResourceDictionary>");
        fixture.Export();
        Assert.AreNotEqual(original, File.ReadAllText(fixture.Index));
        File.Delete(Path.Combine(fixture.Root, "Tokens.mxaml"));
        fixture.Export();
        using var scope = new MxuiResourceAssets([fixture.Index]).Enter();
        Assert.ThrowsExactly<FormatException>(() => CompileResources("mxuires://Library/Tokens.mxaml"));
    }

    [TestMethod]
    public void MissingIndexesDuplicateAssembliesAndInvalidUrisAreDiagnosed()
    {
        using var fixture = new Assets();
        fixture.Write("Tokens.mxaml", "<ResourceDictionary/>");
        fixture.Export();
        Assert.ThrowsExactly<FormatException>(() => new MxuiResourceAssets([fixture.Index, fixture.Index]));
        using var scope = new MxuiResourceAssets([fixture.Index]).Enter();
        foreach (var uri in new[] { "https://Library/Tokens.mxaml", "mxuires://Unknown/Tokens.mxaml", "mxuires://Library/../Tokens.mxaml", "mxuires://Library/Tokens.mxaml#part", "mxuires://Library/Tokens.mxaml?x", "mxuires://Library/%2e%2e/Tokens.mxaml" })
            Assert.ThrowsExactly<FormatException>(() => CompileResources(uri));
    }

    [TestMethod]
    public void AssetCyclesAndAssemblyTraversalAreRejected()
    {
        using var fixture = new Assets();
        fixture.Write("Palette.mxaml", "<ResourceDictionary><ResourceDictionary.MergedDictionaries><ResourceInclude Source=\"mxuires://Library/Palette.mxaml\"/></ResourceDictionary.MergedDictionaries></ResourceDictionary>");
        fixture.Export();
        using var scope = new MxuiResourceAssets([fixture.Index]).Enter();
        Assert.ThrowsExactly<FormatException>(() => CompileResources("mxuires://Library/Palette.mxaml"));
        var file = MxuiResourceAssets.Resolve("mxuires://Library/Palette.mxaml", "App.mxaml", "App.mxaml");
        Assert.ThrowsExactly<FormatException>(() => MxuiResourceAssets.Resolve("../Other.mxaml", file, "App.mxaml"));
        Assert.ThrowsExactly<FormatException>(() => MxuiResourceAssets.Read(Path.Combine(Path.GetDirectoryName(file)!, "Missing.mxaml")));
    }

    [TestMethod]
    public void CrossAssemblyCssStyleIncludeGeneratesAStaticSheet()
    {
        using var fixture = new Assets();
        fixture.Write("Styles.mxcss", "DrawingButton { background: Red; }");
        fixture.Export();
        using var scope = new MxuiResourceAssets([fixture.Index]).Enter();
        var code = ApplicationXamlCompiler.Compile(XDocument.Parse("""
            <Application xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:Class="Example.App">
              <Application.Styles><StyleInclude Source="mxuires://Library/Styles.mxcss"/></Application.Styles>
            </Application>
            """), "Example", "App", new Dictionary<string, string>
            { ["DrawingButton"] = "global::MicroSugar.Mxui.DrawControls.DrawingButton" },
            new Dictionary<string, DrawingXamlObjectSymbol>(), new Dictionary<string, DrawingCssPropertySymbol>
            { ["background"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.BackgroundProperty", DrawingCssValueKind.Brush) },
            new Dictionary<string, DrawingXamlFactoryResourceSymbol>(), new Dictionary<string, DrawingXamlStaticMemberSymbol>(),
            Path.GetFullPath("App.mxaml"), MxuiResourceAssets.Read);
        StringAssert.Contains(code, "DrawingStyleSheet");
        Assert.IsFalse(code.Contains("mxuires://", StringComparison.Ordinal));
    }

    [TestMethod]
    public void GeneratedSampleApplicationFindsBothThemeVariantsFromTheLibrary()
    {
        var app = new MicroSugar.Mxui.RenderSample.RenderSampleApp();
        app.RequestedThemeVariant = MicroSugar.Mxui.ThemeVariant.Light;
        Assert.IsTrue(app.TryFindResource("library.accent", out var light));
        app.RequestedThemeVariant = MicroSugar.Mxui.ThemeVariant.Dark;
        Assert.IsTrue(app.TryFindResource("library.accent", out var dark));
        Assert.AreNotEqual(light, dark);
        using var scene = new MicroSugar.Mxui.DrawControls.DrawingScene(app);
        using var button = new MicroSugar.Mxui.DrawControls.DrawingButton();
        button.StyleClasses.Add("library-accent");
        scene.Children.Add(button);
        Assert.AreEqual(dark, button.Background);
        app.RequestedThemeVariant = MicroSugar.Mxui.ThemeVariant.Light;
        Assert.AreEqual(light, button.Background);
    }

    [TestMethod]
    public void CrossAssemblyResourcesParticipateInTypedPageStaticResources()
    {
        using var fixture = new Assets();
        fixture.Write("Palette.mxaml", "<ResourceDictionary xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><x:Include Source=\"Tokens.mxaml\"/></ResourceDictionary>");
        fixture.Write("Tokens.mxaml", "<x:Fragment xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><Brush x:Key=\"accent\">Red</Brush></x:Fragment>");
        fixture.Export();
        using var scope = new MxuiResourceAssets([fixture.Index]).Enter();
        var code = DrawingXamlObjectCompiler.Compile("""
            <DrawingScene xmlns="urn:mxui:drawing">
              <DrawingScene.Resources><ResourceDictionary><ResourceDictionary.MergedDictionaries>
                <ResourceInclude Source="mxuires://Library/Palette.mxaml"/>
              </ResourceDictionary.MergedDictionaries></ResourceDictionary></DrawingScene.Resources>
              <DrawingButton Background="{StaticResource accent}"/>
            </DrawingScene>
            """, "Example", "Page", new Dictionary<string, DrawingXamlObjectSymbol>
            {
                ["DrawingScene"] = new("global::MicroSugar.Mxui.DrawControls.DrawingScene", DrawingXamlContentKind.Children, []),
                ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton", DrawingXamlContentKind.None, ["Background"])
            }, new Dictionary<string, DrawingCssPropertySymbol>
            { ["Background"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.BackgroundProperty", DrawingCssValueKind.Brush) },
            sourcePath: Path.GetFullPath("Page.mxaml"));
        StringAssert.Contains(code, "AttachGeneratedResourceDictionary");
        StringAssert.Contains(code, "accent");
    }
}
