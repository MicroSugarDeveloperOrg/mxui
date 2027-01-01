using System.Globalization;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>C434: Trimming set on DrawingTextBlock must not suppress decorations or Run backgrounds when the text is not actually truncated, while keeping selection/caret geometry strict on trimmed or clipped lines.</summary>
[TestClass]
public sealed class TrimmedTextDecorationTests
{
    private static readonly Color Red = Color.FromRgb(255, 0, 0);
    private static readonly Color Yellow = Color.FromRgb(255, 255, 0);
    private static readonly Color Blue = Color.FromRgb(0, 0, 255);
    private static readonly Color Cyan = Color.FromRgb(0, 255, 255);
    private static readonly Color Green = Color.FromRgb(0, 128, 0);

    [TestMethod]
    public void UntrimmedPlainTextDrawsUnderlineAndStyledDecorationsWhenTrimmingIsEnabled()
    {
        foreach (var trimming in new[] { TextLayoutTrimming.CharacterEllipsis, TextLayoutTrimming.WordEllipsis })
        {
            var underlineBlock = new DrawingTextBlock
            {
                Text = "short.pdf",
                Theme = null,
                Foreground = new SolidColorBrush(Colors.Black),
                TextStyle = new FontDescriptor(null, 14),
                TextDecorations = TextDecorationKind.Underline,
                Trimming = trimming
            };
            var underlineRects = DrawAndRecordFills(underlineBlock, 200, 40);
            Assert.IsTrue(underlineRects.Any(fill => fill.Color == Colors.Black && fill.Bounds.Width > 50 && fill.Bounds.Height <= 3),
                $"Expected plain underline for untrimmed text with {trimming}; fills={underlineRects.Count}.");

            var styledBlock = new DrawingTextBlock
            {
                Text = "short.pdf",
                Theme = null,
                Foreground = new SolidColorBrush(Colors.Black),
                TextStyle = new FontDescriptor(null, 14),
                TextDecorationStyles = new TextDecorationCollection
                {
                    new TextDecoration { Stroke = new SolidColorBrush(Red), StrokeThickness = 2, StrokeThicknessUnit = TextDecorationUnit.Pixel }
                },
                Trimming = trimming
            };
            var styledRects = DrawAndRecordFills(styledBlock, 200, 40);
            Assert.IsTrue(styledRects.Any(fill => fill.Color == Red && fill.Bounds.Width > 50 && Math.Abs(fill.Bounds.Height - 2) < 0.01),
                $"Expected TextDecorationStyles underline for untrimmed text with {trimming}; fills={styledRects.Count}.");
        }
    }

    [TestMethod]
    public void UntrimmedRichTextDrawsRunDecorationsAndRunBackgroundWhenTrimmingIsEnabled()
    {
        foreach (var trimming in new[] { TextLayoutTrimming.CharacterEllipsis, TextLayoutTrimming.WordEllipsis })
        {
            var block = new DrawingTextBlock
            {
                Theme = null,
                Foreground = new SolidColorBrush(Colors.Black),
                TextStyle = new FontDescriptor(null, 14),
                Trimming = trimming
            };
            block.Inlines.Add(new DrawingRun("short") { Background = new SolidColorBrush(Yellow) });
            block.Inlines.Add(new DrawingRun(".pdf")
            {
                Foreground = new SolidColorBrush(Blue),
                TextDecorations = TextDecorationKind.Underline | TextDecorationKind.Strikethrough
            });

            var fills = DrawAndRecordFills(block, 240, 40);
            Assert.IsTrue(fills.Any(fill => fill.Color == Yellow && fill.Bounds.Width > 30 && fill.Bounds.Height >= 10),
                $"Expected Run background fill for untrimmed rich text with {trimming}; fills={fills.Count}.");
            Assert.IsTrue(fills.Count(fill => fill.Color == Blue && fill.Bounds.Width > 20 && fill.Bounds.Height <= 3) >= 2,
                $"Expected Run underline and strikethrough for untrimmed rich text with {trimming}; fills={fills.Count}.");
        }
    }

