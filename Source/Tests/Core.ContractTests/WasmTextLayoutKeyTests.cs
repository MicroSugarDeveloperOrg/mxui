using MicroSugar.Mxui.Wasm.Rendering;
using System.Diagnostics;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class WasmTextLayoutKeyTests
{
    private static WasmTextLayoutKey Key(string text = "label") =>
        new(text, "example, sans-serif", 14, 400, false, 120, double.PositiveInfinity, 0, 0, 0, 0, 0, 0, null);

    [TestMethod]
    public void EveryShapingInputParticipatesInIdentity()
    {
        var key = Key();
        var variations = new[] { key with { Text = "other" }, key with { Family = "other" },
            key with { Size = 16 }, key with { Weight = 700 }, key with { Italic = true },
            key with { Width = 0 }, key with { Height = 30 }, key with { Wrapping = 1 },
            key with { Alignment = 1 }, key with { Trimming = 1 }, key with { Direction = 1 },
            key with { MaxLines = 1 }, key with { LineHeight = 22 }, key with { Language = "ar" } };
        var entries = new Dictionary<WasmTextLayoutKey, int> { [key] = 0 };
        for (var index = 0; index < variations.Length; index++) entries.Add(variations[index], index + 1);
        Assert.AreEqual(15, entries.Count);
        Assert.AreEqual(0, entries[Key(new string("label".ToCharArray()))]);
        foreach (var changed in variations) Assert.AreNotEqual(key, changed);
        Assert.AreEqual(key.GetHashCode(), Key().GetHashCode());
        Assert.AreNotEqual(key, key with { Family = null });
        Assert.AreNotEqual(key, key with { Width = double.PositiveInfinity });
    }

    [TestMethod]
    public void DistinctLabelsAndFontsDoNotCollapseIntoTheSameHashBucket()
    {
        var labels = Enumerable.Range(0, 512).Select(index => Key("component " + index)).ToArray();
        var fonts = Enumerable.Range(0, 512).Select(index => Key() with { Family = "font " + index }).ToArray();
        var widths = Enumerable.Range(0, 512).Select(index => Key() with { Width = index + 1 }).ToArray();
        foreach (var group in new[] { labels, fonts, widths })
            Assert.IsTrue(group.Select(key => key.GetHashCode()).Distinct().Count() >= 500,
                "Text, family and width must affect distribution, even when wrapping/locale flags are identical.");
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void WarmDictionaryLookupsHaveBoundedWorkAndNoPerLookupAllocation()
    {
        var keys = Enumerable.Range(0, 512).Select(index => Key("component " + index)).ToArray();
        var entries = keys.Select((key, index) => (key, index)).ToDictionary(pair => pair.key, pair => pair.index);
        for (var warm = 0; warm < 2000; warm++) _ = entries[keys[warm % keys.Length]];
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var clock = Stopwatch.StartNew(); var total = 0;
        for (var read = 0; read < 20000; read++) total += entries[keys[read % keys.Length]];
        clock.Stop(); allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Console.WriteLine($"20,000 text-key hits / 512 entries: {clock.Elapsed.TotalMilliseconds:F3} ms, {allocated} B, checksum {total}.");
        Assert.IsTrue(total > 0);
        Assert.IsTrue(allocated <= 128, "Flat keys must not allocate nested tuple boxes on every lookup.");
    }
}
