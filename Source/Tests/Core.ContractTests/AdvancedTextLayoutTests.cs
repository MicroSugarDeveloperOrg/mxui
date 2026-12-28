using System.Globalization;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class AdvancedTextLayoutTests
{
    [TestMethod]
    public void ColorChangesPreserveArabicShapingAndExplicitBidiAcrossSoftLines()
    {
        const string text = "\u202bשלום \u2066abc def\u2069 سلام\u202c";
        var document = RichTextDocument.FromText(text).ApplyStyle(20, 1, new(Color: Colors.Red));
        TestSnapshots.Capture(200, 250, drawingContext =>
        {
            var context = (IMultilineTextGeometryContext)drawingContext;
            using var plain = context.CreateTextLayout(new("سلام", new FontDescriptor("Arial", 24)));
            var arabic = RichTextDocument.FromText("سلام").ApplyStyle(1, 1, new(Color: Colors.Red));
            using var colored = context.CreateTextLayout(new(arabic.Text, new FontDescriptor("Arial", 24), richText: arabic));
            Assert.AreEqual(plain.Metrics.Size.Width, colored.Metrics.Size.Width, 0.01);
            context.DrawTextLayout(colored, Point.Zero, Colors.Black);
            using var wrapped = context.CreateTextLayout(new(text, new FontDescriptor("Arial", 20),
                new Size(95, double.PositiveInfinity), TextLayoutWrapping.Wrap, richText: document));
            Assert.IsTrue(wrapped.Metrics.LineCount > 1);
            foreach (var start in StringInfo.ParseCombiningCharacters(text))
                Assert.IsTrue(double.IsFinite(context.GetCaretBounds(wrapped, new TextCaretPosition(start)).X));
            context.DrawTextLayout(wrapped, new Point(0, 40), Colors.Black);
        });
    }
    [TestMethod]
    public void MixedFontColorAndParagraphDirectionUseNativeGeometry()
    {
        var document = new RichTextDocument(new[] {
            new RichTextRun("Hello ", new(new FontDescriptor("Arial", 16), Colors.Red)),
            new RichTextRun("中文 e\u0301😀", new(new FontDescriptor("Arial", 26), Colors.Blue)),
            new RichTextRun("\nשלום 123 (abc)") });
        var pixels = TestSnapshots.Capture(400, 180, drawingContext =>
        {
            var context = (IMultilineTextGeometryContext)drawingContext;
            using var layout = context.CreateTextLayout(new(document.Text, new FontDescriptor("Arial", 18),
                constraint: new Size(380, double.PositiveInfinity), richText: document));
            Assert.IsInstanceOfType<AdvancedTextLayout>(layout);
            Assert.AreEqual(2, layout.Metrics.LineCount);
            Assert.IsTrue(layout.Metrics.Lines[0].Height > layout.Metrics.Lines[1].Height);
            Assert.IsTrue(layout.Metrics.Lines[1].Left > 0);
            foreach (var start in StringInfo.ParseCombiningCharacters(document.Text))
            {
                var caret = context.GetCaretBounds(layout, new TextCaretPosition(start));
                Assert.IsTrue(double.IsFinite(caret.X));
            }
            context.DrawTextLayout(layout, Point.Zero, Colors.Black);
            Assert.IsTrue(context.GetTextRangeBounds(layout, 0, document.Text.Length).Count >= 2);
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.GetCaretBounds(layout, document.Text.IndexOf('\u0301')));
        }).CopyRgba32Pixels();
        Assert.IsTrue(pixels.Where((_, i) => i % 4 == 3).Any(value => value > 0));
    }
    [TestMethod]
    public void JustificationExpandsSpacesOnlyOnNonFinalSoftLines()
    {
        const string text = "alpha beta gamma delta epsilon";
        TestSnapshots.Capture(200, 220, drawingContext =>
        {
            var context = (IMultilineTextGeometryContext)drawingContext;
            using var layout = context.CreateTextLayout(new(text, new FontDescriptor("Arial", 18),
                new Size(170, double.PositiveInfinity), TextLayoutWrapping.Wrap, paragraphOptions: new(Justify: true)));
            Assert.IsTrue(layout.Metrics.LineCount > 1);
            Assert.AreEqual(170d, layout.Metrics.Lines[0].Width, 0.01);
            Assert.IsTrue(layout.Metrics.Lines[^1].Width < 170);
            var fragments = ((AdvancedTextLayout)layout).GetParagraphFragments();
            Assert.IsTrue(fragments.Any(fragment => fragment.Line == 0 && fragment.LetterSpacing > 0));
            Assert.IsFalse(fragments.Any(fragment => fragment.Line == layout.Metrics.LineCount - 1 && fragment.LetterSpacing != 0));
            // The text ends at the edge; the space before the line break reaches beyond it.
            Assert.IsTrue(layout.Metrics.Lines[0].TrailingWhitespaceLength == 1);
            Assert.AreEqual(layout.Metrics.Lines[0].WidthIncludingTrailingWhitespace,
                fragments.Where(fragment => fragment.Line == 0).Max(fragment => fragment.Bounds.Right), 0.01);
            var boundary = layout.Metrics.Lines[1].TextStart;
            var before = context.GetCaretBounds(layout, new TextCaretPosition(boundary, TextCaretAffinity.Upstream));
            var after = context.GetCaretBounds(layout, new TextCaretPosition(boundary));
            Assert.IsTrue(after.Y > before.Y);
            var hit = context.HitTestText(layout, new Point(after.X, after.Y + 2));
            Assert.AreEqual(boundary, hit.Position.TextPosition);
        });
    }
    [TestMethod]
    public void ExplicitHyphenationPreservesSourceOffsetsAndLayoutOwnership()
    {
        TestSnapshots.Capture(200, 220, drawingContext =>
        {
            var context = (IMultilineTextGeometryContext)drawingContext;
            var provider = new DictionaryTextLineBreakProvider(new[] { ("en", "typography", (IReadOnlyList<int>)new[] { 3, 6 }) });
            using var hyphenProbe = context.CreateTextLayout(new("typ-", new FontDescriptor("Arial", 18)));
            using var layout = context.CreateTextLayout(new("typography", new FontDescriptor("Arial", 18),
                new Size(hyphenProbe.Metrics.Size.Width + .1, double.PositiveInfinity), TextLayoutWrapping.Wrap, language: "en", paragraphOptions: new(BreakProvider: provider)));
            Assert.AreEqual(3, layout.Metrics.Lines[0].TextLength);
            Assert.AreEqual(3, layout.Metrics.Lines[1].TextStart);
            var fragments = ((AdvancedTextLayout)layout).GetParagraphFragments();
            var marker = fragments.Single(fragment => fragment.Line == 0 && fragment.Marker is not null);
            Assert.AreEqual("-", marker.Marker);
            Assert.AreEqual(3, marker.Start);
            Assert.AreEqual(0, marker.Length);
            Assert.AreEqual("typography", string.Concat(fragments.Where(fragment => fragment.Marker is null)
                .Select(fragment => layout.Request.Text.Substring(fragment.Start, fragment.Length))));
            context.DrawTextLayout(layout, Point.Zero, Colors.Black);
            layout.Dispose();
            Assert.ThrowsExactly<ObjectDisposedException>(() => context.DrawTextLayout(layout, Point.Zero, Colors.Black));
        });
    }

    [TestMethod]
    public void RichGlyphStrokeUsesWrappedBidiGeometryAndRejectsReleasedLayouts()
    {
        var pixels = TestSnapshots.Capture(320, 180, drawingContext =>
        {
            var context = (IMultilineTextGeometryContext)drawingContext;
            var stroke = (ITextStrokeDrawingContext)drawingContext;
            var document = new RichTextDocument(new[] {
                new RichTextRun("Latin ", new(new FontDescriptor("Arial", 24), Colors.Red)),
                new RichTextRun("שלום wrapped text", new(new FontDescriptor("Arial", 30), Colors.Blue)) });
            using var layout = context.CreateTextLayout(new(document.Text, new FontDescriptor("Arial", 24),
                new Size(150, double.PositiveInfinity), TextLayoutWrapping.Wrap, richText: document));
            Assert.IsGreaterThan(1, layout.Metrics.LineCount);
            stroke.StrokeTextLayout(layout, new Point(20, 15), Colors.Lime, new DrawingStrokeStyle(2));
            TestSnapshots.Capture(320, 180, foreign =>
                Assert.ThrowsExactly<ArgumentException>(() => ((ITextStrokeDrawingContext)foreign).StrokeTextLayout(layout, Point.Zero, Colors.White, new DrawingStrokeStyle(2))));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => stroke.StrokeTextLayout(layout, new Point(double.NaN, 0), Colors.White, new DrawingStrokeStyle(2)));
            layout.Dispose();
            Assert.ThrowsExactly<ObjectDisposedException>(() => stroke.StrokeTextLayout(layout, Point.Zero, Colors.White, new DrawingStrokeStyle(2)));
        }).CopyRgba32Pixels();
        Assert.IsGreaterThan(100, Enumerable.Range(0, pixels.Length / 4).Count(i => pixels[i * 4 + 1] > 128 && pixels[i * 4 + 3] > 128));
    }
}
