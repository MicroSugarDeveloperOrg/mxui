using System.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Localization;
using MicroSugar.Mxui.Media;
using Fixture = ApplicationServices.Tests.SystemLanguageControlTextTests;

namespace ApplicationServices.Tests;

[TestClass, DoNotParallelize]
public sealed partial class ResourceInspectionLinkTests
{
    [TestMethod]
    public void SourceLookupMatchesRuntimePrecedenceAndPreservesNull()
    {
        var root = new DrawingResourceDictionary(); var first = new DrawingResourceDictionary { ["key"] = "first" };
        var last = new DrawingResourceDictionary { ["key"] = "last" }; root.MergedDictionaries.Add(first); root.MergedDictionaries.Add(last);
        Assert.IsTrue(root.TryFindResourceWithSource("key", "dark", out var match)); Assert.AreSame(last, match!.Dictionary);
        Assert.AreEqual(new DrawingResourcePathStep(DrawingResourcePathKind.Merged, 1), match.Path.Single());
        root["key"] = "local"; Assert.IsTrue(root.TryFindResourceWithSource("key", "dark", out match)); Assert.AreSame(root, match!.Dictionary); Assert.AreEqual(0, match.Path.Count);
        var fallback = new DrawingResourceDictionary { ["key"] = "fallback" }; var dark = new DrawingResourceDictionary { ["key"] = null };
        root.ThemeDictionaries["default"] = fallback; root.ThemeDictionaries["dark"] = dark;
        foreach (var theme in new object?[] { null, "light", "dark", "default", "unknown" })
        {
            var found = root.TryFindResource("key", theme, out var value); Assert.AreEqual(found, root.TryFindResourceWithSource("key", theme, out match)); Assert.AreEqual(value, match!.Value);
        }
        Assert.IsTrue(root.TryFindResourceWithSource("key", "dark", out match)); Assert.IsNull(match!.Value); Assert.AreSame(dark, match.Dictionary);
        Assert.AreEqual("dark", match.Path.Single().Theme); Assert.IsFalse(root.TryFindResourceWithSource("missing", "dark", out match)); Assert.IsNull(match);
        Assert.ThrowsExactly<ArgumentNullException>(() => root.TryFindResourceWithSource(null!, null, out _));
    }
    [TestMethod]
    public void SourceLookupSharedGraphsRemainConsistentAfterMutations()
    {
        var root = new DrawingResourceDictionary(); var shared = new DrawingResourceDictionary();
        var branches = Enumerable.Range(0, 20).Select(_ => new DrawingResourceDictionary()).ToArray();
        foreach (var branch in branches) { branch.MergedDictionaries.Add(shared); root.MergedDictionaries.Add(branch); }
        root.ThemeDictionaries["dark"] = branches[0];
        for (var index = 0; index < 200; index++)
        {
            var key = "k" + index % 7; branches[index % branches.Length][key] = index % 3 == 0 ? null : index;
            if (index % 5 == 0) shared[key] = "shared";
            foreach (var theme in new object?[] { null, "dark", "light" })
            { var found = root.TryFindResource(key, theme, out var value); Assert.AreEqual(found, root.TryFindResourceWithSource(key, theme, out var result)); if (found) Assert.AreEqual(value, result!.Value); }
        }
    }
}
