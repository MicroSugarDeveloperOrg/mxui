using System.Globalization;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class RichTextTrimmingTests
{
    [TestMethod]
    public void AutoParagraphsPlaceEllipsisOutsideNestedBidiAtVisualEnd()
    {
        const string text = "English \u2067שלום 123\u2069 more words\nשלום \u2066abc 123\u2069 עוד מילים";
        TestSnapshots.Capture(300, 200, drawingContext =>
        {
            var context = new CaptureContext((IMultilineTextGeometryContext)drawingContext);
            foreach (var alignment in new[] { TextLayoutAlignment.Start, TextLayoutAlignment.End, TextLayoutAlignment.Center })
            {
                context.Draws.Clear();
                using var layout = AdvancedTextLayout.Create(context, new(text, new FontDescriptor("Arial", 20),
                    new Size(115, double.PositiveInfinity), alignment: alignment, trimming: TextLayoutTrimming.CharacterEllipsis,
                    richText: RichTextDocument.FromText(text)));
                Assert.AreEqual(2, layout.Metrics.LineCount);
                Assert.IsTrue(layout.Metrics.HasOverflow);
                Assert.IsTrue(layout.Metrics.Lines.All(line => line.IsTrimmed && line.Width <= 115));
                layout.Draw(context, Point.Zero, Colors.Black);
                var markers = context.Draws.Where(draw => draw.Layout.Request.Text == "…").ToArray();
                Assert.AreEqual(2, markers.Length);
                var first = layout.Metrics.Lines[0]; var second = layout.Metrics.Lines[1];
                Assert.AreEqual(first.Left + first.Width, markers[0].Left + markers[0].Width, .01, "LTR marker must be at the right edge.");
                Assert.AreEqual(second.Left, markers[1].Left, .01, "RTL marker must be at the left edge, even after LTR digits/isolate.");
                foreach (var line in layout.Metrics.Lines)
                    Assert.IsTrue(StringInfo.ParseCombiningCharacters(text).Append(text.Length).Contains(line.TextStart + line.TextLength));
                if (alignment == TextLayoutAlignment.Start) Assert.AreEqual(115, second.Left + second.Width, .01);
                if (alignment == TextLayoutAlignment.End) Assert.AreEqual(0, second.Left, .01);
            }
            AssertNativeResourcesReleased(context);
        });
    }

    [TestMethod]
    public void CharacterAndWordTrimmingPreserveGraphemesAndWholeWords()
    {
        const string text = "alpha e\u0301😀 family👩‍👩‍👧‍👦 omega";
        TestSnapshots.Capture(300, 100, drawingContext =>
        {
            var context = new CaptureContext((IMultilineTextGeometryContext)drawingContext);
            using var probe = context.CreateTextLayout(new("alpha e\u0301😀…", new FontDescriptor("Arial", 20)));
            foreach (var trimming in new[] { TextLayoutTrimming.CharacterEllipsis, TextLayoutTrimming.WordEllipsis })
            {
                using var layout = AdvancedTextLayout.Create(context, new(text, new FontDescriptor("Arial", 20),
                    new Size(probe.Metrics.Size.Width + 1, double.PositiveInfinity), trimming: trimming, richText: RichTextDocument.FromText(text)));
                var line = layout.Metrics.Lines.Single();
                Assert.IsTrue(line.IsTrimmed && line.TextLength > 0 && line.TextLength < text.Length);
                Assert.IsTrue(StringInfo.ParseCombiningCharacters(text).Contains(line.TextLength));
                if (trimming == TextLayoutTrimming.WordEllipsis)
                    Assert.AreEqual(' ', text[line.TextLength], "A word marker must not replace part of an emoji/word.");
                layout.Draw(context, Point.Zero, Colors.Black);
                Assert.ThrowsExactly<NotSupportedException>(() => layout.GetCaretBounds(context, new TextCaretPosition(0)));
                Assert.ThrowsExactly<NotSupportedException>(() => layout.HitTestText(context, new Point(0, 5)));
                Assert.ThrowsExactly<NotSupportedException>(() => layout.GetTextRangeBounds(context, 0, 0));
            }
        });
    }

    [TestMethod]
    public void MixedMarkerFontsDoNotAssumeGloballyMonotonicWidths()
    {
        var large = new FontDescriptor("Arial", 60); var small = new FontDescriptor("Arial", 10);
        var document = new RichTextDocument(new[] {
            new RichTextRun("i", new(large, Colors.Red)),
            new RichTextRun("abcdefghij", new(small, Colors.Blue)),
            new RichTextRun("ZZZZZZ", new(large, Colors.Red)) });
        TestSnapshots.Capture(300, 100, drawingContext =>
        {
            var context = new CaptureContext((IMultilineTextGeometryContext)drawingContext);
            using var leading = context.CreateTextLayout(new("i", large));
            using var smallProbe = context.CreateTextLayout(new("abc…", small));
            using var layout = AdvancedTextLayout.Create(context, new(document.Text, small,
                new Size(leading.Metrics.Size.Width + smallProbe.Metrics.Size.Width + .1, double.PositiveInfinity),
                trimming: TextLayoutTrimming.CharacterEllipsis, richText: document));
            Assert.IsTrue(layout.Metrics.Lines[0].TextLength >= 4);
            layout.Draw(context, Point.Zero, Colors.Black);
            var marker = context.Draws.Single(draw => draw.Layout.Request.Text == "…");
            Assert.AreEqual(10d, marker.Layout.Request.Style.FontSize);
            Assert.AreEqual(Colors.Blue, marker.Color);
        });
    }

    [TestMethod]
    public void LineAndHeightLimitsTrimLastVisibleLineAcrossParagraphs()
    {
        const string text = "Hello world\r\nשלום 123 עוד מילים\r\nthird paragraph";
        TestSnapshots.Capture(500, 150, drawingContext =>
        {
            var context = new CaptureContext((IMultilineTextGeometryContext)drawingContext);
            var document = RichTextDocument.FromText(text);
            foreach (var heightLimit in new[] { false, true })
            {
                context.Draws.Clear();
                using var layout = AdvancedTextLayout.Create(context, new(text, new FontDescriptor("Arial", 20),
                    new Size(double.PositiveInfinity, heightLimit ? 40 : double.PositiveInfinity),
                    trimming: TextLayoutTrimming.WordEllipsis, maxLines: heightLimit ? null : 2, lineHeight: 20, richText: document));
                Assert.AreEqual(2, layout.Metrics.LineCount);
                Assert.IsFalse(layout.Metrics.Lines[0].IsTrimmed);
                Assert.IsTrue(layout.Metrics.Lines[1].IsTrimmed && layout.Metrics.HasOverflow);
                layout.Draw(context, Point.Zero, Colors.Black);
                var marker = context.Draws.Single(draw => draw.Layout.Request.Text == "…");
                Assert.AreEqual(layout.Metrics.Lines[1].Left, marker.Left, .01);
            }
            using var wrapped = AdvancedTextLayout.Create(context, new("alpha beta gamma delta", new FontDescriptor("Arial", 20),
                new Size(135, double.PositiveInfinity), TextLayoutWrapping.Wrap, trimming: TextLayoutTrimming.CharacterEllipsis,
                maxLines: 1, paragraphOptions: new(Justify: true)));
            Assert.IsTrue(wrapped.Metrics.Lines[0].IsTrimmed);
            Assert.IsTrue(wrapped.Metrics.Lines[0].Width <= 135);
            wrapped.Draw(context, new Point(0, 50), Colors.Black);
        });
    }

    [TestMethod]
    public void NarrowConstraintsClipAndRestoreStateWithoutInventingSourceOffsets()
    {
        var pixels = TestSnapshots.Capture(50, 50, drawingContext =>
        {
            var context = new CaptureContext((IMultilineTextGeometryContext)drawingContext);
            foreach (var width in new[] { 0d, .01 })
            {
                context.Draws.Clear();
                using var layout = AdvancedTextLayout.Create(context, new("שלום 😀", new FontDescriptor("Arial", 20),
                    new Size(width, 10), trimming: TextLayoutTrimming.CharacterEllipsis, richText: RichTextDocument.FromText("שלום 😀")));
                Assert.IsTrue(layout.Metrics.HasOverflow && layout.Metrics.Lines[0].IsTrimmed);
                Assert.AreEqual(0, layout.Metrics.Lines[0].TextLength);
                Assert.AreEqual(0d, layout.Metrics.Lines[0].Width);
                layout.Draw(context, Point.Zero, Colors.Black);
                Assert.AreEqual(0, context.Draws.Count);
            }
            using (var overflow = AdvancedTextLayout.Create(context, new("WWWWWW", new FontDescriptor("Arial", 20),
                new Size(10, 10), paragraphOptions: new()))) overflow.Draw(context, Point.Zero, Colors.Red);
            context.FillRectangle(new Rect(20, 20, 5, 5), Colors.Blue);
            AssertNativeResourcesReleased(context);
        }).CopyRgba32Pixels();
        var blue = (22 * 50 + 22) * 4;
        CollectionAssert.AreEqual(new byte[] { 0, 0, 255, 255 }, pixels[blue..(blue + 4)]);
        Assert.AreEqual(0, pixels[(5 * 50 + 15) * 4 + 3], "Finite width must clip overflowing text.");
    }

    [TestMethod]
    public void FailedEllipsisShapingReleasesEveryProvisionalAndCommittedNativeLayout()
    {
        TestSnapshots.Capture(300, 100, drawingContext =>
        {
            var context = new CaptureContext((IMultilineTextGeometryContext)drawingContext) { FailMarker = true };
            Assert.ThrowsExactly<InvalidOperationException>(() => AdvancedTextLayout.Create(context, new("first\nlong second paragraph",
                new FontDescriptor("Arial", 20), new Size(90, double.PositiveInfinity), trimming: TextLayoutTrimming.CharacterEllipsis,
                richText: RichTextDocument.FromText("first\nlong second paragraph"))));
            AssertNativeResourcesReleased(context);
            context.FailMarker = false;
            using var recovered = AdvancedTextLayout.Create(context, new("next", richText: RichTextDocument.FromText("next")));
            recovered.Draw(context, Point.Zero, Colors.Black);
            recovered.Dispose();
            AssertNativeResourcesReleased(context);
            Assert.ThrowsExactly<ObjectDisposedException>(() => recovered.Draw(context, Point.Zero, Colors.Black));
        });
    }

    private static void AssertNativeResourcesReleased(CaptureContext context)
        => Assert.IsTrue(context.Created.All(layout => layout.IsDisposed), "Accepted runs, failed probes and the owner-validation sample must all be released.");

    // Delegate shaping, pixels and geometry to the host; record published native
    // draws to verify the marker's font, color and visual edge without pixel heuristics.
    private sealed class CaptureContext(IMultilineTextGeometryContext native) : IMultilineTextGeometryContext
    {
        internal readonly List<TextLayout> Created = new();
        internal readonly List<(TextLayout Layout, double Left, double Width, Color Color)> Draws = new();
        internal bool FailMarker;
        public TextLayout CreateTextLayout(TextLayoutRequest request)
        {
            if (FailMarker && request.Text == "…") throw new InvalidOperationException("Injected marker shaping failure.");
            var result = native.CreateTextLayout(request); Created.Add(result); return result;
        }
        public void DrawTextLayout(TextLayout layout, Point origin, Color color)
        {
            Draws.Add((layout, origin.X + layout.Metrics.Lines[0].Left, layout.Metrics.Lines[0].Width, color));
            native.DrawTextLayout(layout, origin, color);
        }
        public Rect GetCaretBounds(TextLayout layout, int position) => native.GetCaretBounds(layout, position);
        public Rect GetCaretBounds(TextLayout layout, TextCaretPosition position) => native.GetCaretBounds(layout, position);
        public int HitTestTextPosition(TextLayout layout, Point point) => native.HitTestTextPosition(layout, point);
        public TextHitTestResult HitTestText(TextLayout layout, Point point) => native.HitTestText(layout, point);
        public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length) => native.GetTextRangeBounds(layout, start, length);
        public IDrawingState Save() => native.Save();
        public void ConcatTransform(DrawingTransform transform) => native.ConcatTransform(transform);
        public void ClipRectangle(Rect bounds) => native.ClipRectangle(bounds);
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) => native.FillPath(path, color, fillRule);
        public void StrokePath(IDrawingPath path, Color color, double width = 1) => native.StrokePath(path, color, width);
        public void FillRectangle(Rect bounds, Color color) => native.FillRectangle(bounds, color);
        public void FillEllipse(Rect bounds, Color color) => native.FillEllipse(bounds, color);
        public void DrawLine(Point start, Point end, Color color, double width = 1) => native.DrawLine(start, end, color, width);
    }
}
