using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DetachedTextGeometryTests
{
    private class Legacy(string text) : TextLayout(new TextLayoutRequest(text), new TextLayoutMetrics(Size.Zero, Array.Empty<TextLineMetrics>()))
    {
        protected override void DisposeCore() { }
    }

    private sealed class Probe(string text) : Legacy(text), ITextGeometry
    {
        protected override ITextGeometry CreateGeometryCore() => this;
        public TextHitTestResult HitTestPoint(Point point) => new(default, 0, true);
        public Rect HitTestTextPosition(TextCaretPosition position) => new(position.TextPosition, 0, 1, 10);
        public IReadOnlyList<Rect> HitTestTextRange(int start, int length) => new[] { new Rect(start, 0, length, 10) };
    }

    [TestMethod]
    public void UnsupportedAndUnarrangedReturnNoGeometry()
    {
        using var layout = new Legacy("ab");
        Assert.IsFalse(layout.TryGetGeometry(out var none));
        Assert.IsNull(none);
        using var block = new DrawingSelectableTextBlock { Text = "ab" };
        Assert.IsFalse(block.TryHitTestPoint(Point.Zero, out _));
        Assert.IsFalse(block.TryGetCaretBounds(new(1), out _));
        Assert.IsFalse(block.TryGetTextRangeBounds(1, 1, out var empty));
        Assert.AreEqual(0, empty.Count);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => block.TryGetTextRangeBounds(1, int.MaxValue, out _));
        using var scene = new DrawingScene();
        Assert.IsFalse(scene.TryGetTextLayoutProvider(out _));
    }

    [TestMethod]
    [DataRow("😀")]
    [DataRow("e\u0301")]
    [DataRow("\r\n")]
    [DataRow("👨‍👩‍👧")]
    public void GeometryBorrowsLayoutAndExpandsUnicodeBoundaries(string cluster)
    {
        using var layout = new Probe("a" + cluster + "b");
        Assert.IsTrue(layout.TryGetGeometry(out var query));
        Assert.AreEqual(1d, query!.HitTestTextPosition(new(2)).X);
        Assert.AreEqual(1d + cluster.Length, query.HitTestTextPosition(new(2, TextCaretAffinity.Upstream)).X);
        Assert.AreEqual(new Rect(1, 0, cluster.Length, 10), query.HitTestTextRange(2, 1).Single());
        Assert.AreEqual(0, query.HitTestTextRange(2, 0).Count);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => query.HitTestPoint(new(double.NaN, 0)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => query.HitTestTextRange(1, int.MaxValue));
        layout.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => query.HitTestPoint(Point.Zero));
    }

    private sealed class Ink : TextInlineObject
    {
        public int Reads;
        public Ink() : base(Size.Zero, 0) { }
        public override Size Size => new(++Reads * 2, 4);
        public override double Baseline => 3;
        public override void Draw(IDrawingContext context, Point origin, Color foreground) { }
    }

    [TestMethod]
    public void InlineObjectScalingSamplesVirtualMetricsOnce()
    {
        var ink = new Ink();
        Assert.AreEqual(0, ink.Reads);
        var scaled = ink.Scale(2);
        Assert.AreEqual(new Size(4, 8), scaled.Size);
        Assert.AreEqual(6d, scaled.Baseline);
        Assert.AreEqual(1, ink.Reads);
    }
}