    [TestMethod]
    public void ActuallyTrimmedAndClippedLinesStillRejectCaretHitTestAndSelectionGeometry()
    {
        var context = new FixedWidthTextContext();
        using var trimmedPlain = context.CreateTextLayout(new TextLayoutRequest("this text is much wider than fifty pixels",
            new FontDescriptor(null, 14), new Size(50, 30), trimming: TextLayoutTrimming.CharacterEllipsis));
        Assert.IsTrue(trimmedPlain.Metrics.Lines.Single().IsTrimmed);
        Assert.ThrowsExactly<NotSupportedException>(() => context.GetCaretBounds(trimmedPlain, new TextCaretPosition(0)));
        Assert.ThrowsExactly<NotSupportedException>(() => context.HitTestText(trimmedPlain, new Point(5, 5)));
        Assert.ThrowsExactly<NotSupportedException>(() => context.GetTextRangeBounds(trimmedPlain, 0, 1));
        Assert.IsFalse(trimmedPlain.TryGetGeometry(out _));

        using var trimmedRich = context.CreateTextLayout(new TextLayoutRequest("this text is much wider than fifty pixels",
            new FontDescriptor(null, 14), new Size(50, 30), trimming: TextLayoutTrimming.CharacterEllipsis,
            richText: RichTextDocument.FromText("this text is much wider than fifty pixels")));
        Assert.IsTrue(trimmedRich.Metrics.Lines.Single().IsTrimmed);
        Assert.ThrowsExactly<NotSupportedException>(() => context.GetCaretBounds(trimmedRich, new TextCaretPosition(0)));
        Assert.ThrowsExactly<NotSupportedException>(() => context.HitTestText(trimmedRich, new Point(5, 5)));
        Assert.ThrowsExactly<NotSupportedException>(() => context.GetTextRangeBounds(trimmedRich, 0, 1));
        Assert.IsFalse(trimmedRich.TryGetGeometry(out _));

        using var clipped = context.CreateTextLayout(new TextLayoutRequest("abc",
            new FontDescriptor(null, 14), new Size(100, 10), trimming: TextLayoutTrimming.CharacterEllipsis));
        Assert.IsFalse(clipped.Metrics.Lines.Single().IsTrimmed);
        Assert.IsTrue(clipped.Metrics.Lines.Single().Height > clipped.Metrics.Size.Height);
        Assert.ThrowsExactly<NotSupportedException>(() => context.GetCaretBounds(clipped, new TextCaretPosition(0)));
        Assert.ThrowsExactly<NotSupportedException>(() => context.GetTextRangeBounds(clipped, 0, 1));
    }

