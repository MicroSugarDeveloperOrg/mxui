using System.Diagnostics;
using System.Security;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HotReloadWatch.Tests;

[TestClass, DoNotParallelize]
public sealed class DefaultMarkupItemsTests
{
    public TestContext TestContext { get; set; } = null!;
    private sealed class Files : IDisposable
    {
        private readonly string container = Path.Combine(Path.GetTempPath(), "mxui-default-items-" + Guid.NewGuid().ToString("N"));
        public string Root => Path.Combine(container, "App");
        public Files() => Directory.CreateDirectory(Root);
        public string Write(string name, string text = "<DrawingButton />")
        { var file = Path.GetFullPath(Path.Combine(Root, name)); Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, text); return file; }
        public string Project(string items = "", string properties = "", bool earlyProps = true)
        {
            var build = FindBuild();
            return Write("App.proj", $"""
                <Project>
                  {(earlyProps ? $"<Import Project=\"{SecurityElement.Escape(Path.Combine(build, "Mxui.Drawing.Style.props"))}\" />" : "")}
                  <PropertyGroup><RootNamespace>Example</RootNamespace><IntermediateOutputPath>obj/</IntermediateOutputPath>{properties}</PropertyGroup>
                  <ItemGroup>{items}</ItemGroup>
                  <Import Project="{SecurityElement.Escape(Path.Combine(build, "Mxui.Drawing.Style.targets"))}" />
                </Project>
                """);
        }
        public void Dispose() => Directory.Delete(container, true);
    }
    private static string FindBuild()
    {
        for (var path = AppContext.BaseDirectory; path is not null; path = Path.GetDirectoryName(path))
            if (File.Exists(Path.Combine(path, "Build/Mxui.Drawing.Style.targets"))) return Path.Combine(path, "Build");
        throw new DirectoryNotFoundException("Repository build files missing.");
    }
    private static async Task<(int Code, string Text, string Error)> Query(string project, bool resolve = false, string? target = null)
    {
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in new[] { "msbuild", project, "-nologo", "-getItem:DrawingStyleSource,Compile" }) start.ArgumentList.Add(arg);
        if (resolve || target is not null) start.ArgumentList.Add("-t:" + (target ?? "ResolveMxuiMarkupClassNames"));
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(); var error = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch { process.Kill(true); throw; }
        return (process.ExitCode, await output, await error);
    }
    private static async Task<JsonElement[]> Sources(string project, bool resolve = false)
    {
        var result = await Query(project, resolve); Assert.AreEqual(0, result.Code, result.Error + result.Text);
        using var json = JsonDocument.Parse(result.Text);
        return json.RootElement.GetProperty("Items").GetProperty("DrawingStyleSource").EnumerateArray().Select(item => item.Clone()).ToArray();
    }
    private static string Get(JsonElement item, string property) => item.GetProperty(property).GetString()!;

    [TestMethod]
    public async Task DefaultSourcesUseFolderNamespacesAndSeparateXamlCssOutputs()
    {
        using var files = new Files();
        files.Write("Views/Editor.mxaml"); files.Write("Views/Editor.mxcss", ""); files.Write("Other/Editor.mxaml");
        foreach (var ignored in new[] { "bin/Hidden.mxaml", "obj/Hidden.mxaml", ".vs/Hidden.mxcss", "Binary/Hidden.mxaml", "node_modules/Hidden.mxaml", "out/Hidden.mxaml", "Skip.mxaml" }) files.Write(ignored);
        var items = await Sources(files.Project("<MxuiXaml Remove=\"Skip.mxaml\" />", "<OutputPath>out/</OutputPath>"));
        Assert.AreEqual(3, items.Length);
        var page = items.Single(item => Get(item, "Identity").Replace('\\', '/') == "Views/Editor.mxaml");
        Assert.AreEqual("Example.Views", Get(page, "Namespace")); Assert.AreEqual("Editor", Get(page, "ClassName"));
        Assert.AreEqual("EditorStyles", Get(items.Single(item => Get(item, "Extension") == ".mxcss"), "ClassName"));
        Assert.AreEqual(3, items.Select(item => Get(item, "OutputFile")).Distinct().Count());
        Assert.IsTrue(items.All(item => Get(item, "OutputFile").Replace('\\', '/').StartsWith("obj/Mxui/", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ResourceAndPageCssRolesDoNotGenerateDuplicateStandaloneFactories()
    {
        using var files = new Files();
        files.Write("Page.mxaml"); files.Write("Page.mxcss", ""); files.Write("Resources.mxaml"); files.Write("Standalone.mxcss", "");
        var items = await Sources(files.Project("""
            <MxuiResource Include="Resources.mxaml" />
            <MxuiXaml Update="Page.mxaml" PageCss="Page.mxcss" />
            """));
        Assert.AreEqual(2, items.Length);
        Assert.IsTrue(items.Any(item => Get(item, "Identity") == "Page.mxaml"));
        Assert.IsTrue(items.Any(item => Get(item, "Identity") == "Standalone.mxcss"));
        items = await Sources(files.Project("""
            <MxuiResource Include="Resources.mxaml" />
            <MxuiXaml Include="Resources.mxaml" />
            <MxuiXaml Update="Page.mxaml" PageCss="Page.mxcss" />
            <MxuiCss Include="Page.mxcss" />
            """));
        Assert.AreEqual(4, items.Length, "Explicit Include opts into both roles.");
    }

    [TestMethod]
    public async Task UpdateAndLegacyIncludeKeepExplicitMetadataWithoutDuplicateSources()
    {
        using var files = new Files();
        files.Write("Page.mxaml"); files.Write("Page.mxcss", ""); files.Write("Legacy.mxaml"); files.Write("Raw.mxaml");
        var items = await Sources(files.Project("""
            <MxuiXaml Update="Page.mxaml" Namespace="Custom.Pages" ClassName="NamedPage" OutputFile="obj/custom.cs" />
            <MxuiCss Update="Page.mxcss" ClassName="NamedStyles" />
            <MxuiXaml Include="Legacy.mxaml" Namespace="Old" ClassName="OldPage" OutputFile="obj/legacy.cs" />
            <DrawingStyleSource Include="Raw.mxaml" Namespace="Raw" ClassName="RawPage" OutputFile="obj/raw.cs" />
            """));
        Assert.AreEqual(4, items.Length);
        var page = items.Single(item => Get(item, "Identity") == "Page.mxaml");
        Assert.AreEqual("Custom.Pages", Get(page, "Namespace")); Assert.AreEqual("NamedPage", Get(page, "ClassName"));
        Assert.AreEqual("obj/custom.cs", Get(page, "OutputFile"));
        Assert.AreEqual("NamedStyles", Get(items.Single(item => Get(item, "Identity") == "Page.mxcss"), "ClassName"));
        Assert.AreEqual("OldPage", Get(items.Single(item => Get(item, "Identity") == "Legacy.mxaml"), "ClassName"));
    }

    [TestMethod, DataRow("EnableDefaultMxuiItems"), DataRow("EnableDefaultItems")]
    public async Task DefaultCollectionCanBeDisabledWhileExplicitSourcesRemain(string property)
    {
        using var files = new Files(); files.Write("Implicit.mxaml"); files.Write("Explicit.mxaml");
        var items = await Sources(files.Project("<MxuiXaml Include=\"Explicit.mxaml\" />", $"<{property}>false</{property}>"));
        Assert.AreEqual(1, items.Length); Assert.AreEqual("Explicit.mxaml", Get(items[0], "Identity"));
        Assert.AreEqual("Explicit", Get(items[0], "ClassName"));
    }

    [TestMethod]
    public async Task LinkedSourcesUseTheirVirtualFoldersAndUnlinkedSourcesHaveStableIdentity()
    {
        using var files = new Files(); files.Write("../Shared/Actual.mxaml"); files.Write("../Shared/Other.mxaml");
        var project = files.Project("""
            <MxuiXaml Include="../Shared/Actual.mxaml" Link="Views\Linked\Alias.mxaml" />
            <MxuiXaml Include="../Shared/Other.mxaml" />
            """);
        var first = await Sources(project); var second = await Sources(project);
        Assert.AreEqual("Example.Views.Linked", Get(first[0], "Namespace")); Assert.AreEqual("Alias", Get(first[0], "ClassName"));
        Assert.IsTrue(Get(first[1], "Namespace").StartsWith("Example.External.", StringComparison.Ordinal));
        Assert.AreEqual(Get(first[1], "OutputFile"), Get(second[1], "OutputFile"));
    }

    [TestMethod]
    public async Task RootClassUsesXmlNamespaceAndEntitiesWithoutOverridingExplicitMetadata()
    {
        using var files = new Files();
        files.Write("Views/Physical.mxaml", """
            <!-- x:Class="Wrong.Comment" -->
            <DrawingUserControl xmlns:q="http://schemas.microsoft.com/winfx/2006/xaml" q:Class="Actual.Pages.Edit&#111;r" />
            """);
        var project = files.Project(); var items = await Sources(project, true);
        Assert.AreEqual("Actual.Pages", Get(items[0], "Namespace")); Assert.AreEqual("Editor", Get(items[0], "ClassName"));
        project = files.Project("<MxuiXaml Update=\"Views/Physical.mxaml\" Namespace=\"Explicit\" ClassName=\"Keep\" />");
        items = await Sources(project, true);
        Assert.AreEqual("Explicit", Get(items[0], "Namespace")); Assert.AreEqual("Keep", Get(items[0], "ClassName"));
    }

    [TestMethod, DataRow("<!DOCTYPE x SYSTEM 'file:///not-read'><DrawingButton/>"), DataRow("<DrawingButton xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' x:Class='Bad'/>")]
    public async Task InvalidClassOrDtdProducesABuildDiagnostic(string markup)
    {
        using var files = new Files(); files.Write("Page.mxaml", markup);
        var result = await Query(files.Project(), true); Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Text + result.Error, "MXUI1099");
    }

    [TestMethod]
    public async Task IncompleteXmlRootReportsOriginalSourceLineAndColumnDuringItemDiscovery()
    {
        using var files = new Files();
        var source = files.Write("Page.mxaml", "<DrawingButton\nText=\"");
        var result = await Query(files.Project(), true);
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Text + result.Error, $"{source}(2,");
        StringAssert.Contains(result.Text + result.Error, "error MXUI1099:");
    }

    [TestMethod]
    public async Task SanitizedDefaultNamesReportCollisionsBeforeGeneration()
    {
        using var files = new Files(); files.Write("a-b.mxaml"); files.Write("a_b.mxaml");
        var result = await Query(files.Project(), true); Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Text + result.Error, "Generated class 'Example.a_b'");
    }

    [TestMethod]
    public async Task TargetsOnlyConsumersStillDiscoverSources()
    {
        using var files = new Files(); files.Write("Views/Page.mxaml");
        var items = await Sources(files.Project(earlyProps: false));
        Assert.AreEqual(1, items.Length); Assert.AreEqual("Example.Views", Get(items[0], "Namespace"));
    }

    [TestMethod]
    public async Task MetadataStampIsStableAndTracksOverridesAndRemovedSources()
    {
        using var files = new Files(); files.Write("Page.mxaml"); files.Write("Other.mxaml");
        var project = files.Project(); await Sources(project, true);
        var stamp = Path.Combine(files.Root, "obj/App.mxui-markup.txt");
        var prior = File.ReadAllText(stamp); var old = DateTime.UtcNow.AddHours(-1); File.SetLastWriteTimeUtc(stamp, old);
        await Sources(project, true); Assert.AreEqual(old, File.GetLastWriteTimeUtc(stamp));
        project = files.Project("<MxuiXaml Remove=\"Other.mxaml\" /><MxuiXaml Update=\"Page.mxaml\" ClassName=\"Changed\" />");
        await Sources(project, true);
        Assert.AreNotEqual(prior, File.ReadAllText(stamp)); StringAssert.Contains(File.ReadAllText(stamp), "Changed");
        Assert.IsFalse(File.ReadAllText(stamp).Contains("Other.mxaml", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task DefaultResolutionForThreeHundredFilesMeetsStartupBudget()
    {
        using var files = new Files();
        for (var index = 0; index < 300; index++) files.Write($"Views/Page{index}.mxaml");
        var project = files.Project(); var watch = Stopwatch.StartNew();
        var items = await Sources(project, true); watch.Stop(); Assert.AreEqual(300, items.Length);
        TestContext.WriteLine($"300 default markup files, process/evaluation/XML resolution: {watch.Elapsed.TotalMilliseconds:F1} ms");
        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(3));
    }

    [TestMethod, DataRow("Debug", false, false, true), DataRow("Release", false, false, false),
     DataRow("Debug", true, false, false), DataRow("Debug", false, true, false)]
    public async Task MetadataOnlyRefreshDoesNotRunForReleaseOrAot(string configuration, bool publishAot, bool runAot, bool expected)
    {
        using var files = new Files(); files.Write("Page.mxaml");
        var project = files.Project(properties: $"<Configuration>{configuration}</Configuration><PublishAot>{publishAot.ToString().ToLowerInvariant()}</PublishAot><RunAOTCompilation>{runAot.ToString().ToLowerInvariant()}</RunAOTCompilation>");
        var result = await Query(project, target: "PrepareMxuiHotReload");
        Assert.AreEqual(0, result.Code, result.Text + result.Error);
        Assert.AreEqual(expected, File.Exists(Path.Combine(files.Root, "obj/App.mxui-batch.txt")));
        Assert.AreEqual(expected, File.Exists(Path.Combine(files.Root, "obj/App.mxui-types.txt")));
    }
}
