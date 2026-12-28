using System.Text.Json.Nodes;
using MicroSugar.Mxui.Drawing.Css.Compiler;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class MxuiCompilerMetadataContractTests
{
    private sealed class Library : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "mxui-library-" + Guid.NewGuid().ToString("N"));
        public string Index => Path.Combine(Root, "Library.mxuimetadata.json");
        public string Source => Path.Combine(Root, "Symbols.json");
        public Library(string symbols, string assembly = "Library")
        {
            Directory.CreateDirectory(Root);
            File.WriteAllText(Source, symbols);
            MxuiCompilerMetadata.Export(assembly, Index, [Source]);
        }
        public void Dispose() => Directory.Delete(Root, recursive: true);
    }

    private const string Custom = """
        {
          "types": {"CustomButton":"global::Example.CustomButton"},
          "objects": {"CustomButton":{"type":"global::Example.CustomButton","content":"None","properties":["Foreground","Background"]}},
          "properties": {"Foreground":{"field":"","kind":"Brush","owners":{"global::Example.CustomButton":"global::Example.CustomButton.ForegroundProperty"}}},
          "xmlnsDefinitions": [{"xmlNamespace":"urn:example","clrNamespace":"Example"}]
        }
        """;

    [TestMethod]
    public void ExportedLibraryWorksWithoutItsSourceAndExtendsBuiltinOwners()
    {
        using var library = new Library(Custom);
        File.Delete(library.Source);
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingScene xmlns="urn:mxui:drawing" xmlns:c="urn:example">
              <c:CustomButton Foreground="Red" Background="White"/>
              <DrawingTextBox Foreground="Blue"/>
            </DrawingScene>
            """, metadataIndexes: [library.Index]);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "global::Example.CustomButton.ForegroundProperty");
        StringAssert.Contains(result.Generated, "DrawingTextBox.ForegroundProperty");
    }

    [TestMethod]
    public void LibraryConflictsRequireAnExplicitApplicationOverride()
    {
        using var first = new Library("{\"types\":{\"Custom\":\"global::One.Custom\"}}", "One");
        using var second = new Library("{\"types\":{\"Custom\":\"global::Two.Custom\"}}", "Two");
        Assert.ThrowsExactly<FormatException>(() => BuiltInCompilerMetadata.Merge(metadataIndexes: [first.Index, second.Index]));
        using var merged = BuiltInCompilerMetadata.Merge("{\"types\":{\"Custom\":\"global::App.Custom\"}}", [first.Index, second.Index]);
        Assert.AreEqual("global::App.Custom", merged.RootElement.GetProperty("types").GetProperty("Custom").GetString());
        using var isolated = BuiltInCompilerMetadata.Merge("{\"useBuiltInSymbols\":false}", [first.Index]);
        Assert.IsFalse(isolated.RootElement.GetProperty("types").TryGetProperty("DrawingButton", out _));
        Assert.IsTrue(isolated.RootElement.GetProperty("types").TryGetProperty("Custom", out _));
    }

    [TestMethod]
    public void CompatibleOwnerMapsComposeAcrossLibrariesAndRejectConflicts()
    {
        using var first = new Library(Custom, "One");
        using var second = new Library(Custom.Replace("CustomButton", "OtherButton", StringComparison.Ordinal), "Two");
        using var merged = BuiltInCompilerMetadata.Merge(metadataIndexes: [first.Index, second.Index]);
        using var builtIn = BuiltInCompilerMetadata.Merge();
        var builtInOwnerCount = builtIn.RootElement.GetProperty("properties").GetProperty("Foreground").GetProperty("owners").EnumerateObject().Count();
        Assert.AreEqual(builtInOwnerCount + 2, merged.RootElement.GetProperty("properties").GetProperty("Foreground").GetProperty("owners").EnumerateObject().Count());
        using var conflict = new Library(Custom.Replace("CustomButton.ForegroundProperty", "CustomButton.OtherProperty", StringComparison.Ordinal), "Conflict");
        Assert.ThrowsExactly<FormatException>(() => BuiltInCompilerMetadata.Merge(metadataIndexes: [first.Index, conflict.Index]));
        using var unqualifiedConflict = new Library(Custom.Replace("global::Example.CustomButton\":", "Example.CustomButton\":", StringComparison.Ordinal)
            .Replace("CustomButton.ForegroundProperty", "CustomButton.OtherProperty", StringComparison.Ordinal), "Unqualified");
        Assert.ThrowsExactly<FormatException>(() => BuiltInCompilerMetadata.Merge(metadataIndexes: [first.Index, unqualifiedConflict.Index]));
    }

    [TestMethod]
    public void DuplicateAssembliesMissingIndexesAndUnsupportedVersionsAreErrors()
    {
        using var library = new Library(Custom);
        Assert.ThrowsExactly<FormatException>(() => BuiltInCompilerMetadata.Merge(metadataIndexes: [library.Index, library.Index]));
        Assert.ThrowsExactly<FileNotFoundException>(() => BuiltInCompilerMetadata.Merge(metadataIndexes: [Path.Combine(library.Root, "Missing.json")]));
        var index = JsonNode.Parse(File.ReadAllText(library.Index))!;
        index["Version"] = 99;
        File.WriteAllText(library.Index, index.ToJsonString());
        Assert.ThrowsExactly<FormatException>(() => BuiltInCompilerMetadata.Merge(metadataIndexes: [library.Index]));
    }

    [TestMethod]
    public void IndexIsDeterministicAndRemovalsWithdrawDeclarations()
    {
        using var library = new Library(Custom);
        var before = File.GetLastWriteTimeUtc(library.Index);
        MxuiCompilerMetadata.Export("Library", library.Index, [library.Source]);
        Assert.AreEqual(before, File.GetLastWriteTimeUtc(library.Index));
        MxuiCompilerMetadata.Export("Library", library.Index, []);
        using var removed = BuiltInCompilerMetadata.Merge(metadataIndexes: [library.Index]);
        Assert.IsFalse(removed.RootElement.GetProperty("types").TryGetProperty("CustomButton", out _));
    }

    [TestMethod]
    public void InvalidLibraryOnlyOptionsAndFragmentConflictsDoNotOverwriteAValidIndex()
    {
        using var library = new Library(Custom);
        var original = File.ReadAllText(library.Index);
        foreach (var invalid in new[] { "{\"useBuiltInSymbols\":false}", "{\"xmlnsAssemblies\":[\"RunMe.dll\"]}", "{\"unknown\":{}}", "{\"types\":{\"Bad\":\"not a type\"}}",
            "{\"properties\":{\"bad\":{\"field\":\"global::Example.Bad.Field\",\"kind\":\"Invalid\"}}}",
            "{\"resourceFactories\":{\"bad\":{\"type\":\"global::Example.Bad\",\"factory\":\"run code()\"}}}" })
        {
            File.WriteAllText(library.Source, invalid);
            Assert.ThrowsExactly<FormatException>(() => MxuiCompilerMetadata.Export("Library", library.Index, [library.Source]));
            Assert.AreEqual(original, File.ReadAllText(library.Index));
        }
        File.WriteAllText(library.Source, "{\"types\":{\"Custom\":\"global::One.Custom\"}}");
        var other = Path.Combine(library.Root, "Other.json");
        File.WriteAllText(other, "{\"types\":{\"Custom\":\"global::Two.Custom\"}}");
        Assert.ThrowsExactly<FormatException>(() => MxuiCompilerMetadata.Export("Library", library.Index, [library.Source, other]));
    }

    [TestMethod]
    public void ExportedControlNamedResourceAssetsUseDiscoveredLibraryTypesNotApplicationAliases()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "style-indexes"));
        // Normal MxuiXaml builds supply reference metadata for symbol-free discovery.
        // The legacy built-in catalog alone cannot describe arbitrary library template properties.
        using var contextFiles = new Library("{}");
        var context = Path.Combine(contextFiles.Root, "types.txt");
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(path => path != typeof(MxuiCompilerMetadataContractTests).Assembly.Location && Path.GetFileNameWithoutExtension(path) != "Mxui.DrawControls.3D")
            .Append(typeof(MicroSugar.Mxui.DrawControls.Styles.AntDesignTheme).Assembly.Location).Distinct().ToArray();
        File.WriteAllLines(context, references.Select(path => "R|" + path));
        using var assets = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "DrawControls.Styles.mxuiassets.json")));
        var assetNames = assets.RootElement.GetProperty("Assets").EnumerateObject().Select(property => property.Name).ToArray();
        var expectedNames = Directory.EnumerateFiles(Path.Combine(ContractPaths.Repository, "Source/Core/DrawControls.Styles"), "Drawing*.mxaml")
            .Select(Path.GetFileName).OrderBy(name => name, StringComparer.Ordinal).ToArray();
        CollectionAssert.AreEqual(expectedNames, assetNames.Where(name => name.StartsWith("Drawing", StringComparison.Ordinal) && name.EndsWith(".mxaml", StringComparison.Ordinal))
            .OrderBy(name => name, StringComparer.Ordinal).ToArray(), "Every current control-named source must be exported, without stale or missing assets.");
        Assert.IsFalse(assetNames.Any(name => name.EndsWith("Theme.mxaml", StringComparison.Ordinal) || name.EndsWith("Template.mxaml", StringComparison.Ordinal)));
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <ResourceDictionary><ResourceDictionary.MergedDictionaries>
              <ResourceInclude Source="mxuires://Mxui.DrawControls.Styles/AntDesignResources.mxaml"/>
            </ResourceDictionary.MergedDictionaries></ResourceDictionary>
            """, """
            {"resourceFactories":{"ButtonTheme":{"type":"global::MicroSugar.Mxui.DrawControls.DrawingControlTheme","factory":"global::Example.Other.Create"}}}
            """, metadataIndexes: [Path.Combine(root, "DrawControls.Styles.mxuimetadata.json")],
            resourceIndexes: [Path.Combine(root, "DrawControls.Styles.mxuiassets.json")], discoveryContext: context);
        Assert.AreEqual(0, result.Code, result.Errors);
        foreach (var type in new[] { "DrawingButton", "DrawingToggleButton", "DrawingCheckBox", "DrawingCheckIndicator", "DrawingRadioButton", "DrawingTextBlock", "DrawingTextBox", "DrawingContentControl", "DrawingListBox", "DrawingListBoxItem" })
            StringAssert.Contains(result.Generated, "typeof(global::MicroSugar.Mxui.DrawControls." + type + ")");
        Assert.IsFalse(result.Generated.Contains("global::Example.Other.Create", StringComparison.Ordinal));
        var compilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create("ImportedDefaultStyles",
            [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(result.Generated)],
            references.Select(path => Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(path)),
            new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary));
        var errors = compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error).ToArray();
        Assert.AreEqual(0, errors.Length, string.Join("\n", errors.Select(error => error.ToString())));
    }

    [TestMethod]
    public void DefaultThemeIndexSuppliesThemeAndQualifiedFactoryNames()
    {
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "style-indexes/DrawControls.Styles.mxuimetadata.json"));
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <Application xmlns="urn:mxui:application" xmlns:t="using:MicroSugar.Mxui.DrawControls.Styles"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:Class="Example.Generated">
              <Application.Styles><t:AntDesignTheme/></Application.Styles>
            </Application>
            """, metadataIndexes: [path]);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "global::MicroSugar.Mxui.DrawControls.Styles.AntDesignTheme");
        using var merged = BuiltInCompilerMetadata.Merge(metadataIndexes: [path]);
        Assert.IsTrue(merged.RootElement.GetProperty("resourceFactories").TryGetProperty("AntDesignButtonTheme", out _));
        Assert.IsFalse(merged.RootElement.GetProperty("resourceFactories").TryGetProperty("ButtonTheme", out _));
    }
}