    [TestMethod]
    public void TrimmedPlainTextDrawsUnderlineAndStyledDecorationsToLastVisibleCharacterOnly()
    {
        foreach (var trimming in new[] { TextLayoutTrimming.CharacterEllipsis, TextLayoutTrimming.WordEllipsis })
        {
            // FixedWidthTextContext uses 10px per char; width 60 fits 5 visible chars (50px) + 10px ellipsis = 60px.
            var underlineBlock = new DrawingTextBlock
            {
                Text = "very-long-filename.pdf",
                Theme = null,
                Foreground = new SolidColorBrush(Colors.Black),
                TextStyle = new FontDescriptor(null, 14),
                TextDecorations = TextDecorationKind.Underline,
                Trimming = trimming
            };
            var underlineFills = DrawAndRecordFills(underlineBlock, 60, 40);
            var underline = underlineFills.SingleOrDefault(fill => fill.Color == Colors.Black && fill.Bounds.Height <= 3);
            Assert.AreNotEqual(default, underline, $"Expected trimmed plain underline for {trimming}.");
            Assert.AreEqual(0d, underline.Bounds.Left, 0.01);
            Assert.AreEqual(50d, underline.Bounds.Width, 0.01, "Underline must stop at the last visible character, excluding the ellipsis.");

            var styledBlock = new DrawingTextBlock
            {
                Text = "very-long-filename.pdf",
                Theme = null,
                Foreground = new SolidColorBrush(Colors.Black),
                TextStyle = new FontDescriptor(null, 14),
                TextDecorationStyles = new TextDecorationCollection
                {
                    new TextDecoration { Stroke = new SolidColorBrush(Red), StrokeThickness = 2, StrokeThicknessUnit = TextDecorationUnit.Pixel }
                },
                Trimming = trimming
            };
            var styledFills = DrawAndRecordFills(styledBlock, 60, 40);
            var styled = styledFills.SingleOrDefault(fill => fill.Color == Red && Math.Abs(fill.Bounds.Height - 2) < 0.01);
            Assert.AreNotEqual(default, styled, $"Expected trimmed TextDecorationStyles for {trimming}.");
            Assert.AreEqual(0d, styled.Bounds.Left, 0.01);
            Assert.AreEqual(50d, styled.Bounds.Width, 0.01);
        }

        // RTL trimmed plain text: width 65 fits 5 visible chars (50px) + 10px ellipsis = 60px, Start aligns to right (Left = 5, Right = 65).
        // Visible characters sit at [15..65] while the ellipsis sits on the left at [5..15]; underline must stay on [15..65].
        var rtlBlock = new DrawingTextBlock
        {
            Text = "مرحبا بالعالم هذا نص طويل",
            Theme = null,
            Foreground = new SolidColorBrush(Colors.Black),
            TextStyle = new FontDescriptor(null, 14),
            Direction = TextLayoutDirection.RightToLeft,
            TextDecorations = TextDecorationKind.Underline,
            Trimming = TextLayoutTrimming.CharacterEllipsis
        };
        var rtlFills = DrawAndRecordFills(rtlBlock, 65, 40);
        var rtlUnderline = rtlFills.SingleOrDefault(fill => fill.Color == Colors.Black && fill.Bounds.Height <= 3);
        Assert.AreNotEqual(default, rtlUnderline, "Expected trimmed RTL plain underline.");
        Assert.AreEqual(15d, rtlUnderline.Bounds.Left, 0.01, "RTL underline must start after the left-side ellipsis.");
        Assert.AreEqual(50d, rtlUnderline.Bounds.Width, 0.01);
        Assert.AreEqual(65d, rtlUnderline.Bounds.Right, 0.01);

        // Plain trimmed measurement is cached per layout so redrawing does not re-measure visible text every frame.
        var context = new FixedWidthTextContext();
        using var cachedLayout = context.CreateTextLayout(new TextLayoutRequest("very-long-filename.pdf",
            new FontDescriptor(null, 14), new Size(60, 40), trimming: TextLayoutTrimming.CharacterEllipsis));
        var beforeFirst = context.CreatedLayoutCount;
        var first = TextDecorationGeometry.GetBoundsWithBaseline(context, cachedLayout, 0, cachedLayout.Request.Text.Length);
        var afterFirst = context.CreatedLayoutCount;
        var second = TextDecorationGeometry.GetBoundsWithBaseline(context, cachedLayout, 0, cachedLayout.Request.Text.Length);
        var afterSecond = context.CreatedLayoutCount;
        Assert.AreEqual(1, first.Count);
        Assert.AreEqual(50d, first[0].Bounds.Width, 0.01);
        Assert.AreEqual(first[0].Bounds, second[0].Bounds);
        Assert.IsTrue(afterFirst > beforeFirst, "First call measures visible text and font sample.");
        Assert.AreEqual(afterFirst, afterSecond, "Repeated calls on the same TextLayout must reuse cached bounds without re-measuring.");

        // Width fitting only the ellipsis (0 visible characters) draws no underline.
        var ellipsisOnlyBlock = new DrawingTextBlock
        {
            Text = "very-long-filename.pdf",
            Theme = null,
            Foreground = new SolidColorBrush(Colors.Black),
            TextStyle = new FontDescriptor(null, 14),
            TextDecorations = TextDecorationKind.Underline,
            Trimming = TextLayoutTrimming.CharacterEllipsis
        };
        Assert.AreEqual(0, DrawAndRecordFills(ellipsisOnlyBlock, 10, 40).Count, "Ellipsis-only line with 0 visible chars draws no decoration.");
    }

