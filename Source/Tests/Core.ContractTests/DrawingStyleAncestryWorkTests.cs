using System.Runtime.CompilerServices;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingStyleAncestryWorkTests
{
    private sealed class Node : IStyleable
    {
        internal IStyleable? Parent;
        internal Action? OnParentRead;
        public string? StyleId { get; set; }
        public Type StyleKey => typeof(Node);
        public ICollection<string> StyleClasses { get; } = new HashSet<string>();
        public IReadOnlyCollection<string> StyleStates => Array.Empty<string>();
        public IStyleable? StyleParent { get { OnParentRead?.Invoke(); return Parent; } }
        public event EventHandler? StyleChanged { add { } remove { } }
    }

    private static DrawingStyleSheet Sheet(DrawingStyleSelector selector)
        => new([new DrawingStyleRule(selector, [new DrawingStyleSetter(DrawingElement.WidthProperty, 20d)])]);

    [TestCategory("Performance")]
    [TestMethod]
    public void RepeatedDeepMatchingHasBoundedTemporaryAllocations()
    {
        var root = new Node { StyleId = "root" };
        var leaf = root;
        for (var index = 0; index < 20; index++) leaf = new Node { Parent = leaf };
        var sheet = Sheet(DrawingStyleSelector.Any.DescendantOf(DrawingStyleSelector.ForId("root")));
        for (var index = 0; index < 30; index++) Assert.AreEqual(1, sheet.Match(leaf, root).Count);
        var start = GC.GetAllocatedBytesForCurrentThread();
        var matches = 0;
        for (var index = 0; index < 1000; index++) matches += sheet.Match(leaf, root).Count;
        var bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Console.WriteLine($"1000 scoped matches through 20 ancestors: {bytes} bytes.");
        Assert.AreEqual(1000, matches);
        Assert.IsTrue(bytes < 180000, $"Ancestor traversal exceeded its temporary allocation budget: {bytes} bytes.");
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void RepeatedScopeRankingAndTemplateChecksHaveBoundedTemporaryAllocations()
    {
        using var root = new DrawingPanel { Theme = null };
        var parent = root;
        for (var index = 0; index < 20; index++)
        {
            var child = new DrawingPanel { Theme = null };
            parent.Children.Add(child);
            parent = child;
        }
        using var target = new DrawingButton { Theme = null };
        parent.Children.Add(target);
        using var session = new DrawingStyleSession(Sheet(DrawingStyleSelector.Any), target, root);
        for (var index = 0; index < 30; index++)
        { _ = session.ScopeDistance; _ = DrawingStyleSelector.ForTemplatePart.Matches(target); }
        var start = GC.GetAllocatedBytesForCurrentThread();
        var distance = 0;
        var parts = 0;
        for (var index = 0; index < 1000; index++)
        {
            distance += session.ScopeDistance;
            if (DrawingStyleSelector.ForTemplatePart.Matches(target)) parts++;
        }
        var bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Console.WriteLine($"1000 scope rankings and template checks through 21 ancestors: {bytes} bytes.");
        Assert.AreEqual(21000, distance);
        Assert.AreEqual(0, parts);
        Assert.IsTrue(bytes < 128000, $"Ranking/template traversal exceeded its temporary allocation budget: {bytes} bytes.");
        parent.Children.Remove(target);
        Assert.AreEqual(-1, session.ScopeDistance);
        root.Children.Add(target);
        Assert.AreEqual(1, session.ScopeDistance);
    }

    [TestMethod]
    public void NestedAncestrySelectorsAndReentrantMatchingUseIndependentWalks()
    {
        var root = new Node { StyleId = "root" };
        var branch = new Node { Parent = root, StyleId = "branch" };
        var leaf = new Node { Parent = branch };
        var ancestor = DrawingStyleSelector.ForId("branch").DescendantOf(DrawingStyleSelector.ForId("root"));
        var sheet = Sheet(DrawingStyleSelector.Any.DescendantOf(ancestor));
        var nestedSheet = Sheet(DrawingStyleSelector.Any.DescendantOf(DrawingStyleSelector.ForId("root")));
        var reentering = false;
        leaf.OnParentRead = () =>
        {
            if (reentering) return;
            reentering = true;
            try { Assert.AreEqual(1, nestedSheet.Match(leaf, root).Count); }
            finally { reentering = false; }
        };
        Assert.AreEqual(1, sheet.Match(leaf, root).Count);
        leaf.OnParentRead = null;
        root.StyleId = "changed";
        Assert.AreEqual(0, sheet.Match(leaf, root).Count);
        root.StyleId = "root";
        branch.Parent = null;
        Assert.AreEqual(0, sheet.Match(leaf, root).Count);
        branch.Parent = root;
        Assert.AreEqual(1, sheet.Match(leaf, root).Count);
    }

    [TestMethod]
    public void CyclesAndScopeBoundariesRemainBounded()
    {
        var first = new Node();
        var second = new Node { Parent = first, StyleId = "second" };
        first.Parent = second;
        var missing = new Node { StyleId = "missing" };
        var sheet = Sheet(DrawingStyleSelector.Any.DescendantOf(DrawingStyleSelector.ForId("second")));
        Assert.AreEqual(0, sheet.Match(first, missing).Count);
        Assert.AreEqual(1, sheet.Match(first, second).Count);
        Assert.AreEqual(0, sheet.Match(first, first).Count);
        Assert.IsFalse(DrawingStyleSelector.ForTemplatePart.Matches(first));
        second.StyleId = "changed";
        Assert.AreEqual(0, sheet.Match(first).Count);
    }

    [TestMethod]
    public void CompletedAndThrowingWalksDoNotRetainTargets()
    {
        var normal = MatchTemporaryGraph(false);
        var throwing = MatchTemporaryGraph(true);
        for (var index = 0; index < 3; index++)
        { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(normal.IsAlive, "Completed traversal must release every visited node.");
        Assert.IsFalse(throwing.IsAlive, "Exceptional traversal must release every visited node.");
        var root = new Node { StyleId = "root" };
        Assert.AreEqual(1, Sheet(DrawingStyleSelector.Any.DescendantOf(DrawingStyleSelector.ForId("root")))
            .Match(new Node { Parent = root }, root).Count);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference MatchTemporaryGraph(bool throwing)
    {
        var root = new Node { StyleId = "root" };
        var leaf = new Node { Parent = root };
        var sheet = Sheet(DrawingStyleSelector.Any.DescendantOf(DrawingStyleSelector.ForId("root")));
        if (throwing)
        {
            leaf.OnParentRead = () => throw new InvalidOperationException("parent lookup");
            Assert.ThrowsExactly<InvalidOperationException>(() => sheet.Match(leaf));
            Assert.ThrowsExactly<InvalidOperationException>(() => sheet.Match(leaf, root));
            Assert.ThrowsExactly<InvalidOperationException>(() => DrawingStyleSelector.ForTemplatePart.Matches(leaf));
        }
        else
        {
            Assert.AreEqual(1, sheet.Match(leaf, root).Count);
            Assert.IsFalse(DrawingStyleSelector.ForTemplatePart.Matches(leaf));
        }
        return new WeakReference(leaf);
    }
}
