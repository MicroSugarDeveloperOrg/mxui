extern alias FoundationRender;
using System.Globalization;
using BidiData = FoundationRender::MicroSugar.Mxui.Rendering.UnicodeBidi.BidiData;
using Bidi = FoundationRender::MicroSugar.Mxui.Rendering.UnicodeBidi.Bidi;
using IntSlice = FoundationRender::MicroSugar.Mxui.Rendering.UnicodeBidi.Utils.Slice<int>;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class SkiaShapingTests
{
    [TestMethod]
    public void UnicodeBidiConformanceLevelsMatchPinnedUnicode17Cases()
    {
        var path = Environment.GetEnvironmentVariable("MXUI_BIDI_CHARACTER_TEST")
            ?? Path.Combine(AppContext.BaseDirectory, "assets", "bidi-character-test.txt");
        var cases = 0;
        foreach (var source in File.ReadLines(path))
        {
            var text = source.Split('#')[0].Trim(); if (text.Length == 0) continue;
            var fields = text.Split(';');
            var points = fields[0].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(value => int.Parse(value, NumberStyles.HexNumber)).ToArray();
            var data = new BidiData(); data.Init(new IntSlice(points), sbyte.Parse(fields[1]));
            var bidi = new Bidi(); bidi.Process(data);
            Assert.AreEqual(int.Parse(fields[2]), bidi.ResolvedParagraphEmbeddingLevel, text);
            var levels = fields[3].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < points.Length; i++)
                if (levels[i] != "x") Assert.AreEqual(sbyte.Parse(levels[i]), bidi.ResolvedLevels[i], $"{text}; index {i}");
            cases++;
        }
        Assert.IsTrue(cases >= 100);
        Console.WriteLine($"Verified {cases} Unicode 17 BidiCharacterTest cases.");
    }
}
