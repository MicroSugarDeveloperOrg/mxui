using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard Inline.BaselineAlignment, applied by the shared rich-text layout every backend uses. Range and
/// caret geometry cover the whole line (selection height), so placement is checked on the drawn ink.</summary>
[TestClass]
public sealed class TextBaselineAlignmentTests
{
    private const int Width = 300, Height = 200;
    private static readonly FontDescriptor Font = new("Arial", 20);

    private sealed class Drawn : IDisposable
    {
        private readonly Rect[] _ranges = new Rect[2];
        public TextLayout Layout { get; private set; } = null!;
        private readonly byte[] _pixels;
        public Drawn(RichTextDocument document)
        {
            _pixels = TestSnapshots.Capture(Width, Height, drawing =>
            {
                var context = (IMultilineTextGeometryContext)drawing;
                Layout = context.CreateTextLayout(new(document.Text, Font, richText: document));
                context.DrawTextLayout(Layout, new Point(10, 10), Colors.Black);
                for (int i = 0; i < _ranges.Length; i++)
                    _ranges[i] = ((ITextRangeGeometryContext)drawing).GetTextRangeBounds(Layout, i, 1)[0];
            }).CopyRgba32Pixels();
        }
        /// <summary>Topmost and bottommost inked rows within one character's columns.</summary>
        public (int Top, int Bottom) Ink(int index)
        {
            var range = _ranges[index];
            int left = (int)Math.Ceiling(range.X + 10), right = (int)Math.Floor(range.Right + 10);
            int top = int.MaxValue, bottom = -1;
            for (var y = 0; y < Height; y++)
                for (var x = left; x < right; x++)
                    if (_pixels[(y * Width + x) * 4 + 3] > 96) { top = Math.Min(top, y); bottom = Math.Max(bottom, y); }
            Assert.IsTrue(bottom >= 0, $"Character {index} has ink.");
            return (top, bottom);
        }
        public void Dispose() { Layout.Dispose(); }
    }

    private static RichTextDocument Formula(BaselineAlignment alignment)
        => new(new[] { new RichTextRun("x"), new RichTextRun("2", new TextRunStyle { BaselineAlignment = alignment }), new RichTextRun("x") });

    [TestMethod]
    public void SuperscriptAndSubscriptShiftTheRunAndGrowTheLine()
    {
        using var plain = new Drawn(Formula(BaselineAlignment.Baseline));
        using var super = new Drawn(Formula(BaselineAlignment.Superscript));
        using var sub = new Drawn(Formula(BaselineAlignment.Subscript));
        // "2" and "x" both sit on the baseline (glyph bottoms) when not shifted.
        var plainOffset = plain.Ink(1).Bottom - plain.Ink(0).Bottom;
        Assert.AreEqual(20d / 3, plainOffset - (super.Ink(1).Bottom - super.Ink(0).Bottom), 1.0, "Superscript is raised by a third of the font size.");
        Assert.AreEqual(4d, (sub.Ink(1).Bottom - sub.Ink(0).Bottom) - plainOffset, 1.0, "Subscript is lowered by a fifth of the font size.");
        Assert.IsTrue(super.Layout.Metrics.Lines[0].Height > plain.Layout.Metrics.Lines[0].Height, "The line grows above.");
        Assert.IsTrue(sub.Layout.Metrics.Lines[0].Height > plain.Layout.Metrics.Lines[0].Height, "The line grows below.");
        Assert.IsTrue(super.Ink(0).Top > plain.Ink(0).Top, "Baseline text moves down to make room for the raised run.");
    }

    [TestMethod]
    [DataRow(BaselineAlignment.Top)]
    [DataRow(BaselineAlignment.Center)]
    [DataRow(BaselineAlignment.Bottom)]
    [DataRow(BaselineAlignment.Baseline)]
    public void LineBoxAlignmentsPlaceASmallRunAgainstATallOne(BaselineAlignment alignment)
    {
        using var drawn = new Drawn(new RichTextDocument(new[] {
            new RichTextRun("X", new TextRunStyle(new FontDescriptor("Arial", 48))),
            new RichTextRun("o", new TextRunStyle(new FontDescriptor("Arial", 12)) { BaselineAlignment = alignment }) }));
        var tall = drawn.Ink(0); var small = drawn.Ink(1);
        var middle = (tall.Top + tall.Bottom) / 2.0;
        switch (alignment)
        {
            case BaselineAlignment.Top: Assert.IsTrue(small.Bottom < middle, $"Top: {small} above the middle of {tall}."); break;
            case BaselineAlignment.Bottom: Assert.IsTrue(small.Bottom > tall.Bottom, $"Bottom: {small} below the tall run's baseline {tall}."); break;
            case BaselineAlignment.Center: Assert.IsTrue(small.Top < middle + 6 && small.Bottom > middle - 6, $"Center: {small} around {middle}."); break;
            default: Assert.AreEqual(tall.Bottom, small.Bottom, 1, "Baseline: both glyphs end on the baseline."); break;
        }
    }

    [TestMethod]
    public void HitTestingFollowsTheShiftedRun()
    {
        TestSnapshots.Capture(Width, Height, drawing =>
        {
            var document = Formula(BaselineAlignment.Superscript);
            var context = (IMultilineTextGeometryContext)drawing;
            using var layout = context.CreateTextLayout(new(document.Text, Font, richText: document));
            context.DrawTextLayout(layout, new Point(10, 10), Colors.Black);
            var range = ((ITextRangeGeometryContext)drawing).GetTextRangeBounds(layout, 1, 1)[0];
            var hit = context.HitTestText(layout, new Point(range.X + range.Width * .75, range.Y + range.Height / 2));
            Assert.AreEqual(2, hit.Position.TextPosition);
        });
    }

    [TestMethod]
    public void InlinesCarryAlignmentAndSpansPassItOn()
    {
        using var text = new DrawingTextBlock();
        var span = new DrawingSpan { BaselineAlignment = BaselineAlignment.Superscript };
        span.Inlines.Add(new DrawingRun { Text = "2" });
        span.Inlines.Add(new DrawingRun { Text = "n", BaselineAlignment = BaselineAlignment.Baseline });
        text.Inlines!.Add(new DrawingRun { Text = "x" }); text.Inlines.Add(span);
        var runs = text.RichText!.Runs;
        Assert.AreEqual(BaselineAlignment.Baseline, runs.Single(r => r.Text == "x").Style.BaselineAlignment);
        Assert.AreEqual(BaselineAlignment.Superscript, runs.Single(r => r.Text == "2").Style.BaselineAlignment);
        Assert.AreEqual(BaselineAlignment.Baseline, runs.Single(r => r.Text == "n").Style.BaselineAlignment, "An explicit value overrides the span.");
    }

    [TestMethod]
    public void AdjacentRunsDifferingOnlyInAlignmentStaySeparate()
    {
        var document = new RichTextDocument(new[] { new RichTextRun("a"), new RichTextRun("b", new TextRunStyle { BaselineAlignment = BaselineAlignment.Subscript }) });
        Assert.AreEqual(2, document.Runs.Count);
        Assert.AreEqual(BaselineAlignment.Subscript, document.StyleAt(1).BaselineAlignment);
    }
}
