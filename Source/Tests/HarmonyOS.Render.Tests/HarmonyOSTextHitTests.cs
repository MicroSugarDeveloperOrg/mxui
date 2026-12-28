using System.Globalization;
using MicroSugar.Mxui.HarmonyOS.Rendering;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.HarmonyOS.Render.Tests;

[TestClass]
public sealed class HarmonyOSTextHitTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AlignedRunRetainsSpacesAndLineBreak(bool rtl)
    {
        var line = OhosSoftwareTextLayout.MeasureLine("ab   \r\n", 0, 5, 180, 0, 20, 16, 12, false, rtl, 15);
        Assert.AreEqual(180d, line.Left, 0.05);
        Assert.AreEqual(20d, line.Width, 0.05);
        Assert.AreEqual(35d, line.WidthIncludingTrailingWhitespace, 0.05);
        Assert.AreEqual(3, line.TrailingWhitespaceLength);
        Assert.AreEqual(2, line.NewlineLength);
    }

    /// <summary>Every character is 10 wide. The line starts at <paramref name="left"/>.</summary>
    private static TextCaretPosition Hit(string text, double x, Func<double, TextCaretPosition> system, bool rtl = false, double left = 0,
        int start = 0, int? length = null)
    {
        int count = length ?? text.Length;
        var starts = StringInfo.ParseCombiningCharacters(text.Substring(start, count)).Select(value => value + start).ToArray();
        int visible = starts.Count(value => text[value] != '\n');
        double width = visible * 10;
        (double, double, bool)? Box(int from, int to)
        {
            int index = Array.IndexOf(starts, from);
            Assert.IsTrue(index >= 0 && to > from, "Boxes are asked for whole characters only.");
            double x0 = left + (rtl ? width - (index + 1) * 10 : index * 10);
            return (x0, x0 + 10, rtl);
        }
        return OhosSoftwareTextLayout.NearestCaret(text, new TextLineMetrics(start, count, left, 0, width, 16, 12), system(x), x, Box);
    }

    // What releases can report for "abc": the closest caret, or the character under the point.
    private static TextCaretPosition Closest(double x)
        => new(Math.Clamp((int)Math.Round(x / 10), 0, 3), x >= 30 ? TextCaretAffinity.Upstream : TextCaretAffinity.Downstream);
    private static TextCaretPosition Under(double x) => new(Math.Clamp((int)(x / 10), 0, 2), TextCaretAffinity.Downstream);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EveryCaretPositionIsReachableWhateverTheSystemReports(bool under)
    {
        Func<double, TextCaretPosition> system = under ? Under : Closest;
        foreach (var (x, expected) in new[] { (-5d, 0), (0, 0), (4, 0), (6, 1), (14, 1), (16, 2), (24, 2), (26, 3), (29.9, 3), (30, 3), (31, 3), (300, 3) })
            Assert.AreEqual(expected, Hit("abc", x, system).TextPosition, $"x = {x}");
        Assert.AreEqual(TextCaretAffinity.Upstream, Hit("abc", 300, system).Affinity);
        Assert.AreEqual(3, Hit("按按按", 200, system).TextPosition);
        Assert.AreEqual(2, Hit("abc", 116, x => system(x - 100), left: 100).TextPosition);
    }

    [TestMethod]
    public void SurrogatesAndWrappedLinesEndAfterTheirLastCharacter()
    {
        const string emoji = "a😀";
        Assert.AreEqual(3, Hit(emoji, 18, _ => new(1)).TextPosition);
        Assert.AreEqual(3, Hit(emoji, 90, _ => new(1)).TextPosition);
        Assert.AreEqual(1, Hit(emoji, 12, _ => new(1)).TextPosition);
        // "ab" of "ab\ncd": the caret stays before the line break.
        Assert.AreEqual(new TextCaretPosition(2, TextCaretAffinity.Upstream), Hit("ab\ncd", 90, _ => new(1), length: 3));
        Assert.AreEqual(5, Hit("ab\ncd", 90, _ => new(4), start: 3, length: 2).TextPosition);
        Assert.AreEqual(0, Hit("", 90, _ => new(0)).TextPosition);
    }

    [TestMethod]
    public void RightToLeftTextEndsAtItsLeftEdge()
    {
        const string text = "שלום";
        Assert.AreEqual(4, Hit(text, -20, _ => new(3), rtl: true).TextPosition);
        Assert.AreEqual(4, Hit(text, 2, _ => new(3), rtl: true).TextPosition);
        Assert.AreEqual(3, Hit(text, 8, _ => new(3), rtl: true).TextPosition);
        Assert.AreEqual(0, Hit(text, 90, _ => new(0), rtl: true).TextPosition);
    }
}