    [TestMethod]
    public void TrimmedRichTextDrawsOnlyVisibleRunsExcludingEllipsisAndSkipsHiddenRuns()
    {
        // Width 120 with 10px chars: "Hello " (60) + "very" (40, space trimmed before …) + "…" (10) = 110.
        // Visible text ends at x=100; ellipsis sits at [100..110] and must NOT be decorated or highlighted.
        var block = new DrawingTextBlock
        {
            Theme = null,
            Foreground = new SolidColorBrush(Colors.Black),
            TextStyle = new FontDescriptor(null, 14),
            Trimming = TextLayoutTrimming.CharacterEllipsis,
            TextDecorationStyles = new TextDecorationCollection
            {
                new TextDecoration { Stroke = new SolidColorBrush(Red), StrokeThickness = 2, StrokeThicknessUnit = TextDecorationUnit.Pixel }
            }
        };
        block.Inlines.Add(new DrawingRun("Hello ") { Background = new SolidColorBrush(Yellow) });
        block.Inlines.Add(new DrawingRun("very long underlined text")
        {
            Foreground = new SolidColorBrush(Blue),
            Background = new SolidColorBrush(Cyan),
            TextDecorations = TextDecorationKind.Underline
        });
        block.Inlines.Add(new DrawingRun(" completely hidden tail")
        {
            Foreground = new SolidColorBrush(Green),
            Background = new SolidColorBrush(Green),
            TextDecorations = TextDecorationKind.Strikethrough
        });

        var fills = DrawAndRecordFills(block, 120, 40);

        // Run0 ("Hello ", 0..6): Yellow background covers [0..60].
        var yellowBg = fills.SingleOrDefault(fill => fill.Color == Yellow && fill.Bounds.Height >= 10);
        Assert.AreNotEqual(default, yellowBg, "Run0 before cut must keep its background.");
        Assert.AreEqual(0d, yellowBg.Bounds.Left, 0.01);
        Assert.AreEqual(60d, yellowBg.Bounds.Right, 0.01);

        // Run1 (straddles truncation cut): Cyan background & Blue underline cover visible "very" [60..100], excluding ellipsis [100..110].
        var cyanBg = fills.SingleOrDefault(fill => fill.Color == Cyan && fill.Bounds.Height >= 10);
        Assert.AreNotEqual(default, cyanBg, "Straddling Run1 must draw background over visible characters.");
        Assert.AreEqual(60d, cyanBg.Bounds.Left, 0.01);
        Assert.AreEqual(100d, cyanBg.Bounds.Right, 0.01, "Straddling Run1 background must stop at last visible char, excluding ellipsis.");

        var blueUnderline = fills.SingleOrDefault(fill => fill.Color == Blue && fill.Bounds.Height <= 3);
        Assert.AreNotEqual(default, blueUnderline, "Straddling Run1 must draw underline over visible characters.");
        Assert.AreEqual(60d, blueUnderline.Bounds.Left, 0.01);
        Assert.AreEqual(100d, blueUnderline.Bounds.Right, 0.01);

        // TextDecorationStyles (Red): covers Run0 [0..60] and visible Run1 [60..100], excluding ellipsis.
        var redLines = fills.Where(fill => fill.Color == Red && Math.Abs(fill.Bounds.Height - 2) < 0.01).ToArray();
        Assert.AreEqual(2, redLines.Length);
        Assert.AreEqual(0d, redLines.Min(r => r.Bounds.Left), 0.01);
        Assert.AreEqual(100d, redLines.Max(r => r.Bounds.Right), 0.01);

        // Run2 (completely after truncation cut): must draw NOTHING.
        Assert.IsFalse(fills.Any(fill => fill.Color == Green), "Completely hidden Run must draw neither background nor decoration.");

        // RTL rich text (width 75): visible prefix sits against right edge 75; left-side ellipsis (10px) must NOT be covered.
        var rtlRich = new DrawingTextBlock
        {
            Theme = null,
            Foreground = new SolidColorBrush(Colors.Black),
            TextStyle = new FontDescriptor(null, 14),
            Direction = TextLayoutDirection.RightToLeft,
            Trimming = TextLayoutTrimming.CharacterEllipsis
        };
        rtlRich.Inlines.Add(new DrawingRun("مرحبا بالعالم هذا نص طويل")
        {
            Foreground = new SolidColorBrush(Blue),
            Background = new SolidColorBrush(Cyan),
            TextDecorations = TextDecorationKind.Underline
        });
        var rtlFills = DrawAndRecordFills(rtlRich, 75, 40);
        var rtlBg = rtlFills.SingleOrDefault(fill => fill.Color == Cyan && fill.Bounds.Height >= 10);
        var rtlLine = rtlFills.SingleOrDefault(fill => fill.Color == Blue && fill.Bounds.Height <= 3);
        Assert.AreNotEqual(default, rtlBg, "RTL trimmed rich text must draw background.");
        Assert.AreNotEqual(default, rtlLine, "RTL trimmed rich text must draw underline.");
        Assert.AreEqual(75d, rtlBg.Bounds.Right, 0.01, "RTL Start aligns text to right edge.");
        // Width 75 fits "مرحبا" (50px, space trimmed) + "…" (10px) = 60px -> visible chars at [25..75], ellipsis at [15..25].
        Assert.AreEqual(50d, rtlBg.Bounds.Width, 0.01, "RTL trimmed rich text must exclude left-edge ellipsis.");
        Assert.AreEqual(rtlBg.Bounds.Left, rtlLine.Bounds.Left, 0.01);
        Assert.AreEqual(rtlBg.Bounds.Width, rtlLine.Bounds.Width, 0.01);
    }

