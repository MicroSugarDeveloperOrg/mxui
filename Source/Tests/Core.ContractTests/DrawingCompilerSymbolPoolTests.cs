using System.Text.Json.Nodes;
using MicroSugar.Mxui.Drawing.Css.Compiler;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>The pages of a project describe the same framework. A copy of those tables per page once took 90 MB each,
/// 10 GB for the built-in styles.</summary>
[TestClass]
public class DrawingCompilerSymbolPoolTests
{
    [TestMethod]
    public void PagesShareEveryEntryTheyHaveInCommon()
    {
        var pool = new DrawingCompilerSymbolPool();
        var first = Page(pool, "FirstOnly");
        // Entries are held weakly by the pool. The tables themselves have to keep what they use.
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        var second = Page(pool, "SecondOnly");

        Assert.IsGreaterThan(100, first.properties.Count);
        foreach (var (name, property) in first.properties) Assert.AreSame(property, second.properties[name], name);
        foreach (var (name, item) in first.objects.Where(entry => entry.Key != "FirstOnly")) Assert.AreSame(item, second.objects[name], name);
        // The grid properties name every object of the page as a target, so theirs differ here.
        foreach (var (name, item) in first.attachedProperties.Where(entry => !entry.Value.Targets.Contains("FirstOnly"))) Assert.AreSame(item, second.attachedProperties[name], name);
        foreach (var (name, item) in first.nativeObjects) Assert.AreSame(item, second.nativeObjects[name], name);
        CollectionAssert.AreEquivalent(first.pseudoClasses.Keys, second.pseudoClasses.Keys);
        CollectionAssert.AreEquivalent(first.partAliases.Keys, second.partAliases.Keys);
        Assert.IsTrue(first.objects.ContainsKey("FirstOnly") && !second.objects.ContainsKey("FirstOnly"));
        GC.KeepAlive(first);
    }

    [TestMethod]
    public void AnEntryWithOtherContentIsNotShared()
    {
        var pool = new DrawingCompilerSymbolPool();
        var first = Page(pool, "Card", "global::Sample.Card");
        var second = Page(pool, "Card", "global::Sample.OtherCard");

        Assert.AreEqual("global::Sample.Card", first.objects["Card"].TypeName);
        Assert.AreEqual("global::Sample.OtherCard", second.objects["Card"].TypeName);
    }

    [TestMethod]
    public void SharingDoesNotChangeTheTables()
    {
        var pool = new DrawingCompilerSymbolPool();
        _ = Page(pool, "Other");
        var shared = Page(pool, "Card"); var alone = Page(null, "Card");

        CollectionAssert.AreEqual(alone.properties.Keys, shared.properties.Keys);
        CollectionAssert.AreEqual(alone.objects.Keys, shared.objects.Keys);
        foreach (var (name, item) in alone.objects)
        {
            Assert.AreEqual(item.TypeName, shared.objects[name].TypeName);
            Assert.AreEqual(item.ContentKind, shared.objects[name].ContentKind);
        }
        foreach (var (name, states) in alone.pseudoClasses) CollectionAssert.AreEqual(states, shared.pseudoClasses[name]);
        foreach (var (name, aliases) in alone.partAliases) CollectionAssert.AreEquivalent(aliases, shared.partAliases[name]);
    }

    private static DrawingCompilerSymbols Page(DrawingCompilerSymbolPool? pool, string name, string type = "global::Sample.Card") =>
        new("page", null, [], new JsonObject
        {
            ["objects"] = new JsonObject
            {
                [name] = new JsonObject
                {
                    ["type"] = type, ["content"] = "None", ["properties"] = new JsonArray(),
                    ["pseudoClasses"] = new JsonArray(":busy"),
                    ["templateParts"] = new JsonArray(new JsonObject { ["name"] = "PART_Host", ["type"] = "global::Sample.Host", ["requirement"] = "Optional", ["alias"] = "PART_Old" })
                }
            }
        }, "Page", pool);
}
