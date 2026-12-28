using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>The end of a line is the same on every text back end: the width excludes trailing whitespace, and both
/// widths, the whitespace and the newline can be read.</summary>
internal static class TextLineEndContract
{
    private static readonly FontDescriptor Font = new("Arial", 20);

    internal static void Verify(IMultilineTextGeometryContext context, bool rich, double tolerance)
    {
        double WidthOf(string text) { using var layout = Create(context, text, rich, 1000); return layout.Metrics.Lines[0].WidthIncludingTrailingWhitespace; }
        double word = WidthOf("ab"), spaces = WidthOf("ab   ") - word;
        Assert.IsTrue(spaces > 5, $"spaces {spaces}");

        using (var layout = Create(context, "ab   \r\ncd\n", rich, 1000))
        {
            Check(layout.Metrics.Lines[0], 5, 3, 2, 0, word, spaces, "newline");
            Assert.AreEqual(1, layout.Metrics.Lines[1].NewlineLength);
            Assert.AreEqual(0, layout.Metrics.Lines[1].TrailingWhitespaceLength);
        }
        // Whitespace at the end does not move aligned text.
        foreach (var (alignment, left) in new[] { (TextLayoutAlignment.Start, 0d), (TextLayoutAlignment.Center, (200 - word) / 2), (TextLayoutAlignment.End, 200 - word) })
        {
            using var layout = Create(context, "ab   ", rich, 200, alignment);
            Check(layout.Metrics.Lines[0], 5, 3, 0, left, word, spaces, alignment.ToString());
        }
        using (var layout = Create(context, "ab   ", rich, 200, direction: TextLayoutDirection.RightToLeft))
            Check(layout.Metrics.Lines[0], 5, 3, 0, 200 - word, word, spaces, "right to left");
        using (var layout = Create(context, "ab cd", rich, word + spaces / 3 + 2, wrapping: TextLayoutWrapping.Wrap))
        {
            var line = layout.Metrics.Lines[0];
            Assert.AreEqual(1, line.TrailingWhitespaceLength, "wrapped");
            Assert.AreEqual(word, line.Width, tolerance, "wrapped");
            Assert.AreEqual(word + spaces / 3, line.WidthIncludingTrailingWhitespace, tolerance, "wrapped");
        }
        // A no-break space is text.
        using (var layout = Create(context, "ab\u00a0", rich, 1000))
            Assert.AreEqual(0, layout.Metrics.Lines[0].TrailingWhitespaceLength);

        void Check(TextLineMetrics line, int length, int whitespace, int newline, double left, double width, double trailing, string name)
        {
            Assert.AreEqual(length, line.TextLength, name);
            Assert.AreEqual(whitespace, line.TrailingWhitespaceLength, name);
            Assert.AreEqual(newline, line.NewlineLength, name);
            Assert.AreEqual(width, line.Width, tolerance, name);
            Assert.AreEqual(width + trailing, line.WidthIncludingTrailingWhitespace, tolerance, name);
            Assert.AreEqual(left, line.Left, tolerance, name);
        }
    }

    private static TextLayout Create(IMultilineTextGeometryContext context, string text, bool rich, double width,
        TextLayoutAlignment alignment = TextLayoutAlignment.Start, TextLayoutDirection direction = TextLayoutDirection.LeftToRight,
        TextLayoutWrapping wrapping = TextLayoutWrapping.NoWrap)
        => context.CreateTextLayout(new TextLayoutRequest(text, Font, new Size(width, 400), wrapping, alignment: alignment, direction: direction,
            richText: rich ? RichTextDocument.FromText(text).ApplyStyle(0, 1, new(Color: Colors.Red)) : null));
}
