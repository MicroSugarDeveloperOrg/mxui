using System.Diagnostics;
using System.Text.Json;
using MicroSugar.Mxui.HotReload.Watch;
using MicroSugar.Mxui.Ide.HotReload;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HotReloadWatch.Tests;

[TestClass]
[DoNotParallelize]
public sealed class BridgeAndProjectItemsTests
{
    private sealed class Files : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "mxui-ide-apply-" + Guid.NewGuid().ToString("N"));
        public Files() => Directory.CreateDirectory(Root);
        public string PathOf(string name) => Path.Combine(Root, name);
        public string Write(string name, string value) { var path = PathOf(name); Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, value); return path; }
        public void Dispose() => Directory.Delete(Root, true);
    }
    [TestMethod]
    [DataRow("valid")]
    [DataRow("wrong-project")]
    [DataRow("expired")]
    [DataRow("future")]
    [DataRow("unknown-file")]
    [DataRow("edited-again")]
    [DataRow("empty")]
    [DataRow("wrong-version")]
    public void CompletionPolicyChecksProjectFreshnessMembershipAndContent(string scenario)
    {
        using var files = new Files();
        var project = files.PathOf("App.csproj"); var output = files.Write("Page.g.cs", "class Page {}");
        var request = new HotReloadApplyRequest
        { Session = Guid.NewGuid().ToString("N"), Sequence = 1, Project = project, CreatedUtc = DateTimeOffset.UtcNow,
            Files = [new HotReloadGeneratedFile { Path = output, Hash = HotReloadApplyProtocol.HashFile(output) }] };
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { output };
        switch (scenario)
        {
            case "wrong-project": request.Project = files.PathOf("Other.csproj"); break;
            case "expired": request.CreatedUtc -= TimeSpan.FromSeconds(31); break;
            case "future": request.CreatedUtc += TimeSpan.FromSeconds(6); break;
            case "unknown-file": allowed.Clear(); break;
            case "edited-again": File.WriteAllText(output, "class NewPage {}"); break;
            case "empty": request.Files = []; break;
            case "wrong-version": request.Version = 2; break;
        }
        Assert.AreEqual(scenario == "valid", HotReloadApplyProtocol.Validate(request, project, allowed, DateTimeOffset.UtcNow) is null);
    }
    [TestMethod]
    public void RepeatedAndOutOfOrderNotificationsAreIgnored()
    {
        var cursor = new HotReloadApplyCursor(); var session = Guid.NewGuid();
        Assert.IsTrue(cursor.TryAdvance(session.ToString("N"), 1));
        Assert.IsFalse(cursor.TryAdvance(session.ToString("D"), 1));
        Assert.IsTrue(cursor.TryAdvance(session.ToString("D"), 3));
        Assert.IsFalse(cursor.TryAdvance(session.ToString("N"), 2));
        Assert.IsFalse(cursor.TryAdvance("invalid", 9));
        Assert.IsTrue(cursor.TryAdvance(Guid.NewGuid().ToString("N"), 1));
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < 10000; i++) Assert.IsFalse(cursor.TryAdvance(session.ToString("N"), 3));
        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(1));
    }

    [TestMethod, DataRow("valid"), DataRow("unknown"), DataRow("recreated"), DataRow("not-generated"), DataRow("not-structural")]
    public void RemovedOutputsRequireKnownGeneratedCompileMembership(string scenario)
    {
        using var files = new Files();
        var project = files.PathOf("App.csproj");
        var removed = files.PathOf(scenario == "not-generated" ? "User.cs" : "Page.g.cs");
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { removed };
        if (scenario == "unknown") known.Clear();
        if (scenario == "recreated") File.WriteAllText(removed, "user changes");
        var request = new HotReloadApplyRequest { Session = Guid.NewGuid().ToString("N"), Sequence = 1,
            Project = project, CreatedUtc = DateTimeOffset.UtcNow, RemovedFiles = [removed], StructureChanged = scenario != "not-structural" };
        Assert.AreEqual(scenario == "valid", HotReloadApplyProtocol.Validate(request, project,
            new HashSet<string>(), DateTimeOffset.UtcNow, known) is null);
    }

    [TestMethod]
    public void PendingRemovalCannotResurrectAnOlderOutputAndRecreationSupersedesRemoval()
    {
        var updates = new HotReloadProjectUpdates();
        var path = Path.GetFullPath("Page.g.cs");
        var first = new HotReloadApplyRequest { Files = [new HotReloadGeneratedFile { Path = path, Hash = "old" }] };
        updates.Record(first);
        var removal = new HotReloadApplyRequest { RemovedFiles = [path], StructureChanged = true };
        updates.Record(removal);
        Assert.AreEqual(0, removal.Files.Length);
        var unrelated = new HotReloadApplyRequest { Files = [new HotReloadGeneratedFile { Path = Path.GetFullPath("Other.g.cs"), Hash = "new" }] };
        updates.Record(unrelated);
        CollectionAssert.AreEqual(new[] { path }, unrelated.RemovedFiles);
        var recreation = new HotReloadApplyRequest { Files = [new HotReloadGeneratedFile { Path = path, Hash = "recreated" }] };
        updates.Record(recreation);
        Assert.AreEqual(0, recreation.RemovedFiles.Length);
        Assert.AreEqual(2, recreation.Files.Length);
        updates.CommandRequested(recreation);
        var next = new HotReloadApplyRequest(); updates.Record(next);
        Assert.IsFalse(next.StructureChanged); Assert.AreEqual(0, next.Files.Length);
    }
    [TestMethod]
    public async Task WatcherReceivesOnlyMatchingIdeAcknowledgement()
    {
        using var files = new Files();
        var project = files.PathOf("App.csproj"); var output = files.Write("Page.g.cs", "class Page {}");
        var notifier = new VsHotReloadNotifier(project);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var receiver = Task.Run(async () =>
        {
            var path = HotReloadApplyProtocol.RequestPath(project);
            while (!File.Exists(path)) await Task.Delay(10, timeout.Token);
            var request = JsonSerializer.Deserialize<HotReloadApplyRequest>(File.ReadAllText(path))!;
            Assert.AreEqual(1, request.Sequence); Assert.AreEqual(project, request.Project);
            Assert.AreEqual(HotReloadApplyProtocol.HashFile(output), request.Files.Single().Hash);
            HotReloadApplyProtocol.WriteAtomic(HotReloadApplyProtocol.AcknowledgementPath(project),
                JsonSerializer.Serialize(new HotReloadApplyAcknowledgement { Session = request.Session, Sequence = request.Sequence, Status = "command-requested", Message = "test IDE accepted" }));
        }, timeout.Token);
        await notifier.NotifyAsync([output], timeout.Token); await receiver;
    }
    [TestMethod]
    [DataRow("Nested")]
    [DataRow("Folder")]
    public async Task GeneratedItemLinksFollowSourceFoldersAndAvoidXamlCssNameCollisions(string layout)
    {
        using var files = new Files();
        var repository = FindRepository(); var targets = Path.Combine(repository, "Build/Mxui.Drawing.Style.targets");
        var project = files.Write("App.proj", $"""
            <Project><PropertyGroup><MxuiGeneratedCodeLayout>{layout}</MxuiGeneratedCodeLayout></PropertyGroup>
            <ItemGroup>
              <MxuiXaml Include="Views/Pages/Editor.mxaml"><OutputFile>obj/Editor.g.cs</OutputFile></MxuiXaml>
              <MxuiCss Include="Views/Pages/Editor.mxcss"><OutputFile>obj/Style.g.cs</OutputFile></MxuiCss>
              <MxuiXaml Include="Other/Editor.mxaml"><OutputFile>obj/Other.g.cs</OutputFile></MxuiXaml>
              <MxuiXaml Include="../Shared/Physical.mxaml"><Link>Views/Linked/Alias.mxaml</Link><OutputFile>obj/Linked.g.cs</OutputFile></MxuiXaml>
            </ItemGroup><Import Project="{System.Security.SecurityElement.Escape(targets)}" /></Project>
            """);
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var argument in new[] { "msbuild", project, "-nologo", "-getItem:Compile" }) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20)); await process.WaitForExitAsync(timeout.Token);
        Assert.AreEqual(0, process.ExitCode, await stderr);
        using var json = JsonDocument.Parse(await stdout);
        var items = json.RootElement.GetProperty("Items").GetProperty("Compile").EnumerateArray().ToArray();
        var links = items.Select(item => item.GetProperty("Link").GetString()!.Replace('\\', '/')).ToArray();
        var prefix = layout == "Folder" ? "Generated/Mxui/" : "";
        CollectionAssert.AreEqual(new[] { prefix + "Views/Pages/Editor.mxaml.g.cs", prefix + "Other/Editor.mxaml.g.cs", prefix + "Views/Linked/Alias.mxaml.g.cs", prefix + "Views/Pages/Editor.mxcss.g.cs" }, links);
        Assert.AreEqual(layout == "Nested" ? "Alias.mxaml" : "", items[2].GetProperty("DependentUpon").GetString());
        Assert.AreEqual(4, links.Distinct().Count());
    }
    private static string FindRepository()
    {
        for (var directory = AppContext.BaseDirectory; directory is not null; directory = Path.GetDirectoryName(directory))
            if (File.Exists(Path.Combine(directory, "Build/Mxui.Drawing.Style.targets"))) return directory;
        throw new DirectoryNotFoundException("Repository root missing.");
    }

    [TestMethod]
    public void ProjectsInSameDirectoryHaveIndependentLeasesAndNotificationPaths()
    {
        using var files = new Files();
        var first = files.PathOf("App.csproj"); var second = files.PathOf("Views.csproj");
        using var firstLease = GenerationLease.TryAcquire(first);
        using var secondLease = GenerationLease.TryAcquire(second);
        Assert.IsNotNull(firstLease); Assert.IsNotNull(secondLease);
        Assert.AreNotEqual(HotReloadApplyProtocol.RequestPath(first), HotReloadApplyProtocol.RequestPath(second));
        Assert.AreNotEqual(HotReloadApplyProtocol.AcknowledgementPath(first), HotReloadApplyProtocol.AcknowledgementPath(second));
    }

    [TestMethod]
    public async Task AtomicNotificationReplacementCanRunAlongsideSnapshotReaders()
    {
        using var files = new Files(); var path = files.PathOf("completed.json");
        HotReloadApplyProtocol.WriteAtomic(path, "0");
        var writes = Task.Run(() => { for (var i = 1; i <= 100; i++) HotReloadApplyProtocol.WriteAtomic(path, i.ToString()); });
        var reads = Task.Run(() =>
        {
            for (var i = 0; i < 200; i++)
            {
                try { Assert.IsTrue(int.TryParse(HotReloadApplyProtocol.ReadText(path), out _)); }
                catch (IOException) { /* A publisher's transient OS lock is retried by async peers. */ }
            }
        });
        await Task.WhenAll(writes, reads);
        Assert.AreEqual("100", HotReloadApplyProtocol.ReadText(path));
    }

    [TestMethod]
    public void ScriptCanWatchAClassLibraryAndRunItsReferencingApplicationWithGpuArguments()
    {
        using var files = new Files();
        var library = files.Write("Views.csproj", "<Project />");
        var application = files.Write("App.csproj", "<Project />");
        var regular = WatchOptions.Parse([library, "--run-project", application, "--", "--gpu2d"]);
        Assert.AreEqual(library, regular.Project); Assert.AreEqual(application, regular.RunProject);
        Assert.IsFalse(regular.GenerateOnly); CollectionAssert.AreEqual(new[] { "--gpu2d" }, regular.ApplicationArguments);
        var vs = WatchOptions.Parse([library, "--run-project", application, "--generate-only", "--vs-auto-apply"]);
        Assert.IsTrue(vs.GenerateOnly); Assert.IsTrue(vs.AutoApply);
        Assert.AreEqual(library, WatchOptions.Parse([library]).RunProject);
        Assert.ThrowsExactly<ArgumentException>(() => WatchOptions.Parse([library, "--vs-owned", "--generate-only", "--vs-auto-apply", "--run-project", application]));
    }
    [TestMethod]
    public void VsCodeOwnedAliasesKeepLegacyVsAndScriptContracts()
    {
        using var files = new Files();
        var project = files.Write("App.csproj", "<Project />");
        var options = WatchOptions.Parse([project, "--generate-only", "--ide-owned", "--ide-auto-apply", "--ide", "VSCode", "--ide-referenced", "--framework", "net10.0"]);
        Assert.AreEqual("VSCode", options.Ide); Assert.IsTrue(options.VsOwned); Assert.IsTrue(options.AutoApply); Assert.IsTrue(options.Referenced);
        CollectionAssert.Contains(options.BuildProperties, "-p:TargetFramework=net10.0");
        Assert.AreEqual("VS", WatchOptions.Parse([project, "--generate-only", "--vs-owned", "--vs-auto-apply"]).Ide);
        Assert.ThrowsExactly<ArgumentException>(() => WatchOptions.Parse([project, "--ide", "unknown"]));
        Assert.ThrowsExactly<ArgumentException>(() => WatchOptions.Parse([project, "--ide-owned"]));
    }

}
