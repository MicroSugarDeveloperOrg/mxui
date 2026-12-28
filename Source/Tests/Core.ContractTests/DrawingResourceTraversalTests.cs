using System.Runtime.CompilerServices;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingResourceTraversalTests
{
    private sealed class SharedNode : DrawingBorder, IDrawingElement
    {
        private static readonly DrawingResourceDictionary Shared = new();
        DrawingResourceDictionary IDrawingElement.Resources => Shared;
    }
    private static void Changed(object? sender, DrawingResourceChangedEventArgs args) { }
    private sealed class ScopeNode : IStyleable
    {
        public Type StyleKey => typeof(ScopeNode);
        public string? StyleId { get; set; }
        public ICollection<string> StyleClasses { get; } = new List<string>();
        public IReadOnlyCollection<string> StyleStates => Array.Empty<string>();
        public IStyleable? StyleParent { get; set; }
        public event EventHandler? StyleChanged { add { } remove { } }
    }
    [TestCategory("Performance")]
    [TestMethod]
    public void ScopeMatchingReusesCycleStorageAndObservesCurrentParents()
    {
        var root = new ScopeNode(); var leaf = root;
        for (var index = 0; index < 20; index++) leaf = new ScopeNode { StyleParent = leaf };
        var sheet = new DrawingStyleSheet(new[] { new DrawingStyleRule(DrawingStyleSelector.ForClass("selected"),
            new[] { new DrawingStyleSetter(DrawingElement.WidthProperty, 20d) }) });
        for (var index = 0; index < 20; index++) sheet.Match(leaf, root);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 1000; index++) sheet.Match(leaf, root);
        Assert.IsLessThan(128000L, GC.GetAllocatedBytesForCurrentThread() - before);
        leaf.StyleClasses.Add("selected"); Assert.AreEqual(1, sheet.Match(leaf, root).Count);
        var parent = leaf.StyleParent; leaf.StyleParent = leaf;
        Assert.AreEqual(0, sheet.Match(leaf, root).Count, "A cycle cannot reuse a previous successful scope result.");
        leaf.StyleParent = parent; Assert.AreEqual(1, sheet.Match(leaf, root).Count);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void DuplicateDictionariesRemainUniqueWithoutReallocatingTraversalStorage()
    {
        using var root = new SharedNode { Theme = null }; var parent = root;
        for (var index = 0; index < 20; index++) { var child = new SharedNode { Theme = null }; parent.Child = child; parent = child; }
        var subscriptions = new List<DrawingResourceDictionary>();
        try
        {
            for (var index = 0; index < 20; index++) DrawingResourceSubscriptions.Update(parent, subscriptions, Changed);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var index = 0; index < 1000; index++) DrawingResourceSubscriptions.Update(parent, subscriptions, Changed);
            Assert.AreEqual(1, subscriptions.Count);
            Assert.IsLessThan(4096L, GC.GetAllocatedBytesForCurrentThread() - before, "The live walk must reuse its bounded scratch storage.");
        }
        finally { foreach (var dictionary in subscriptions) DrawingResourceSubscriptions.Remove(dictionary, Changed); }
    }

    [TestMethod]
    public void ReturnedTraversalDoesNotKeepAnUnreferencedSubtreeAlive()
    {
        var weak = TraverseAndRelease();
        for (var index = 0; index < 3 && weak.IsAlive; index++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(weak.IsAlive, "Thread-local traversal storage must release every element reference.");
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference TraverseAndRelease()
    {
        var root = new SharedNode { Theme = null }; var leaf = new SharedNode { Theme = null }; root.Child = leaf;
        var subscriptions = new List<DrawingResourceDictionary>(); DrawingResourceSubscriptions.Update(leaf, subscriptions, Changed);
        foreach (var dictionary in subscriptions) DrawingResourceSubscriptions.Remove(dictionary, Changed);
        return new WeakReference(root);
    }
}
