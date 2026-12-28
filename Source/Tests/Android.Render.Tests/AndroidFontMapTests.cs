using MicroSugar.Mxui.Android.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Android.Render.Tests;

[TestClass]
public sealed class AndroidFontMapTests
{
    // One table in a tiny sfnt directory. The parser never needs a rasterizer.
    private static AndroidFontMap Map(string hex)
    {
        var sub = Convert.FromHexString(hex.Replace(" ", ""));
        var prefix = Convert.FromHexString("000100000001000000000000636D6170000000000000001C00000000000000010003000A0000000C");
        prefix[27] = (byte)(12 + sub.Length);
        using var file = new MemoryStream(prefix.Concat(sub).ToArray());
        return new AndroidFontMap(file, 0);
    }

    [TestMethod]
    public void SupplementaryScalarUsesItsOwnGroup()
    {
        var map = Map("000C0000 0000001C 00000000 00000001 0001F680 0001F681 00000011");
        Assert.AreEqual(0, map.Glyph(0xF680));
        Assert.AreEqual(17, map.Glyph(0x1F680));
        Assert.AreEqual(18, map.Glyph(0x1F681));
        Assert.AreEqual(0, map.Glyph(0x1F682));
    }

    [TestMethod]
    public void BmpUsesDeltaAndPreservesMissingGlyph()
    {
        var map = Map("0004 0024 0000 0004 0004 0001 0000 0042 FFFF 0000 0041 FFFF 0003 0001 0004 0000 0007 0000");
        Assert.AreEqual(10, map.Glyph(65));
        Assert.AreEqual(0, map.Glyph(66));
        Assert.AreEqual(0, map.Glyph(0x1F680));
    }
}
