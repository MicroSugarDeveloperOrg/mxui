using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingCssVariableSettlementWorkTests
{
    [TestCategory("Performance")]
    [TestMethod, DoNotParallelize]
    public void UnchangedEmptyVariablesHaveBoundedSettlementAllocations()
    {
        using var target = new DrawingBorder { Theme = null };
        IReadOnlyDictionary<string, object> empty = new Dictionary<string, object>();
        for (var pass = 0; pass < 10; pass++) target.SetCssVariables(empty);
        var clock = new Stopwatch();
        // Keep host GC activity and region setup outside the measured interval.
        Assert.IsTrue(GC.TryStartNoGCRegion(16 * 1024 * 1024), "Could not isolate the allocation measurement.");
        long allocated;
        try
        {
            clock.Start();
            var start = GC.GetAllocatedBytesForCurrentThread();
            for (var pass = 0; pass < 10_000; pass++) target.SetCssVariables(empty);
            allocated = GC.GetAllocatedBytesForCurrentThread() - start;
            clock.Stop();
        }
        finally
        {
            GC.EndNoGCRegion();
        }
        Console.WriteLine($"10,000 unchanged variable settlements: {clock.Elapsed.TotalMilliseconds:F3} ms, {allocated} B.");
        Assert.AreEqual(0L, allocated, "Empty CSS variables must not allocate a predicate or enumerator per cascade pass.");
    }

    [TestMethod]
    public void EqualVariablesRemainQuietAndValueOrKeyChangesStillPublish()
    {
        using var target = new DrawingBorder { Theme = null };
        var notifications = 0; target.CssVariablesChanged += () => notifications++;
        target.SetCssVariables(new Dictionary<string, object> { ["--tone"] = "blue" });
        target.SetCssVariables(new Dictionary<string, object> { ["--tone"] = "blue" });
        Assert.AreEqual(1, notifications);
        target.SetCssVariables(new Dictionary<string, object> { ["--tone"] = "red" });
        Assert.AreEqual("red", target.CssVariables["--tone"]);
        target.SetCssVariables(new Dictionary<string, object> { ["--size"] = 12d });
        Assert.IsFalse(target.CssVariables.ContainsKey("--tone"));
        target.SetCssVariables(new Dictionary<string, object>());
        target.SetCssVariables(new Dictionary<string, object>());
        Assert.AreEqual(4, notifications);
        Assert.AreEqual(0, target.CssVariables.Count);
    }
}
