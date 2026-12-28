using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTreeNotificationOrderContractTests
{
    private sealed class OrderedNode : DrawingPanel
    {
        internal static readonly BindableProperty ToneProperty = BindableProperty.Create<OrderedNode, int>(
            "OrderedInheritedTone", 0, inherits: true,
            propertyChanged: (node, _, _) => node.Log?.Add("inherited"));
        internal List<string>? Log;
        protected override void OnReleaseDrawingResources()
        {
            Log?.Add("release");
            base.OnReleaseDrawingResources();
        }
    }

    private static void Observe(OrderedNode node, List<string> log)
    {
        node.Log = log;
        node.VisualRootChanged += (_, _) => log.Add("visual-root");
        node.LogicalRootChanged += (_, _) => log.Add("logical-root");
        node.VisualParentChanged += (_, _) => log.Add("visual-parent");
        node.LogicalParentChanged += (_, _) => log.Add("logical-parent");
        node.TemplatedParentChanged += (_, _) => log.Add("templated-parent");
        node.AncestryChanged += (_, _) => log.Add("ancestry");
        node.Loaded += (_, _) => log.Add("loaded");
        node.Unloaded += (_, _) => log.Add("unloaded");
    }

    [TestMethod]
    public void MountedAddAndRemove_UseStableCommittedNotificationOrder()
    {
        using var root = new DrawingScene(); using var owner = new OrderedNode(); using var child = new OrderedNode();
        root.Children.Add(owner);
        owner.SetValue(OrderedNode.ToneProperty, 7);
        root.OnLoaded();
        var log = new List<string>(); Observe(child, log);
        owner.Children.Add(child);
        CollectionAssert.AreEqual(new[]
        {
            "visual-root", "logical-root", "inherited", "visual-parent",
            "logical-parent", "ancestry", "loaded"
        }, log);

        log.Clear();
        owner.Children.Remove(child);
        CollectionAssert.AreEqual(new[]
        {
            "visual-root", "logical-root", "inherited", "visual-parent",
            "logical-parent", "unloaded", "release", "ancestry"
        }, log);
    }

    [TestMethod]
    public void LogicalAndTemplateChanges_UseRootInheritanceParentAncestryOrder()
    {
        using var root = new DrawingScene(); using var owner = new OrderedNode(); using var child = new OrderedNode();
        root.Children.Add(owner); owner.SetValue(OrderedNode.ToneProperty, 5); root.OnLoaded();
        var log = new List<string>(); Observe(child, log);
        owner.LogicalOnlyChildren.Add(child);
        CollectionAssert.AreEqual(new[] { "logical-root", "inherited", "logical-parent", "ancestry" }, log);
        owner.LogicalOnlyChildren.Remove(child);
        log.Clear();
        DrawingTree.SetTemplatedParent(child, owner);
        CollectionAssert.AreEqual(new[] { "logical-root", "inherited", "templated-parent", "ancestry" }, log);
    }

    [TestMethod]
    public void ThrowingObserver_DoesNotSkipLaterObserversOrNotificationKinds()
    {
        using var root = new DrawingScene(); using var child = new OrderedNode();
        root.OnLoaded();
        var log = new List<string>(); Observe(child, log);
        EventHandler<DrawingParentChangedEventArgs> throwing = (_, _) =>
            throw new InvalidOperationException("parent observer");
        child.VisualParentChanged += throwing;
        child.VisualParentChanged += (_, _) => log.Add("later-parent-observer");
        Assert.ThrowsExactly<InvalidOperationException>(() => root.Children.Add(child));
        Assert.IsTrue(log.Contains("later-parent-observer"));
        Assert.IsTrue(log.Contains("logical-parent"));
        Assert.IsTrue(log.Contains("ancestry"));
        Assert.IsTrue(log.Contains("loaded"));
        Assert.AreSame(root, child.VisualParent);
        child.VisualParentChanged -= throwing;
    }

    [TestMethod]
    public void MultipleNotificationFailures_AreReturnedAfterBatchCompletes()
    {
        using var root = new DrawingScene(); using var child = new OrderedNode();
        root.OnLoaded();
        var loaded = false;
        EventHandler<DrawingParentChangedEventArgs> first = (_, _) => throw new InvalidOperationException("first");
        EventHandler<DrawingParentChangedEventArgs> second = (_, _) => throw new ArgumentException("second");
        child.VisualParentChanged += first;
        child.VisualParentChanged += second;
        child.Loaded += (_, _) => loaded = true;
        var error = Assert.ThrowsExactly<AggregateException>(() => root.Children.Add(child));
        Assert.AreEqual(2, error.InnerExceptions.Count);
        Assert.IsTrue(loaded);
        Assert.AreSame(root, child.VisualParent);
        child.VisualParentChanged -= first;
        child.VisualParentChanged -= second;
    }

    [TestMethod]
    public void ReparentInFirstObserver_StopsRemainingObserversForStaleGeneration()
    {
        using var first = new DrawingScene(); using var second = new DrawingScene(); using var child = new OrderedNode();
        first.OnLoaded(); second.OnLoaded();
        var observed = new List<IDrawingElement?>();
        child.VisualParentChanged += (_, e) =>
        {
            if (!ReferenceEquals(e.NewParent, first)) return;
            first.Children.Remove(child);
            second.Children.Add(child);
        };
        child.VisualParentChanged += (_, e) => { if (e.NewParent is not null) observed.Add(e.NewParent); };
        first.Children.Add(child);
        Assert.AreSame(second, child.VisualParent);
        CollectionAssert.AreEqual(new IDrawingElement?[] { second }, observed);
    }

    [TestMethod]
    public void MultipleRootObserverFailures_AreAggregatedAndParentNotificationStillRuns()
    {
        using var root = new DrawingScene(); using var child = new OrderedNode();
        root.OnLoaded();
        var parentNotified = false;
        EventHandler<DrawingRootChangedEventArgs> first = (_, _) => throw new InvalidOperationException("root one");
        EventHandler<DrawingRootChangedEventArgs> second = (_, _) => throw new ArgumentException("root two");
        child.VisualRootChanged += first;
        child.VisualRootChanged += second;
        child.VisualParentChanged += (_, _) => parentNotified = true;

        var error = Assert.ThrowsExactly<AggregateException>(() => root.Children.Add(child));

        Assert.AreEqual(2, error.InnerExceptions.Count);
        Assert.IsTrue(parentNotified);
        child.VisualRootChanged -= first;
        child.VisualRootChanged -= second;
    }
}
