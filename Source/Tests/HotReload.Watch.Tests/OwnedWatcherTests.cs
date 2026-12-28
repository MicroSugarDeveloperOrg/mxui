using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security;
using System.Text.Json;
using System.Xml.Linq;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.HotReload.Watch;
using MicroSugar.Mxui.Ide.HotReload;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HotReloadWatch.Tests;

[TestClass, DoNotParallelize]
public sealed class OwnedWatcherTests
{
    public TestContext TestContext { get; set; } = null!;
    private static HotReloadApplyRequest? ReadRequest(string path)
    {
        try { return JsonSerializer.Deserialize<HotReloadApplyRequest>(HotReloadApplyProtocol.ReadText(path)); }
        catch (Exception error) when (error is IOException or JsonException) { return null; }
    }

    private sealed class ProjectFiles : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "mxui VS owned " + Guid.NewGuid().ToString("N"));
        public string Project => Path.Combine(Root, "App.csproj");
        public string PathOf(string name) => Path.Combine(Root, name);
        public ProjectFiles(string enabled = "true", string aot = "false", string runAot = "false")
        {
            Directory.CreateDirectory(Root);
            File.WriteAllText(PathOf("Page.mxaml"), "<Custom xmlns=\"using:Example\" Width=\"40\" />");
            File.WriteAllText(PathOf("Custom.cs"), "namespace Example; public class Custom : MicroSugar.Mxui.DrawControls.DrawingControl { }");
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Append(typeof(DrawingControl).Assembly.Location).Distinct();
            File.WriteAllText(PathOf("types.txt"), "V|1\n" + string.Join('\n', references.Select(path => "R|" + path)) + "\nS|" + PathOf("Custom.cs"));
            File.WriteAllText(PathOf("Style.mxcss"), "DrawingButton { width: 50; }");
            File.WriteAllText(PathOf("symbols.json"), """
                {"types":{"DrawingButton":"global::MicroSugar.Mxui.DrawControls.DrawingButton"},
                 "properties":{"width":{"field":"global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty","kind":"Double"}}}
                """);
            File.WriteAllText(PathOf("App.mxui-batch.txt"), $"V|1\nT|{PathOf("types.txt")}\nS|{PathOf("Page.mxaml")}||{PathOf("Page.g.cs")}|Example|Page|\nS|{PathOf("Style.mxcss")}|{PathOf("symbols.json")}|{PathOf("Style.g.cs")}|Example|Style|\n");
            File.WriteAllText(Project, $"""
                <Project><PropertyGroup>
                  <Configuration Condition="'$(Configuration)' == ''">Debug</Configuration>
                  <TargetFramework>net10.0</TargetFramework><MxuiEnableHotReload>{enabled}</MxuiEnableHotReload>
                  <PublishAot>{aot}</PublishAot><RunAOTCompilation>{runAot}</RunAOTCompilation>
                  <IntermediateOutputPath>{SecurityElement.Escape(Root + Path.DirectorySeparatorChar)}</IntermediateOutputPath>
                  <MxuiStyleCompilerBatching>true</MxuiStyleCompilerBatching><_MxuiBuildRepositoryCompiler>true</_MxuiBuildRepositoryCompiler>
                </PropertyGroup><ItemGroup>
                  <DrawingStyleSource Include="Page.mxaml"><OutputFile>Page.g.cs</OutputFile></DrawingStyleSource>
                  <DrawingStyleSource Include="Style.mxcss"><OutputFile>Style.g.cs</OutputFile><Symbols>symbols.json</Symbols></DrawingStyleSource>
                </ItemGroup>
                <Target Name="Build"><Error Text="A VS-owned worker must never build the running app." /></Target>
                <Target Name="GenerateDrawingStyles"><Error Text="Warm edits must use the compiler session." /></Target>
                </Project>
                """);
        }
        public void Dispose() => Directory.Delete(Root, true);
    }

    private sealed class Worker : IAsyncDisposable
    {
        public Process Process { get; }
        public ConcurrentQueue<string> Lines { get; } = new();
        public Worker(ProjectFiles files, params string[] extra)
        {
            var start = new ProcessStartInfo("dotnet")
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            var tool = Environment.GetEnvironmentVariable("MXUI_TEST_HOTRELOAD") ?? typeof(WatchOptions).Assembly.Location;
            foreach (var arg in new[] { tool, files.Project, "--generate-only", "--vs-auto-apply", "--vs-owned" }.Concat(extra))
                start.ArgumentList.Add(arg);
            Process = new Process { StartInfo = start };
            Process.OutputDataReceived += (_, e) => { if (e.Data is not null) Lines.Enqueue(e.Data); };
            Process.ErrorDataReceived += (_, e) => { if (e.Data is not null) Lines.Enqueue(e.Data); };
            Assert.IsTrue(Process.Start()); Process.BeginOutputReadLine(); Process.BeginErrorReadLine();
        }
        public async Task WaitFor(string text)
        {
            var watch = Stopwatch.StartNew();
            while (!Lines.Any(line => line.Contains(text)))
            {
                if (Process.HasExited)
                { await Process.WaitForExitAsync(); if (Lines.Any(line => line.Contains(text))) return; Assert.Fail(string.Join('\n', Lines)); }
                if (watch.Elapsed > TimeSpan.FromSeconds(15)) Assert.Fail(string.Join('\n', Lines));
                await Task.Delay(10);
            }
        }
        public async ValueTask DisposeAsync()
        {
            Process.StandardInput.Close();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try { await Process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { Process.Kill(true); await Process.WaitForExitAsync(); }
            Process.Dispose();
        }
    }

    [TestMethod]
    [DataRow("VS")]
    [DataRow("VSCode")]
    public async Task SavedXamlCssRegenerateAndNotifyWithoutBuildAndPipeClosureStopsWorker(string ide)
    {
        using var files = new ProjectFiles();
        using (var compiler = new DrawingCompilerSession()) Assert.AreEqual(0, compiler.CompileBatch(files.PathOf("App.mxui-batch.txt")));
        await using var worker = new Worker(files, "--configuration", "Debug", "--platform", "AnyCPU", "--ide", ide);
        await worker.WaitFor("0 changed C# output");
        var timings = new List<double>();
        long sequence = 0;
        foreach (var (input, text, output, expected) in new[]
        {
            ("Page.mxaml", "<Custom xmlns=\"using:Example\" Width=\"80\" />", "Page.g.cs", "80d"),
            ("Style.mxcss", "DrawingButton { width: 90; }", "Style.g.cs", "90d"),
            ("Page.mxaml", "<Custom xmlns=\"using:Example\" Width=\"110\" />", "Page.g.cs", "110d")
        })
        {
            var watch = Stopwatch.StartNew();
            // VS safe-save replaces the original through a rename.
            File.WriteAllText(files.PathOf("save.tmp"), text);
            File.Move(files.PathOf("save.tmp"), files.PathOf(input), true);
            HotReloadApplyRequest? request = null;
            while (watch.Elapsed < TimeSpan.FromSeconds(10))
            {
                var path = HotReloadApplyProtocol.RequestPath(files.Project);
                if (File.Exists(path)) request = ReadRequest(path);
                if (request?.Sequence > sequence) break;
                await Task.Delay(10);
            }
            Assert.IsNotNull(request, string.Join('\n', worker.Lines));
            Assert.IsTrue(request.Sequence > sequence, string.Join('\n', worker.Lines));
            sequence = request.Sequence;
            Assert.AreEqual(Path.GetFullPath(files.PathOf(output)), request.Files.Single().Path);
            Assert.AreEqual(HotReloadApplyProtocol.HashFile(files.PathOf(output)), request.Files.Single().Hash);
            StringAssert.Contains(File.ReadAllText(files.PathOf(output)), expected);
            timings.Add(watch.Elapsed.TotalMilliseconds);
            HotReloadApplyProtocol.WriteAtomic(HotReloadApplyProtocol.AcknowledgementPath(files.Project),
                JsonSerializer.Serialize(new HotReloadApplyAcknowledgement { Session = request.Session, Sequence = sequence, Status = "command-requested", Message = "test IDE" }));
            await worker.WaitFor("command-requested");
        }
        Assert.IsTrue(timings.Max() < 2000, string.Join(", ", timings));
        TestContext.WriteLine("Saved file to generated-C# notification (ms): " + string.Join(", ", timings.Select(t => t.ToString("F1"))));
        // Existing scripts and a second IDE cannot become concurrent writers.
        using (var other = GenerationLease.TryAcquire(files.Project)) Assert.IsNull(other);
        worker.Process.StandardInput.Close();
        using var stopTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await worker.Process.WaitForExitAsync(stopTimeout.Token);
        Assert.AreEqual(0, worker.Process.ExitCode);
        using var released = GenerationLease.TryAcquire(files.Project); Assert.IsNotNull(released);
    }

    [TestMethod]
    [DataRow("Release", "true", "false", "false", false)]
    [DataRow("Debug", "false", "false", "false", false)]
    [DataRow("Debug", "true", "true", "false", false)]
    [DataRow("Debug", "true", "false", "true", false)]
    [DataRow("Debug", "", "false", "false", false)]
    [DataRow("Release", "", "false", "false", true)]
    [DataRow("Debug", "false", "false", "false", true)]
    [DataRow("Debug", "", "true", "false", true)]
    [DataRow("Debug", "", "false", "true", true)]
    public async Task DisabledAndAotProjectsDoNotGenerate(string config, string enabled, string aot, string runAot, bool referenced)
    {
        using var files = new ProjectFiles(enabled, aot, runAot);
        await using var worker = new Worker(files, new[] { "--configuration", config }.Concat(referenced ? ["--vs-referenced"] : Array.Empty<string>()).ToArray());
        await worker.WaitFor("automatic generation disabled");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await worker.Process.WaitForExitAsync(timeout.Token);
        Assert.AreEqual(0, worker.Process.ExitCode);
        Assert.IsFalse(File.Exists(files.PathOf("Page.g.cs")));
        Assert.IsFalse(File.Exists(HotReloadApplyProtocol.RequestPath(files.Project)));
        Assert.IsFalse(worker.Lines.Contains(HotReloadApplyProtocol.GeneratorReady));
    }

    [TestMethod]
    public async Task ExistingScriptLeaseIsReusedWithoutStartingASecondGenerator()
    {
        using var files = new ProjectFiles();
        using var lease = GenerationLease.TryAcquire(files.Project); Assert.IsNotNull(lease);
        await using var worker = new Worker(files);
        await worker.WaitFor("another watcher owns this project");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await worker.Process.WaitForExitAsync(timeout.Token);
        Assert.AreEqual(0, worker.Process.ExitCode);
        Assert.IsFalse(File.Exists(files.PathOf("Page.g.cs")));
        Assert.IsTrue(worker.Lines.Contains(HotReloadApplyProtocol.GeneratorReady));
        var parsed = WatchOptions.Parse([files.Project, "--", "--gpu2d"]);
        Assert.IsFalse(parsed.VsOwned); Assert.IsFalse(parsed.GenerateOnly);
        CollectionAssert.AreEqual(new[] { "--gpu2d" }, parsed.ApplicationArguments);
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public async Task CodeOnlyStartupAuthorizesReferencedLibraryXamlCssAndKeepsProjectNotificationsSeparate(bool defaultItems)
    {
        using var app = new ProjectFiles(); using var views = new ProjectFiles(enabled: "");
        using var theme = new ProjectFiles(enabled: ""); using var unrelated = new ProjectFiles();
        var appXml = XDocument.Load(app.Project);
        var libraryXml = XDocument.Load(views.Project);
        libraryXml.Descendants("TargetFramework").Single().Value = "netstandard2.0";
        libraryXml.Save(views.Project);
        if (defaultItems) { UseDefaultItems(views); UseDefaultItems(theme); }
        appXml.Descendants("DrawingStyleSource").Remove();
        appXml.Root!.Add(new XElement("ItemGroup", new XElement("ProjectReference", new XAttribute("Include", views.Project)),
            new XElement("ProjectReference", new XAttribute("Include", theme.Project))));
        appXml.Save(app.Project);
        var scope = new HotReloadProjectScope([app.Project], new Dictionary<string, string[]>
        { [app.Project] = [views.Project, theme.Project], [views.Project] = [theme.Project], [unrelated.Project] = [views.Project] });
        using (var compiler = new DrawingCompilerSession())
        {
            Assert.AreEqual(0, compiler.CompileBatch(views.PathOf("App.mxui-batch.txt")));
            Assert.AreEqual(0, compiler.CompileBatch(theme.PathOf("App.mxui-batch.txt")));
        }
        await using var startup = new Worker(app);
        await startup.WaitFor(HotReloadApplyProtocol.GeneratorReady);
        await startup.WaitFor("no compiled markup/style inputs");
        Assert.IsTrue(scope.MarkReady(app.Project));
        Assert.AreEqual(3, scope.AllowedProjects.Count()); Assert.IsFalse(scope.Allows(unrelated.Project));
        await using var viewWorker = new Worker(views, "--vs-referenced");
        await using var themeWorker = new Worker(theme, "--vs-referenced");
        await viewWorker.WaitFor("0 changed C# output"); await themeWorker.WaitFor("0 changed C# output");
        var watch = Stopwatch.StartNew();
        File.WriteAllText(views.PathOf("Page.mxaml"), "<Custom xmlns=\"using:Example\" Width=\"230\" />");
        File.WriteAllText(theme.PathOf("Style.mxcss"), "DrawingButton { width: 240; }");
        var pageOutput = defaultItems ? "Mxui/Page.mxaml.g.cs" : "Page.g.cs";
        var styleOutput = defaultItems ? "Mxui/Style.mxcss.g.cs" : "Style.g.cs";
        foreach (var (files, output) in new[] { (views, pageOutput), (theme, styleOutput) })
        {
            var path = HotReloadApplyProtocol.RequestPath(files.Project);
            HotReloadApplyRequest? request;
            while ((request = ReadRequest(path)) is null && watch.Elapsed < TimeSpan.FromSeconds(5)) await Task.Delay(10);
            Assert.IsNotNull(request);
            Assert.IsTrue(scope.Allows(request)); Assert.AreEqual(files.Project, request.Project);
            var compile = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.GetFullPath(files.PathOf(output)) };
            Assert.IsNull(HotReloadApplyProtocol.Validate(request, files.Project, compile, DateTimeOffset.UtcNow));
            Assert.IsNotNull(HotReloadApplyProtocol.Validate(request, app.Project, compile, DateTimeOffset.UtcNow));
            HotReloadApplyProtocol.WriteAtomic(HotReloadApplyProtocol.AcknowledgementPath(files.Project),
                JsonSerializer.Serialize(new HotReloadApplyAcknowledgement { Session = request.Session, Sequence = request.Sequence, Status = "command-requested", Message = "test current startup session" }));
        }
        TestContext.WriteLine($"Two referenced library saves to generation notifications: {watch.Elapsed.TotalMilliseconds:F1} ms");
        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(2));
        StringAssert.Contains(File.ReadAllText(views.PathOf(pageOutput)), "230d");
        StringAssert.Contains(File.ReadAllText(theme.PathOf(styleOutput)), "240d");
        Assert.IsFalse(File.Exists(HotReloadApplyProtocol.RequestPath(unrelated.Project)));
        Assert.IsFalse(File.Exists(app.PathOf("Page.g.cs")), "Code-only startup must not generate library markup into its own assembly.");
    }

    private static void UseDefaultItems(ProjectFiles files)
    {
        var repository = new DirectoryInfo(AppContext.BaseDirectory);
        while (repository is not null && !File.Exists(Path.Combine(repository.FullName, "Build/Mxui.Drawing.Style.props"))) repository = repository.Parent;
        Assert.IsNotNull(repository);
        var xml = XDocument.Load(files.Project);
        xml.Descendants("DrawingStyleSource").Remove();
        xml.Root!.AddFirst(new XElement("Import", new XAttribute("Project", Path.Combine(repository.FullName, "Build/Mxui.Drawing.Style.props"))));
        xml.Root.Add(new XElement("PropertyGroup", new XElement("RootNamespace", "Example")));
        xml.Root.Add(new XElement("Import", new XAttribute("Project", Path.Combine(repository.FullName, "Build/Mxui.Drawing.Style.targets"))));
        xml.Save(files.Project);
        File.WriteAllText(files.PathOf("App.mxui-batch.txt"), $"V|1\nT|{files.PathOf("types.txt")}\n" +
            $"S|{files.PathOf("Page.mxaml")}||{files.PathOf("Mxui/Page.mxaml.g.cs")}|Example|Page|\n" +
            $"S|{files.PathOf("Style.mxcss")}||{files.PathOf("Mxui/Style.mxcss.g.cs")}|Example|StyleStyles|\n");
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public async Task LiveDefaultItemsTrackNestedAddDeleteRenameAndLastFileWithoutBuilding(bool initiallyEmpty)
    {
        using var files = new ProjectFiles(enabled: "");
        UseDefaultItems(files);
        var xml = XDocument.Load(files.Project);
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Append(typeof(DrawingControl).Assembly.Location).Distinct();
        xml.Root!.Add(new XElement("ItemGroup", new XElement("Compile", new XAttribute("Include", "Custom.cs")),
            references.Select(path => new XElement("ReferencePath", new XAttribute("Include", path)))));
        xml.Save(files.Project);
        if (initiallyEmpty) { File.Delete(files.PathOf("Page.mxaml")); File.Delete(files.PathOf("Style.mxcss")); }
        else using (var compiler = new DrawingCompilerSession()) Assert.AreEqual(0, compiler.CompileBatch(files.PathOf("App.mxui-batch.txt")));
        await using var worker = new Worker(files, "--vs-referenced");
        await worker.WaitFor("0 changed C# output");
        long sequence = 0;
        async Task<HotReloadApplyRequest> Next(bool cold = false)
        {
            var watch = Stopwatch.StartNew();
            while (watch.Elapsed < TimeSpan.FromSeconds(cold ? 45 : 10))
            {
                var request = ReadRequest(HotReloadApplyProtocol.RequestPath(files.Project));
                if (request?.Sequence > sequence)
                {
                    sequence = request.Sequence;
                    HotReloadApplyProtocol.WriteAtomic(HotReloadApplyProtocol.AcknowledgementPath(files.Project),
                        JsonSerializer.Serialize(new HotReloadApplyAcknowledgement { Session = request.Session, Sequence = sequence,
                            Status = "command-requested", Message = "test structural notification" }));
                    TestContext.WriteLine($"Structural generation notification: {watch.Elapsed.TotalMilliseconds:F1} ms");
                    return request;
                }
                await Task.Delay(10);
            }
            Assert.Fail(string.Join('\n', worker.Lines)); return null!;
        }
        var source = files.PathOf("Views/New.Page.mxaml");
        Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        if (!initiallyEmpty)
        {
            var prior = File.ReadAllText(files.PathOf("Mxui/Page.mxaml.g.cs"));
            File.WriteAllText(source, "<Custom");
            await worker.WaitFor("file-set refresh failed");
            Assert.AreEqual(prior, File.ReadAllText(files.PathOf("Mxui/Page.mxaml.g.cs")));
        }
        File.WriteAllText(source, "<Custom xmlns=\"using:Example\" Width=\"270\" />");
        // A worker that started without sources has not loaded the compiler or framework types yet.
        var added = await Next(cold: initiallyEmpty);
        var output = Path.GetFullPath(files.PathOf("Mxui/Views/New.Page.mxaml.g.cs"));
        Assert.IsTrue(added.StructureChanged); Assert.IsTrue(added.Files.Any(file => file.Path == output));
        StringAssert.Contains(File.ReadAllText(output), "270d");
        StringAssert.Contains(File.ReadAllText(files.PathOf("App.mxui-types.txt")), Path.GetFullPath(source));

        File.Move(source, files.PathOf("Views/Renamed.mxaml"));
        var renamed = await Next();
        CollectionAssert.Contains(renamed.RemovedFiles, output); Assert.IsFalse(File.Exists(output));
        var renamedOutput = Path.GetFullPath(files.PathOf("Mxui/Views/Renamed.mxaml.g.cs"));
        Assert.IsTrue(renamed.Files.Any(file => file.Path == renamedOutput));
        // Deleting a whole directory must retire its generated factories too.
        Directory.Delete(files.PathOf("Views"), true);
        File.Delete(files.PathOf("Page.mxaml")); File.Delete(files.PathOf("Style.mxcss"));
        var deleted = await Next();
        Assert.AreEqual(0, deleted.Files.Length); Assert.AreEqual(initiallyEmpty ? 1 : 3, deleted.RemovedFiles.Length);
        Assert.IsFalse(File.Exists(renamedOutput));
        Assert.IsFalse(File.ReadAllText(files.PathOf("App.mxui-batch.txt")).Split('\n').Any(line => line.StartsWith("S|")));

        // The worker stays alive after the last source was deleted.
        File.WriteAllText(files.PathOf("Style.mxcss"), "DrawingButton { width: 310; }");
        var restored = await Next();
        StringAssert.Contains(File.ReadAllText(restored.Files.Single().Path), "310d");
        Assert.AreEqual(0, restored.RemovedFiles.Length);
        Assert.IsFalse(worker.Process.HasExited);
    }

    [TestMethod]
    public async Task ScriptLeaseCannotBypassStartupAotEligibility()
    {
        using var app = new ProjectFiles(aot: "true");
        using var lease = GenerationLease.TryAcquire(app.Project); Assert.IsNotNull(lease);
        await using var startup = new Worker(app);
        await startup.WaitFor("automatic generation disabled");
        Assert.IsFalse(startup.Lines.Contains(HotReloadApplyProtocol.GeneratorReady));
        Assert.IsFalse(File.Exists(HotReloadApplyProtocol.RequestPath(app.Project)));
    }
}