    [TestMethod]
    public void CutAtRunBoundaryAndMaxLinesHiddenParagraphStopBeforeEllipsis()
    {
        // Width 60: "Hello" (50) + "…" (10) = 60. Cut is right at index 5 (boundary between Run0 and Run1).
        var boundaryBlock = new DrawingTextBlock
        {
            Theme = null,
            Foreground = new SolidColorBrush(Colors.Black),
            TextStyle = new FontDescriptor(null, 14),
            Trimming = TextLayoutTrimming.CharacterEllipsis
        };
        boundaryBlock.Inlines.Add(new DrawingRun("Hello")
        {
            Foreground = new SolidColorBrush(Blue),
            TextDecorations = TextDecorationKind.Underline
        });
        boundaryBlock.Inlines.Add(new DrawingRun("world") { Foreground = new SolidColorBrush(Colors.Black) });

        var boundaryFills = DrawAndRecordFills(boundaryBlock, 60, 40);
        var run0Underline = boundaryFills.SingleOrDefault(fill => fill.Color == Blue && fill.Bounds.Height <= 3);
        Assert.AreNotEqual(default, run0Underline);
        Assert.AreEqual(0d, run0Underline.Bounds.Left, 0.01);
        Assert.AreEqual(50d, run0Underline.Bounds.Right, 0.01);

        // Even with whole-block Underline, ellipsis receives no underline: stops at x=50.
        boundaryBlock.TextDecorations = TextDecorationKind.Underline;
        var wholeFills = DrawAndRecordFills(boundaryBlock, 60, 40);
        var allUnderlines = wholeFills.Where(fill => fill.Bounds.Height <= 3).ToArray();
        Assert.AreEqual(0d, allUnderlines.Min(r => r.Bounds.Left), 0.01);
        Assert.AreEqual(50d, allUnderlines.Max(r => r.Bounds.Right), 0.01);

        // MaxLines=1 with LineBreak: second paragraph Run is completely hidden and ellipsis gets no underline -> stops at x=30 ("abc").
        var maxLinesBlock = new DrawingTextBlock
        {
            Theme = null,
            Foreground = new SolidColorBrush(Colors.Black),
            TextStyle = new FontDescriptor(null, 14),
            MaxLines = 1,
            Trimming = TextLayoutTrimming.CharacterEllipsis,
            TextDecorations = TextDecorationKind.Underline
        };
        maxLinesBlock.Inlines.Add(new DrawingRun("abc"));
        maxLinesBlock.Inlines.Add(new DrawingLineBreak());
        maxLinesBlock.Inlines.Add(new DrawingRun("hidden") { Foreground = new SolidColorBrush(Green), Background = new SolidColorBrush(Green) });

        var maxLinesFills = DrawAndRecordFills(maxLinesBlock, 200, 40);
        Assert.IsFalse(maxLinesFills.Any(fill => fill.Color == Green), "Hidden paragraph Run must draw nothing.");
        var visibleUnderlines = maxLinesFills.Where(fill => fill.Color == Colors.Black && fill.Bounds.Height <= 3).ToArray();
        Assert.AreEqual(0d, visibleUnderlines.Min(r => r.Bounds.Left), 0.01);
        Assert.AreEqual(30d, visibleUnderlines.Max(r => r.Bounds.Right), 0.01, "Underline covers visible 'abc' (30px) and excludes ellipsis.");
    }

