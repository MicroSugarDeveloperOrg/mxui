using System.Diagnostics;
using MicroSugar.Mxui.Ide.HotReload;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HotReloadWatch.Tests;

[TestClass]
public sealed class ProjectScopeTests
{
    public TestContext TestContext { get; set; } = null!;
    private static string Project(string name) => Path.Combine(Path.GetTempPath(), "mxui-project-scope", name + ".csproj");

    [TestMethod]
    public void TransitiveDiamondReferencesAuthorizeOnceAndExcludeUnrelatedProjects()
    {
        var app = Project("App"); var views = Project("Views"); var theme = Project("Theme"); var common = Project("Common"); var unrelated = Project("Unrelated");
        var scope = new HotReloadProjectScope([app], new Dictionary<string, string[]>
        { [app] = [views, theme], [views] = [common], [theme] = [common], [unrelated] = [app] });
        Assert.IsFalse(scope.Allows(views), "A project reference alone cannot bypass the root Debug/AOT evaluation.");
        Assert.IsFalse(scope.MarkReady(common), "A library cannot authorize a startup session.");
        Assert.IsTrue(scope.MarkReady(app)); Assert.IsFalse(scope.MarkReady(app));
        CollectionAssert.AreEquivalent(new[] { app, views, theme, common }, scope.AllowedProjects.ToArray());
        Assert.IsFalse(scope.Allows(unrelated));
    }

    [TestMethod]
    public void IndependentStartupProjectsRequireTheirOwnEligibilityAndNewSessionsResetAuthorization()
    {
        var first = Project("First"); var second = Project("Second"); var library = Project("Library");
        var edges = new Dictionary<string, string[]> { [first] = [], [second] = [library] };
        var scope = new HotReloadProjectScope([first, second], edges);
        scope.MarkReady(first); Assert.IsFalse(scope.Allows(library));
        scope.MarkReady(second); Assert.IsTrue(scope.Allows(library));
        var restart = DateTimeOffset.UtcNow;
        var nextSession = new HotReloadProjectScope([first], edges, restart);
        nextSession.MarkReady(first); Assert.IsFalse(nextSession.Allows(library));
        Assert.IsFalse(nextSession.Allows(new HotReloadApplyRequest { Project = first, CreatedUtc = restart.AddMilliseconds(-1) }));
        Assert.IsTrue(nextSession.Allows(new HotReloadApplyRequest { Project = first, CreatedUtc = restart }));
    }

    [TestMethod]
    public void CyclesAreBoundedAndCallerMutationCannotExpandAnExistingSession()
    {
        var app = Project("App"); var library = Project("Library"); var unrelated = Project("Unrelated");
        var dependencies = new[] { library };
        var edges = new Dictionary<string, string[]> { [app] = dependencies, [library] = [app] };
        var scope = new HotReloadProjectScope([app], edges);
        dependencies[0] = unrelated; edges[library] = [unrelated];
        scope.MarkReady(app);
        CollectionAssert.AreEquivalent(new[] { app, library }, scope.AllowedProjects.ToArray());
        Assert.IsFalse(scope.Allows(unrelated));
    }

    [TestMethod]
    public void ThousandProjectGraphMeetsSessionStartupBudget()
    {
        var edges = Enumerable.Range(0, 1000).ToDictionary(i => Project(i.ToString()), i =>
            i < 998 ? new[] { Project((i + 1).ToString()), Project((i + 2).ToString()) } : Array.Empty<string>());
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < 20; i++)
        {
            var scope = new HotReloadProjectScope([Project("0")], edges);
            scope.MarkReady(Project("0")); Assert.AreEqual(1000, scope.AllowedProjects.Count());
        }
        TestContext.WriteLine($"20 reference-scope snapshots, 1000 projects: {watch.Elapsed.TotalMilliseconds:F1} ms");
        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(1));
    }

    [TestMethod]
    public void LaterLibrarySaveRetainsAllDirtyOutputsAndCompletionDoesNotLoseNewerChanges()
    {
        var updates = new HotReloadProjectUpdates();
        var page = Project("Page.g"); var style = Project("Style.g");
        HotReloadApplyRequest Request(string file, string hash) => new() { Files = [new HotReloadGeneratedFile { Path = file, Hash = hash }] };
        var first = Request(page, "page1"); updates.Record(first);
        var second = Request(style, "style1"); updates.Record(second);
        Assert.IsFalse(updates.IsCurrent(first)); Assert.IsTrue(updates.IsCurrent(second));
        Assert.AreEqual(2, second.Files.Length);
        var newer = Request(page, "page2"); updates.Record(newer);
        updates.CommandRequested(second); // A reentrant VS command completed the older snapshot.
        var last = Request(style, "style2"); updates.Record(last);
        Assert.AreEqual("page2", last.Files.Single(file => file.Path == page).Hash);
        Assert.AreEqual("style2", last.Files.Single(file => file.Path == style).Hash);
        updates.CommandRequested(last);
        var next = Request(style, "style3"); updates.Record(next);
        Assert.AreEqual(1, next.Files.Length);
        updates.Clear(); Assert.IsFalse(updates.IsCurrent(next));
    }
}
