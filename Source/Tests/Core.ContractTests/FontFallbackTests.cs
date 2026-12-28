using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard FontFallback / UnicodeRange / UnicodeRangeSegment (FontManagerOptions.FontFallbacks).</summary>
[TestClass, DoNotParallelize]
public sealed class FontFallbackTests
{
    [TestMethod]
    public void UnicodeRangeParsesCssSyntax()
    {
        var range = UnicodeRange.Parse("U+0000-007F, U+4E00-9FFF, U+20AC, U+30??");
        Assert.AreEqual(4, range.Segments.Count);
        Assert.IsTrue(range.Contains('A')); Assert.IsTrue(range.Contains('中')); Assert.IsTrue(range.Contains(0x20AC));
        Assert.IsTrue(range.Contains(0x30A2)); Assert.IsFalse(range.Contains(0x00E9));
        Assert.AreEqual("U+0000-007F, U+4E00-9FFF, U+20AC, U+3000-30FF", range.ToString());
        Assert.IsTrue(UnicodeRange.Default.Contains(0x10FFFF));
        Assert.ThrowsExactly<FormatException>(() => UnicodeRange.Parse("0041"));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new UnicodeRangeSegment(0x80, 0x10));
    }

    [TestMethod]
    public void ResolverReturnsFallbacksByRangeAndAfterTheRequestedCandidates()
    {
        var registry = new FontRegistry
        {
            Fallbacks = [new FontFallback(FontFamily.Installed("CJK"), UnicodeRange.Parse("U+4E00-9FFF")), new FontFallback(FontFamily.Installed("Any"))]
        };
        CollectionAssert.AreEqual(new[] { "CJK", "Any" }, FontFamilyResolver.Fallbacks('中', registry).Select(family => family.FirstInstalledName).ToArray());
        CollectionAssert.AreEqual(new[] { "Any" }, FontFamilyResolver.Fallbacks('A', registry).Select(family => family.FirstInstalledName).ToArray());
        CollectionAssert.AreEqual(new[] { "Body", "CJK", "Any" },
            FontFamilyResolver.CandidatesWithFallbacks(new FontDescriptor("Body"), registry).Select(candidate => candidate.Source.Identifier).ToArray());
        registry.Seal();
        Assert.ThrowsExactly<InvalidOperationException>(() => registry.Fallbacks = []);
        Assert.ThrowsExactly<ArgumentException>(() => new FontRegistry().Fallbacks = [new FontFallback(FontFamily.Application)]);
    }

    // Primary KaTeX AMS (symbols, no lowercase Latin); the fallback Consolas covers Latin only when its range says so.
}