    [TestMethod]
    public void TrimmedButVerticallyClippedLinesDrawNoDecorations()
    {
        var context = new FixedWidthTextContext();
        // Line height is 20px; layout constraint height 10 clips the trimmed line vertically (Top + Height > Metrics.Size.Height).
        using var plainClipped = context.CreateTextLayout(new TextLayoutRequest("very-long-filename.pdf",
            new FontDescriptor(null, 14), new Size(60, 10), trimming: TextLayoutTrimming.CharacterEllipsis));
        Assert.IsTrue(plainClipped.Metrics.Lines.Single().IsTrimmed);
        Assert.IsTrue(plainClipped.Metrics.Lines.Single().Top + plainClipped.Metrics.Lines.Single().Height > plainClipped.Metrics.Size.Height + 0.001);
        Assert.AreEqual(0, TextDecorationGeometry.GetBoundsWithBaseline(context, plainClipped, 0, plainClipped.Request.Text.Length).Count,
            "Vertically clipped plain trimmed line must return no decoration bounds.");

        var richDoc = RichTextDocument.FromText("very-long-filename.pdf");
        using var richClipped = context.CreateTextLayout(new TextLayoutRequest(richDoc.Text,
            new FontDescriptor(null, 14), new Size(60, 10), trimming: TextLayoutTrimming.CharacterEllipsis, richText: richDoc));
        Assert.IsTrue(richClipped.Metrics.Lines.Single().IsTrimmed);
        Assert.IsTrue(richClipped.Metrics.Lines.Single().Top + richClipped.Metrics.Lines.Single().Height > richClipped.Metrics.Size.Height + 0.001);
        Assert.AreEqual(0, TextDecorationGeometry.GetBoundsWithBaseline(context, richClipped, 0, richDoc.Text.Length).Count,
            "Vertically clipped rich trimmed line must return no decoration bounds.");
    }

    private static List<(Rect Bounds, Color Color)> DrawAndRecordFills(DrawingTextBlock block, double width, double height)
    {
        var context = new FixedWidthTextContext();
        block.Measure(width, height);
        block.Arrange(new Rect(0, 0, width, height));
        block.Draw(context);
        return context.Fills;
    }

    private sealed class FixedWidthTextContext : IMultilineTextGeometryContext, IBrushDrawingContext
    {
        private const double CharWidth = 10;
        private const double LineHeight = 20;
        private const double Baseline = 15;
        internal readonly List<(Rect Bounds, Color Color)> Fills = new();
        internal int CreatedLayoutCount { get; private set; }

        public TextLayout CreateTextLayout(TextLayoutRequest request)
        {
            CreatedLayoutCount++;
            if (AdvancedTextLayout.RequiresComposition(request))
                return AdvancedTextLayout.Create(this, request);
            return new FakeTextLayout(request, CharWidth, LineHeight, Baseline);
        }

        public void DrawTextLayout(TextLayout layout, Point origin, Color color)
        {
            if (layout is AdvancedTextLayout advanced) advanced.Draw(this, origin, color);
        }

        public Rect GetCaretBounds(TextLayout layout, int position) => GetCaretBounds(layout, new TextCaretPosition(position));
        public Rect GetCaretBounds(TextLayout layout, TextCaretPosition position) =>
            layout is AdvancedTextLayout advanced ? advanced.GetCaretBounds(this, position) : ((FakeTextLayout)layout).Caret(position);
        public int HitTestTextPosition(TextLayout layout, Point point) => HitTestText(layout, point).Position.TextPosition;
        public TextHitTestResult HitTestText(TextLayout layout, Point point) =>
            layout is AdvancedTextLayout advanced ? advanced.HitTestText(this, point) : ((FakeTextLayout)layout).Hit(point);
        public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length) =>
            layout is AdvancedTextLayout advanced ? advanced.GetTextRangeBounds(this, start, length) : ((FakeTextLayout)layout).Range(start, length);

