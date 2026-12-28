using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingDataTemplateLookupWorkTests
{
    private sealed class Template(Func<object?, bool> matches) : IDrawingTypedDataTemplate
    {
        public Type? DataType => null;
        public bool Match(object? item) => matches(item);
        public IDrawingElement Create(object? item) => new DrawingTextBlock { Theme = null, Text = "template" };
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void StableDeclarationsAvoidRepeatedCopiesButMatchCurrentData()
    {
        var active = false; var matches = 0;
        var template = new Template(_ => { matches++; return active; });
        var declarations = new DrawingDataTemplateCollection { template };
        for (var index = 0; index < 20; index++) declarations.Find("sample");
        var before = GC.GetAllocatedBytesForCurrentThread();
        var found = false;
        for (var index = 0; index < 1000; index++) found |= declarations.Find("sample") is not null;
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Console.WriteLine($"1000 stable declaration lookups: {bytes} bytes.");
        Assert.IsFalse(found);
        Assert.IsTrue(bytes < 4096, $"Stable template lookup copied declarations: {bytes} bytes.");
        Assert.AreEqual(1020, matches);
        active = true; Assert.AreSame(template, declarations.Find("sample"));
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void DeepEmptyLookupReusesOnlyScratchAndObservesNewDeclarations()
    {
        using var root = new DrawingPanel { Theme = null };
        var leaf = root;
        for (var index = 0; index < 20; index++)
        { var child = new DrawingPanel { Theme = null }; leaf.Children.Add(child); leaf = child; }
        for (var index = 0; index < 20; index++) DrawingTree.FindDataTemplate(leaf, "sample");
        var before = GC.GetAllocatedBytesForCurrentThread();
        var found = false;
        for (var index = 0; index < 1000; index++) found |= DrawingTree.FindDataTemplate(leaf, "sample") is not null;
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Console.WriteLine($"1000 deep empty scope lookups: {bytes} bytes.");
        Assert.IsFalse(found);
        Assert.IsTrue(bytes < 4096, $"Stable scope lookup reallocated traversal scratch: {bytes} bytes.");
        var template = new Template(_ => true); root.DataTemplates.Add(template);
        Assert.AreSame(template, DrawingTree.FindDataTemplate(leaf, "sample"));
        root.DataTemplates.Clear(); Assert.IsNull(DrawingTree.FindDataTemplate(leaf, "sample"));
    }

    [TestMethod]
    public void MatchingUsesItsOriginalSnapshotAndNextLookupSeesReentrantChanges()
    {
        var declarations = new DrawingDataTemplateCollection();
        var old = new Template(_ => true); var next = new Template(_ => true);
        var changed = false;
        declarations.Add(new Template(_ =>
        {
            if (!changed) { changed = true; declarations.Remove(old); declarations.Add(next); }
            return false;
        }));
        declarations.Add(old);
        Assert.AreSame(old, declarations.Find("sample"));
        Assert.AreSame(next, declarations.Find("sample"));
        declarations.Move(1, 0); Assert.AreSame(next, declarations.Find("sample"));
        declarations[0] = old; Assert.AreSame(old, declarations.Find("sample"));
    }

    [TestMethod]
    public void PropertyNotificationsAlreadySeeTheCommittedDeclarations()
    {
        var first = new Template(_ => true); var second = new Template(_ => true);
        var declarations = new DrawingDataTemplateCollection { first };
        declarations.Find("sample");
        var observed = new List<IDrawingDataTemplate?>();
        ((System.ComponentModel.INotifyPropertyChanged)declarations).PropertyChanged += (_, args) =>
        { if (args.PropertyName == "Item[]") observed.Add(declarations.Find("sample")); };
        declarations.Insert(0, second);
        declarations.Move(0, 1);
        declarations[0] = second;
        declarations.RemoveAt(0);
        declarations.Clear();
        CollectionAssert.AreEqual(new IDrawingDataTemplate?[] { second, first, second, second, null }, observed);
    }

    [TestMethod]
    public void ReentrantScopeLookupKeepsItsOwnScratchAndReadsTheNewParent()
    {
        using var first = new DrawingPanel { Theme = null };
        using var second = new DrawingPanel { Theme = null };
        using var leaf = new DrawingPanel { Theme = null };
        first.Children.Add(leaf);
        var winner = new Template(_ => true); second.DataTemplates.Add(winner);
        var changed = false;
        leaf.DataTemplates.Add(new Template(_ =>
        {
            if (!changed)
            {
                changed = true;
                Assert.AreSame(winner, DrawingTree.FindDataTemplate(second, "nested"));
                DrawingTree.MoveVisual(leaf, second.Children, 0);
            }
            return false;
        }));
        Assert.AreSame(winner, DrawingTree.FindDataTemplate(leaf, "sample"));
        Assert.AreSame(second, leaf.LogicalParent);
        Assert.AreSame(winner, DrawingTree.FindDataTemplate(leaf, "sample"));
    }

    [TestMethod]
    public void ScratchAndInvalidatedSnapshotReleaseAbandonedObjectsEvenAfterFailure()
    {
        var declarations = new DrawingDataTemplateCollection();
        var template = RemoveSnapshot(declarations); var tree = FailedLookup();
        for (var index = 0; index < 3 && (template.IsAlive || tree.IsAlive); index++)
        { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(template.IsAlive); Assert.IsFalse(tree.IsAlive);
        GC.KeepAlive(declarations);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference RemoveSnapshot(DrawingDataTemplateCollection declarations)
    {
        var template = new Template(_ => true);
        declarations.Add(template); declarations.Find("sample"); declarations.Remove(template);
        return new(template);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference FailedLookup()
    {
        var root = new DrawingPanel { Theme = null }; var leaf = new DrawingPanel { Theme = null };
        root.Children.Add(leaf);
        root.DataTemplates.Add(new Template(_ => throw new InvalidOperationException("match")));
        Assert.ThrowsExactly<InvalidOperationException>(() => DrawingTree.FindDataTemplate(leaf, "sample"));
        return new(root);
    }
}
