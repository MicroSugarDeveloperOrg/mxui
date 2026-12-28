using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class TextLayoutContractTests
{
    [TestMethod]
    public void RequestDefaultsAreUnconstrainedAndValueComparable()
    {
        var a = new TextLayoutRequest("Mxui 文本");
        var b = new TextLayoutRequest("Mxui 文本", new FontDescriptor());

        Assert.AreEqual(Size.Infinite, a.Constraint);
        Assert.AreEqual(TextLayoutWrapping.NoWrap, a.Wrapping);
        Assert.AreEqual(TextLayoutAlignment.Start, a.Alignment);
        Assert.AreEqual(TextLayoutTrimming.None, a.Trimming);
        Assert.AreEqual(TextLayoutDirection.Auto, a.Direction);
        Assert.IsNull(a.MaxLines);
        Assert.IsNull(a.LineHeight);
        Assert.IsNull(a.Language);
        Assert.AreEqual(a, b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
    }

    [TestMethod]
    public void RequestRetainsEveryCacheKeyComponent()
    {
        var request = new TextLayoutRequest("abc", new FontDescriptor("Example Sans", 18,
                FontWeight.Bold, FontStyle.Italic), new Size(120, 48),
            TextLayoutWrapping.Wrap, TextLayoutAlignment.End, TextLayoutTrimming.WordEllipsis,
            TextLayoutDirection.RightToLeft, maxLines: 2, lineHeight: 22, language: "ar-EG");

        Assert.AreEqual(new Size(120, 48), request.Constraint);
        Assert.AreEqual(TextLayoutWrapping.Wrap, request.Wrapping);
        Assert.AreEqual(TextLayoutAlignment.End, request.Alignment);
        Assert.AreEqual(TextLayoutTrimming.WordEllipsis, request.Trimming);
        Assert.AreEqual(TextLayoutDirection.RightToLeft, request.Direction);
        Assert.AreEqual(2, request.MaxLines);
        Assert.AreEqual(22d, request.LineHeight);
        Assert.AreEqual("ar-EG", request.Language);
        Assert.AreNotEqual(request, new TextLayoutRequest("abc", constraint: new Size(121, 48)));
    }

    [TestMethod]
    public void RequestRejectsInvalidConstraintsAndOptions()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new TextLayoutRequest(null!));
        foreach (var size in new[]
                 {
                     new Size(-1, 1), new Size(1, -1), new Size(double.NaN, 1),
                     new Size(1, double.NegativeInfinity)
                 })
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextLayoutRequest("x", constraint: size));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextLayoutRequest("x", maxLines: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextLayoutRequest("x", lineHeight: double.PositiveInfinity));
        Assert.ThrowsExactly<ArgumentException>(() => new TextLayoutRequest("x", language: "  "));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextLayoutRequest("x", wrapping: (TextLayoutWrapping)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextLayoutRequest("x", alignment: (TextLayoutAlignment)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextLayoutRequest("x", trimming: (TextLayoutTrimming)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextLayoutRequest("x", direction: (TextLayoutDirection)99));
    }

    [TestMethod]
    public void MetricsOwnLineSnapshotAndExposeBaselines()
    {
        var source = new[]
        {
            new TextLineMetrics(0, 3, 1, 0, 28, 12, 9),
            new TextLineMetrics(4, 2, 5, 12, 20, 12, 21, isTrimmed: true)
        };
        var metrics = new TextLayoutMetrics(new Size(30, 24), source, hasOverflow: true);
        source[0] = new TextLineMetrics(0, 0, 0, 0, 0, 0, 0);

        Assert.AreEqual(2, metrics.LineCount);
        Assert.AreEqual(3, metrics.Lines[0].TextLength);
        Assert.AreEqual(9d, metrics.FirstBaseline);
        Assert.AreEqual(21d, metrics.LastBaseline);
        Assert.IsTrue(metrics.Lines[1].IsTrimmed);
        Assert.IsTrue(metrics.HasOverflow);
    }

    [TestMethod]
    public void MetricsRejectInvalidGeometry()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            new TextLineMetrics(0, 1, 0, 0, 10, 10, 11));
        Assert.ThrowsExactly<ArgumentException>(() => new TextLayoutMetrics(new Size(10, 10),
            new[] { new TextLineMetrics(0, 1, 0, 0, 11, 10, 8) }));
        Assert.ThrowsExactly<ArgumentException>(() => new TextLayoutMetrics(new Size(20, 20), new[]
        {
            new TextLineMetrics(0, 1, 0, 0, 10, 12, 8),
            new TextLineMetrics(1, 1, 0, 10, 10, 10, 18)
        }));
    }

    [TestMethod]
    public void LayoutOwnsMetricsAndDisposesBackendResourceOnce()
    {
        var request = new TextLayoutRequest("abc\ndef", constraint: new Size(40, 30),
            wrapping: TextLayoutWrapping.Wrap);
        var metrics = new TextLayoutMetrics(new Size(30, 24), new[]
        {
            new TextLineMetrics(0, 3, 0, 0, 30, 12, 9),
            new TextLineMetrics(4, 3, 0, 12, 24, 12, 21)
        });
        var layout = new TestLayout(request, metrics);

        layout.Use();
        layout.Dispose();
        layout.Dispose();
        Assert.AreEqual(1, layout.DisposeCount);
        Assert.IsTrue(layout.IsDisposed);
        Assert.ThrowsExactly<ObjectDisposedException>(layout.Use);
    }

    [TestMethod]
    public void LayoutRejectsLineRangesOutsideRequest()
    {
        var request = new TextLayoutRequest("abc");
        var metrics = new TextLayoutMetrics(new Size(10, 10),
            new[] { new TextLineMetrics(2, 2, 0, 0, 10, 10, 8) });
        Assert.ThrowsExactly<ArgumentException>(() => new TestLayout(request, metrics));
    }

    private sealed class TestLayout(TextLayoutRequest request, TextLayoutMetrics metrics)
        : TextLayout(request, metrics)
    {
        public int DisposeCount { get; private set; }
        public void Use() => ThrowIfDisposed();
        protected override void DisposeCore() => DisposeCount++;
    }
}
