using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingResourceGraphConstructionWorkTests
{
    [TestMethod]
    public void MixedThemeAndMergedCyclesRemainRejectedAfterDuplicateEdgeRemoval()
    {
        var outer = new DrawingResourceDictionary();
        var middle = new DrawingResourceDictionary();
        var leaf = new DrawingResourceDictionary { ["tone"] = "blue" };
        outer.MergedDictionaries.Add(middle); outer.MergedDictionaries.Add(middle);
        middle.ThemeDictionaries["dark"] = leaf;
        Assert.ThrowsExactly<InvalidOperationException>(() => leaf.MergedDictionaries.Add(outer));
        outer.MergedDictionaries.RemoveAt(0);
        Assert.ThrowsExactly<InvalidOperationException>(() => leaf.ThemeDictionaries.Add("light", outer));
        Assert.AreEqual(0, leaf.MergedDictionaries.Count);
        Assert.AreEqual(0, leaf.ThemeDictionaries.Count);
        outer.MergedDictionaries.Clear();
        leaf.MergedDictionaries.Add(outer); // The last incoming edge was removed.
        Assert.ThrowsExactly<InvalidOperationException>(() => outer.MergedDictionaries.Add(middle));
        Assert.ThrowsExactly<InvalidOperationException>(() => outer.MergedDictionaries.Add(outer));
        leaf.MergedDictionaries.Clear();
        outer.MergedDictionaries.Add(middle);
        Assert.IsTrue(outer.TryFindResource("tone", "dark", out var value));
        Assert.AreEqual("blue", value);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void FreshTemplateResourceWrappersHaveBoundedConstructionWork()
    {
        var theme = new DrawingResourceDictionary();
        for (var index = 0; index < 400; index++)
            theme.MergedDictionaries.Add(new DrawingResourceDictionary { ["key" + index] = index });
        void Wrap()
        {
            var scope = new DrawingResourceDictionary();
            scope.MergedDictionaries.Add(theme);
            Assert.IsTrue(scope.TryFindResource("key399", out var value)); Assert.AreEqual(399, value);
            scope.MergedDictionaries.Clear();
        }
        for (var index = 0; index < 10; index++) Wrap();
        var allocated = GC.GetAllocatedBytesForCurrentThread(); var clock = Stopwatch.StartNew();
        for (var index = 0; index < 95; index++) Wrap();
        clock.Stop(); allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Console.WriteLine($"95 resource wrappers around 400 theme dictionaries: {clock.Elapsed.TotalMilliseconds:F3} ms, {allocated} B.");
        Assert.IsTrue(allocated < 95 * 4096L, "A fresh template scope must not allocate a traversal of the complete shared theme graph.");
        Assert.IsTrue(clock.Elapsed < TimeSpan.FromSeconds(2));
    }
}