        public IDrawingState Save() => NoopState.Instance;
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void FillRectangle(Rect bounds, Color color) => Fills.Add((bounds, color));
        public void FillRectangle(Rect bounds, Brush brush)
        {
            if (brush is SolidColorBrush solid) Fills.Add((bounds, solid.Color));
        }
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
        public void FillPath(DrawingPath path, Rect brushBounds, Brush brush, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
        public void FillEllipse(Rect bounds, Color color) { }

        private sealed class NoopState : IDrawingState
        {
            internal static readonly NoopState Instance = new();
            public void Dispose() { }
        }

        private sealed class FakeTextLayout : TextLayout
        {
            private readonly double _charWidth;
            private readonly double _lineHeight;
            private TextGeometry? _geometry;

            internal FakeTextLayout(TextLayoutRequest request, double charWidth, double lineHeight, double baseline)
                : base(request, BuildMetrics(request, charWidth, lineHeight, baseline))
            {
                _charWidth = charWidth;
                _lineHeight = lineHeight;
            }

            private static TextLayoutMetrics BuildMetrics(TextLayoutRequest request, double charWidth, double lineHeight, double baseline)
            {
                if (request.Text.Length == 0)
                    return new TextLayoutMetrics(Size.Zero, Array.Empty<TextLineMetrics>());
                var naturalWidth = request.Text.Length * charWidth;
                var overflowsWidth = !double.IsPositiveInfinity(request.Constraint.Width) && naturalWidth > request.Constraint.Width;
                var trimmed = request.Trimming != TextLayoutTrimming.None && overflowsWidth;
                var visibleLength = trimmed ? Math.Max(0, (int)Math.Floor((request.Constraint.Width - charWidth) / charWidth)) : request.Text.Length;
                var lineWidth = trimmed ? Math.Min(request.Constraint.Width, (visibleLength + 1) * charWidth) : naturalWidth;
                var height = request.LineHeight ?? lineHeight;
                var layoutWidth = double.IsPositiveInfinity(request.Constraint.Width) ? lineWidth : request.Constraint.Width;
                var layoutHeight = double.IsPositiveInfinity(request.Constraint.Height) ? height : Math.Min(request.Constraint.Height, height);
                var overflow = overflowsWidth || height > request.Constraint.Height || trimmed;
                var rtl = request.Direction == TextLayoutDirection.RightToLeft;
                var left = request.Alignment switch
                {
                    TextLayoutAlignment.Center => (layoutWidth - lineWidth) / 2,
                    TextLayoutAlignment.Start when rtl => layoutWidth - lineWidth,
                    TextLayoutAlignment.End when !rtl => layoutWidth - lineWidth,
                    _ => 0d
                };
                var line = new TextLineMetrics(0, visibleLength, left, 0, lineWidth, height, Math.Min(height, baseline), trimmed);
                return new TextLayoutMetrics(new Size(layoutWidth, layoutHeight), new[] { line }, overflow);
            }

            private TextGeometry Geometry => _geometry ??= new TextGeometry(Request, Metrics, ReadCells, _ => 0, _lineHeight);

            private IReadOnlyList<TextGeometryCell> ReadCells(int lineIndex)
            {
                var line = Metrics.Lines[lineIndex];
                var starts = StringInfo.ParseCombiningCharacters(Request.Text);
                var cells = new List<TextGeometryCell>();
                foreach (var pos in starts.Where(p => p >= line.TextStart && p < line.TextStart + line.TextLength))
                {
                    var idx = Array.BinarySearch(starts, pos);
                    var end = Math.Min(line.TextStart + line.TextLength, idx + 1 < starts.Length ? starts[idx + 1] : Request.Text.Length);
                    cells.Add(new TextGeometryCell(pos, end, (pos - line.TextStart) * _charWidth, (end - line.TextStart) * _charWidth));
                }
                return cells;
            }

            internal Rect Caret(TextCaretPosition position) => Geometry.Caret(position);
            internal TextHitTestResult Hit(Point point) => Geometry.Hit(point);
            internal IReadOnlyList<Rect> Range(int start, int length) => Geometry.Range(start, length);
            protected override ITextGeometry? CreateGeometryCore()
            {
                try { return Geometry; }
                catch (NotSupportedException) { return null; }
            }
            protected override void DisposeCore() { }
        }
    }
}
