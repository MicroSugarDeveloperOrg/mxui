using System.Diagnostics;
using System.Security;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class MxuiProjectReferenceIndexContractTests
{
    private sealed class Graph : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "mxui-index-graph-" + Guid.NewGuid().ToString("N"));
        private static string Escape(string value) => SecurityElement.Escape(value)!;
        public Graph() => Directory.CreateDirectory(Root);
        public string Project(string name, string items = "", string properties = "", bool participates = true)
        {
            var path = Path.Combine(Root, name + ".proj");
            var targets = Path.Combine(ContractPaths.Repository, "Build", "Mxui.Drawing.Style.targets");
            Assert.IsTrue(File.Exists(targets), targets);
            File.WriteAllText(path, $"""
                <Project>
                  <PropertyGroup>
                    <AssemblyName>{name}</AssemblyName>
                    <Configuration Condition="'$(Configuration)' == ''">Debug</Configuration>
                    <TargetFramework Condition="'$(TargetFramework)' == ''">net10.0</TargetFramework>
                    {properties}
                  </PropertyGroup>
                  <ItemGroup>{items}</ItemGroup>
                  {(participates ? $"<Import Project=\"{Escape(targets)}\" />" : "")}
                  <!-- Model a late SDK output-path assignment and prepared project references. -->
                  <PropertyGroup><IntermediateOutputPath>{Escape(Root)}/{name}/$(Configuration)/$(TargetFramework)/</IntermediateOutputPath></PropertyGroup>
                  <Target Name="PrepareProjectReferences" />
                  <Target Name="Probe" DependsOnTargets="GetMxuiCompilerIndexes">
                    <WriteLinesToFile File="{Escape(Root)}/{name}.result" Lines="@(_MxuiPublishedIndexes->'%(MxuiIndexKind)|%(Identity)')" Overwrite="true" />
                  </Target>
                </Project>
                """);
            return path;
        }
        public string Reference(string name, string metadata = "") => $"""
            <_MSBuildProjectReferenceExistent Include="{Escape(Path.Combine(Root, name + ".proj"))}">
              <BuildReference>true</BuildReference><ReferenceOutputAssembly>true</ReferenceOutputAssembly>{metadata}
            </_MSBuildProjectReferenceExistent>
            """;
        public string[] Probe(string name)
        {
            var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (var arg in new[] { "msbuild", Path.Combine(Root, name + ".proj"), "-t:Probe", "-v:minimal", "-nologo" }) start.ArgumentList.Add(arg);
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(30000))
            {
                process.Kill(entireProcessTree: true);
                Assert.Fail("Index graph query timed out.");
            }
            Assert.AreEqual(0, process.ExitCode, output.GetAwaiter().GetResult() + errors.GetAwaiter().GetResult());
            return File.ReadAllLines(Path.Combine(Root, name + ".result"));
        }
        public string Manifest(string name) => Path.Combine(Root, name, "Debug", "net10.0", name + ".mxui-index-imports.txt");
        public void Dispose() => Directory.Delete(Root, recursive: true);
    }

    private const string Exports = "<MxuiResource Include=\"Theme.mxaml\"/><MxuiCompilerMetadata Include=\"Public.symbols.json\"/>";

    [TestMethod]
    public void DiamondReferencesAndExplicitImportsAreDeduplicatedAndTransitive()
    {
        using var graph = new Graph();
        graph.Project("Library", Exports);
        graph.Project("Left", graph.Reference("Library"));
        graph.Project("Right", graph.Reference("Library"));
        var index = Path.Combine(graph.Root, "Library/Debug/net10.0/Library.mxuimetadata.json");
        graph.Project("App", graph.Reference("Left") + graph.Reference("Right") + $"<MxuiCompilerMetadataIndex Include=\"{index}\"/>");
        var result = graph.Probe("App");
        Assert.HasCount(2, result);
        Assert.AreEqual(1, result.Count(line => line.StartsWith("Resource|", StringComparison.Ordinal)));
        Assert.AreEqual(1, result.Count(line => line.StartsWith("Metadata|", StringComparison.Ordinal)));
        Assert.IsTrue(result.All(line => line.Contains("Library", StringComparison.Ordinal)));
        Assert.IsTrue(File.Exists(graph.Manifest("App")));
        Assert.IsFalse(File.Exists(Path.Combine(graph.Root, "App.mxui-index-imports.txt")));
    }

    [TestMethod]
    public void ProjectAndReferenceOptOutPreserveExplicitImports()
    {
        using var graph = new Graph();
        graph.Project("Library", Exports);
        graph.Project("Disabled", graph.Reference("Library"), "<MxuiAutoCollectIndexes>false</MxuiAutoCollectIndexes>");
        Assert.HasCount(0, graph.Probe("Disabled"));
        graph.Project("App", graph.Reference("Library", "<MxuiImportIndexes>false</MxuiImportIndexes>") + "<MxuiCompilerMetadataIndex Include=\"manual.json\"/>");
        var result = graph.Probe("App");
        Assert.HasCount(1, result);
        StringAssert.Contains(result[0], "manual.json");
    }

    [TestMethod]
    public void NonParticipatingAndToolReferencesAreSkippedUnlessExplicitlyEnabled()
    {
        using var graph = new Graph();
        graph.Project("Plain", participates: false);
        graph.Project("Library", Exports);
        graph.Project("App", graph.Reference("Plain") + graph.Reference("Library", "<ReferenceOutputAssembly>false</ReferenceOutputAssembly>"));
        Assert.HasCount(0, graph.Probe("App"));
        graph.Project("App", graph.Reference("Library", "<ReferenceOutputAssembly>false</ReferenceOutputAssembly><MxuiImportIndexes>true</MxuiImportIndexes>"));
        Assert.HasCount(2, graph.Probe("App"));
    }

    [TestMethod]
    public void QueryUsesSelectedTargetFrameworkAndConfiguration()
    {
        using var graph = new Graph();
        graph.Project("Library", Exports);
        graph.Project("App", graph.Reference("Library", "<SetConfiguration>Configuration=Release</SetConfiguration><SetTargetFramework>TargetFramework=net9.0</SetTargetFramework>"));
        var result = graph.Probe("App");
        Assert.HasCount(2, result);
        Assert.IsTrue(result.All(line => line.Replace('\\', '/').Contains("Library/Release/net9.0/", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void UnchangedQueriesPreserveManifestButTransitiveRemovalRewritesIt()
    {
        using var graph = new Graph();
        graph.Project("Library", Exports);
        graph.Project("Bridge", graph.Reference("Library"));
        graph.Project("App", graph.Reference("Bridge"));
        Assert.HasCount(2, graph.Probe("App"));
        var manifest = graph.Manifest("App");
        // Use a past timestamp to detect even an immediate, unnecessary rewrite.
        File.SetLastWriteTimeUtc(manifest, DateTime.UtcNow.AddDays(-1));
        var before = File.GetLastWriteTimeUtc(manifest);
        graph.Probe("App");
        Assert.AreEqual(before, File.GetLastWriteTimeUtc(manifest));
        graph.Project("Bridge");
        Assert.HasCount(0, graph.Probe("App"));
        Assert.AreNotEqual(before, File.GetLastWriteTimeUtc(manifest));
        Assert.AreEqual("Version|1", File.ReadAllText(manifest).Trim());
    }
}
