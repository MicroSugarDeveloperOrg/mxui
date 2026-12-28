using System.Collections;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public class DrawingTreeLazyRefreshWorkContractTests
{
    public TestContext TestContext { get; set; } = null!;
    private IMxuiApplication? _application;
    [TestInitialize] public void Isolate()
    { _application = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!; }
    [TestCleanup] public void Restore() => MxuiApplication.SharedApplication = _application!;

    [TestMethod]
    [DataRow(false, false)] [DataRow(false, true)] [DataRow(true, false)] [DataRow(true, true)]
    public async Task LazyCompletionPublishesExactlyOneRefreshAndNoDuplicateExpansion(bool explicitNode, bool preExpanded)
    {
        using var node = new DrawingTreeViewItem { Header = "Lazy children" };
        var item = explicitNode ? (object)node : new object();
        var pending = new TaskCompletionSource<IEnumerable?>(); var loads = 0;
        using var tree = new DrawingTreeView { ItemsSource = new[] { item }, Dispatcher = new ImmediateDispatcher(), HasUnloadedChildren = candidate => ReferenceEquals(candidate, item),
            LoadChildrenAsync = (_, _) => { loads++; return pending.Task; } };
        var expanded = 0; tree.ItemExpanded += (_, _) => expanded++;
        if (preExpanded) tree.SetIsExpanded(item, true);
        var operation = tree.ExpandAsync(item); Assert.AreEqual(1, loads);
        var saved = RenderPerformanceDiagnostics.Sink; var refreshes = 0; var commits = 0;
        RenderPerformanceDiagnostics.Sink = (stage, _, _) => { if (stage == "Tree.Refresh") refreshes++; if (stage == "Tree.Load.Commit") commits++; };
        try
        {
            // Deliver inline on the originating thread; this is a detached pure
            // managed tree, not a worker-thread publication or device test.
            pending.SetResult(new[] { "Loaded A", "Loaded B" });
            Assert.IsTrue(await operation); Assert.AreEqual(3, tree.VisibleItemCount);
            Assert.AreEqual(1, refreshes); Assert.AreEqual(1, commits); Assert.AreEqual(1, expanded);
            Assert.IsTrue(await tree.ExpandAsync(item)); Assert.AreEqual(1, loads); Assert.AreEqual(1, refreshes);
            TestContext.WriteLine($"Lazy commit ({explicitNode}/{preExpanded}): {refreshes} refresh, {expanded} expansion event, {loads} loader call.");
        }
        finally { RenderPerformanceDiagnostics.Sink = saved; }
    }

    private sealed class ImmediateDispatcher : IMxuiDispatcher
    {
        public bool IsInvokeRequired => false;
        public void Invoke(Action action) => action();
        public Task InvokeAsync(Action action, CancellationToken cancellationToken = default)
        { cancellationToken.ThrowIfCancellationRequested(); action(); return Task.CompletedTask; }
        public Task<T> InvokeAsync<T>(Func<T> action, CancellationToken cancellationToken = default)
        { cancellationToken.ThrowIfCancellationRequested(); return Task.FromResult(action()); }
        public Task<T> InvokeAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken = default)
        { cancellationToken.ThrowIfCancellationRequested(); return action(); }
    }

    [TestMethod]
    public void ImmediateLazyExpansionPublishesSettledTreeWithoutIntermediateSceneNotifications()
    {
        using var node = new DrawingTreeViewItem { Header = "Lazy children" };
        using var tree = new DrawingTreeView { Height = 240, HasUnloadedChildren = candidate => ReferenceEquals(candidate, node),
            LoadChildrenAsync = (_, _) => Task.FromResult<IEnumerable?>(new[] { "Loaded A", "Loaded B" }) };
        tree.Items.Add(node);
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        scene.Children.Add(tree); scene.Arrange(new Rect(0, 0, 240, 240)); scene.OnLoaded();
        var notifications = 0; var intermediate = 0; var expanded = 0;
        scene.Invalidated += (_, _) => { notifications++; if (tree.VisibleItemCount != 3) intermediate++; };
        tree.ItemExpanded += (_, _) => expanded++;
        tree.SetIsExpanded(node, true);
        TestContext.WriteLine($"Immediate lazy expansion: {notifications} scene notifications, {intermediate} intermediate publications, {expanded} expansion events.");
        Assert.AreEqual(3, tree.VisibleItemCount); Assert.AreEqual(1, expanded);
        Assert.AreEqual(0, intermediate); Assert.IsTrue(notifications <= 2);
    }

    [TestMethod]
    public void SharedExampleLazyLoaderIsImmediatelyCompletedAndHasNoArtificialDelay()
    {
        using var sample = new MicroSugar.Mxui.RenderSample.RenderSampleInteractions();
        var stack = (DrawingStack)sample.Children[0];
        var tree = stack.Children.OfType<DrawingTreeView>().Single();
        var lazy = tree.Items.OfType<DrawingTreeViewItem>().Single(item => Equals(item.Header, "Lazy children"));
        var operation = tree.LoadChildrenAsync!(lazy, CancellationToken.None);
        Assert.IsTrue(operation.IsCompletedSuccessfully);
        CollectionAssert.AreEqual(new[] { "Loaded A", "Loaded B" }, operation.Result!.Cast<string>().ToArray());
    }
}
