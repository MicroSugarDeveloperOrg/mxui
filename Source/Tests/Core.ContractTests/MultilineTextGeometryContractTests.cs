using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class MultilineTextGeometryContractTests
{
    [TestMethod]
    public void SoftWrapKeepsBothVisualSidesOfOneLogicalBoundary()
    {
        var request = new TextLayoutRequest("abcdef", wrapping: TextLayoutWrapping.Wrap);
        var map = new TextGeometryMap(request, Metrics(
            new(0, 3, 0, 0, 30, 10, 8), new(3, 3, 0, 10, 30, 10, 18)));
        Assert.AreEqual(0, map.LineFor(new(3, TextCaretAffinity.Upstream)));
        Assert.AreEqual(1, map.LineFor(new(3)));
        Assert.AreEqual(1, map.LineAt(new(0, 10)));
        Assert.AreEqual(0, map.LineAt(new(500, -100)));
        Assert.AreEqual(1, map.LineAt(new(-500, 100)));
        Assert.IsFalse(map.IsInside(new(-1, 11), 1));
        Assert.IsTrue(map.IsInside(new(10, 11), 1));
        Assert.AreNotEqual(new TextCaretPosition(3), new TextCaretPosition(3, TextCaretAffinity.Upstream));
    }

    [TestMethod]
    public void CrLfEmptyParagraphAndUnicodeTextElementsKeepTheirOwnIndices()
    {
        var request = new TextLayoutRequest("ab\r\n\r\nA😀e\u0301\nz");
        var map = new TextGeometryMap(request, Metrics(new(0, 2, 0, 0, 20, 10, 8),
            new(4, 0, 0, 10, 0, 10, 18), new(6, 5, 0, 20, 50, 10, 28), new(12, 1, 0, 30, 10, 10, 38)));
        Assert.AreEqual(0, map.LineFor(new(2)));
        Assert.AreEqual(1, map.LineFor(new(4, TextCaretAffinity.Upstream)));
        Assert.AreEqual(2, map.LineFor(new(6, TextCaretAffinity.Upstream)));
        Assert.AreEqual(3, map.LineFor(new(12, TextCaretAffinity.Upstream)));
        foreach (var position in new[] { 3, 5, 8, 10 })
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => map.ValidateBoundary(position));
        Assert.AreEqual(7, map.Snap(8, TextCaretAffinity.Downstream, 2).TextPosition);
        Assert.AreEqual(9, map.Snap(8, TextCaretAffinity.Upstream, 2).TextPosition);
        map.ValidateRange(2, 2); // CRLF has no glyph but is a legal selection.
    }

    [TestMethod]
    public void EmptyAndHiddenTextDoNotInventVisiblePositions()
    {
        var empty = new TextGeometryMap(new(""), new(Size.Zero, Array.Empty<TextLineMetrics>()));
        Assert.AreEqual(-1, empty.LineAt(new(5, 8)));
        Assert.AreEqual(-1, empty.LineFor(new(0)));
        empty.ValidateRange(0, 0);
        var hidden = new TextGeometryMap(new("abcdef", maxLines: 1),
            new(new Size(30, 10), new[] { new TextLineMetrics(0, 3, 0, 0, 30, 10, 8) }, true));
        hidden.ValidateRange(0, 3);
        Assert.ThrowsExactly<NotSupportedException>(() => hidden.LineFor(new(4)));
        Assert.ThrowsExactly<NotSupportedException>(() => hidden.ValidateRange(0, 6));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => hidden.LineAt(new(double.NaN, 0)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => hidden.ValidateRange(1, int.MaxValue));
    }

    [TestMethod]
    public void UnsupportedGeometryAndInvalidAffinityAreExplicit()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextCaretPosition(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextCaretPosition(0, (TextCaretAffinity)7));
        var untrimmedWithTrimming = new TextGeometryMap(new("abc", trimming: TextLayoutTrimming.CharacterEllipsis),
            Metrics(new TextLineMetrics(0, 3, 0, 0, 30, 10, 8)));
        Assert.AreEqual(0, untrimmedWithTrimming.LineFor(new(3, TextCaretAffinity.Upstream)));
        Assert.ThrowsExactly<NotSupportedException>(() => new TextGeometryMap(new("abc", trimming: TextLayoutTrimming.CharacterEllipsis),
            Metrics(new TextLineMetrics(0, 2, 0, 0, 30, 10, 8, isTrimmed: true))));
        Assert.ThrowsExactly<NotSupportedException>(() => new TextGeometryMap(new("abc"),
            new(new Size(30, 7), new[] { new TextLineMetrics(0, 3, 0, 0, 30, 10, 8) }, true)));
        Assert.ThrowsExactly<NotSupportedException>(() => new TextGeometryMap(new("A😀B"),
            Metrics(new(0, 2, 0, 0, 20, 10, 8), new(2, 2, 0, 10, 20, 10, 18))));
    }

    private static TextLayoutMetrics Metrics(params TextLineMetrics[] lines)
        => new(new Size(100, lines[^1].Top + lines[^1].Height), lines);
}
