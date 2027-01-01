using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Typography;
using CoreText;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

#if IOS
using NativeTextLayout = MicroSugar.Mxui.iOS.Rendering.AppleTextLayout;
namespace MicroSugar.Mxui.iOS.Rendering.Tests;
#else
using NativeTextLayout = MicroSugar.Mxui.macOS.Rendering.AppleTextLayout;
namespace MicroSugar.Mxui.macOS.Rendering.Tests;
#endif

[TestClass]
public sealed class AppleTextLayoutTests
{
    [TestMethod]
    public void FormattedLinesMatchParagraphPixels()
    {
        var backend = new AppleDrawingSnapshotBackend();
        Assert.IsTrue(backend.TryGetTextLayoutProvider(1, out var provider));
        MicroSugar.Mxui.ContractTests.FormattedLinePixels.Verify(backend, provider!);
    }

    [TestMethod]
    public void SingleLineGeometryUsesCoreTextAndTextElementBoundaries()
    {
        var owner = new object();
        using var layout = NativeTextLayout.Create(new TextLayoutRequest("A😀B",
            new FontDescriptor(fontSize: 20)), owner, 7);
        var font = new FontDescriptor(fontSize: 20);
        Assert.AreEqual(FontLookupStatus.Found, NativeTextLayout.GetGlyph(font, 'A', out var glyph));
        Assert.AreNotEqual((ushort)0, glyph);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => NativeTextLayout.GetGlyph(font, 0xd800, out _));
        Assert.AreEqual(FontLookupStatus.Found, NativeTextLayout.Match(font, 0x1f680, out var emojiMatch, null));
        Assert.IsTrue(emojiMatch!.GlyphIndex > 0);
        Assert.IsTrue(layout.TryGetGeometry(out var detached));
        var first = layout.GetCaretBounds(owner, 7, 1);
        Assert.AreEqual(first, detached!.HitTestTextPosition(new TextCaretPosition(2)));
        Assert.IsTrue(new AppleDrawingSnapshotBackend().TryGetTextLayoutProvider(2, out var provider));
        using var snapshot = provider!.CreateTextLayout(layout.Request);
        Assert.IsTrue(snapshot.TryGetGeometry(out var query));
        Assert.AreEqual(first, query!.HitTestTextPosition(new TextCaretPosition(1)));
        var emoji = layout.GetCaretBounds(owner, 7, 3);
        Assert.IsTrue(first.X > 0 && emoji.X > first.X);
        Assert.AreEqual(1, layout.HitTestTextPosition(owner, 7, new Point(first.X, 5)));
        Assert.AreEqual(3, layout.HitTestTextPosition(owner, 7, new Point(emoji.X, 5)));
        var range = layout.GetTextRangeBounds(owner, 7, 1, 2);
        Assert.IsTrue(range.Count > 0 && range.All(rect => rect.Width > 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => layout.GetCaretBounds(owner, 7, 2));
        Assert.ThrowsExactly<ArgumentException>(() => layout.GetCaretBounds(new object(), 7, 1));
        Assert.ThrowsExactly<InvalidOperationException>(() => layout.GetCaretBounds(owner, 8, 1));
    }

    [TestMethod]
    public void ColorGlyphDetectionUsesTheFontOfTheVisibleRun()
    {
        var owner = new object();
        var style = new FontDescriptor(fontSize: 20);
        using var plain = NativeTextLayout.Create(new TextLayoutRequest("Mxui 中文 Abc", style), owner, 1);
        using var mixed = NativeTextLayout.Create(new TextLayoutRequest("Mxui 中文 Abc 😀 👩🏽‍💻", style), owner, 1);
        using var hidden = NativeTextLayout.Create(new TextLayoutRequest("Mxui\n😀", style,
            new Size(160, 24), maxLines: 1, lineHeight: 24), owner, 1);

        Assert.IsFalse(plain.HasColorGlyphs);
        Assert.IsTrue(mixed.HasColorGlyphs);
        Assert.IsFalse(hidden.HasColorGlyphs);
    }

    [TestMethod]
    public void LayoutPreservesUtf16RangesAndReportsOverflow()
    {
        const string value = "🙂 CoreText shapes Unicode text and wraps it across several lines.";
        using var layout = NativeTextLayout.Create(new TextLayoutRequest(value,
            new FontDescriptor(fontSize: 14), new Size(120, 42), TextLayoutWrapping.Wrap,
            TextLayoutAlignment.Center, TextLayoutTrimming.CharacterEllipsis,
            maxLines: 2, lineHeight: 21), new object(), 7);

        Assert.AreEqual(120d, layout.Metrics.Size.Width, 0.01);
        Assert.IsTrue(layout.Metrics.LineCount is > 0 and <= 2);
        Assert.IsTrue(layout.Metrics.HasOverflow);
        Assert.IsTrue(layout.Metrics.Lines[^1].IsTrimmed);
        Assert.IsTrue(layout.Metrics.Lines.All(line => line.TextStart + line.TextLength <= value.Length));
        Assert.IsFalse(layout.Metrics.Lines.Any(line => line.TextStart == 1),
            "A visible line must not start inside the emoji surrogate pair.");
    }

    [TestMethod]
    public void LayoutRejectsForeignStaleAndDisposedResourcesBeforeDrawing()
    {
        var owner = new object();
        var layout = NativeTextLayout.Create(new TextLayoutRequest("Reusable CoreText layout",
            constraint: new Size(160, 30)), owner, 7);

        Assert.ThrowsExactly<ArgumentException>(() =>
            layout.Draw(null!, new object(), 7, Point.Zero, Colors.White));
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            layout.Draw(null!, owner, 8, Point.Zero, Colors.White));

        layout.Dispose();
        layout.Dispose();
        Assert.IsTrue(layout.IsDisposed);
        Assert.ThrowsExactly<ObjectDisposedException>(() =>
            layout.Draw(null!, owner, 7, Point.Zero, Colors.White));
    }

    [TestMethod]
    public void EmptyAndCollapsedLayoutsOwnNoNativeLines()
    {
        using var empty = NativeTextLayout.Create(new TextLayoutRequest(string.Empty), new object(), 1);
        Assert.AreEqual(0, empty.Metrics.LineCount);
        Assert.AreEqual(Size.Zero, empty.Metrics.Size);
        Assert.IsFalse(empty.Metrics.HasOverflow);

        using var collapsed = NativeTextLayout.Create(new TextLayoutRequest("hidden",
            constraint: new Size(0, 20), trimming: TextLayoutTrimming.CharacterEllipsis), new object(), 1);
        Assert.AreEqual(0, collapsed.Metrics.LineCount);
        Assert.IsTrue(collapsed.Metrics.HasOverflow);
    }

    [TestMethod]
    public void ExplicitCrLfConsecutiveAndTrailingBreaksProduceEmptyParagraphLines()
    {
        const string value = "a\r\n\r\nb\n";
        using var layout = NativeTextLayout.Create(new TextLayoutRequest(value,
            new FontDescriptor(fontSize: 14), new Size(160, 100),
            TextLayoutWrapping.NoWrap, lineHeight: 20), new object(), 1);

        Assert.AreEqual(4, layout.Metrics.LineCount);
        CollectionAssert.AreEqual(new[] { 0, 3, 5, 7 },
            layout.Metrics.Lines.Select(line => line.TextStart).ToArray());
        CollectionAssert.AreEqual(new[] { 1, 0, 1, 0 },
            layout.Metrics.Lines.Select(line => line.TextLength).ToArray());
        CollectionAssert.AreEqual(new[] { 0d, 20d, 40d, 60d },
            layout.Metrics.Lines.Select(line => line.Top).ToArray());
        Assert.IsFalse(layout.Metrics.HasOverflow);
    }

    [TestMethod]
    public void TrimmingReportsOnlyTheVisibleOriginalRange()
    {
        using var hiddenParagraph = NativeTextLayout.Create(new TextLayoutRequest("short\nhidden paragraph",
            new FontDescriptor(fontSize: 14), new Size(160, 24), TextLayoutWrapping.NoWrap,
            trimming: TextLayoutTrimming.CharacterEllipsis, maxLines: 1, lineHeight: 20), new object(), 1);
        var first = hiddenParagraph.Metrics.Lines.Single();
        Assert.AreEqual(0, first.TextStart);
        Assert.AreEqual(5, first.TextLength, "The newline and hidden paragraph are not part of the visible line range.");
        Assert.IsTrue(first.IsTrimmed);

        const string value = "🙂🙂🙂🙂🙂🙂🙂🙂";
        using var clusters = NativeTextLayout.Create(new TextLayoutRequest(value,
            new FontDescriptor(fontSize: 18), new Size(48, 24), TextLayoutWrapping.NoWrap,
            trimming: TextLayoutTrimming.CharacterEllipsis, maxLines: 1, lineHeight: 22), new object(), 1);
        var visible = clusters.Metrics.Lines.Single();
        Assert.IsTrue(visible.TextLength < value.Length);
        Assert.AreEqual(0, visible.TextLength % 2, "Cluster trimming must not split a UTF-16 surrogate pair.");
    }

    [TestMethod]
    public void IntrinsicLabelWidthDoesNotTrimAfterLayoutRounding()
    {
        const string label = "Monthly";
        var font = new FontDescriptor(fontSize: 14);
        using var natural = NativeTextLayout.Create(new TextLayoutRequest(label, font), new object(), 1);
        var width = natural.Metrics.Size.Width;

        using var rounded = NativeTextLayout.Create(new TextLayoutRequest(label, font,
            new Size(Math.BitDecrement(width), 30), trimming: TextLayoutTrimming.CharacterEllipsis), new object(), 1);
        Assert.IsFalse(rounded.Metrics.HasOverflow);
        Assert.IsFalse(rounded.Metrics.Lines.Single().IsTrimmed);
        Assert.AreEqual(label.Length, rounded.Metrics.Lines.Single().TextLength);

        using var constrained = NativeTextLayout.Create(new TextLayoutRequest(label, font,
            new Size(width - 8, 30), trimming: TextLayoutTrimming.CharacterEllipsis), new object(), 1);
        Assert.IsTrue(constrained.Metrics.Lines.Single().IsTrimmed);
    }

    [TestMethod]
    public void WordTrimmingUsesNoMoreTextThanClusterTrimming()
    {
        const string value = "alpha beta gamma delta";
        var style = new FontDescriptor(fontSize: 16);
        using var characters = NativeTextLayout.Create(new TextLayoutRequest(value, style, new Size(92, 24),
            trimming: TextLayoutTrimming.CharacterEllipsis, maxLines: 1, lineHeight: 22), new object(), 1);
        using var words = NativeTextLayout.Create(new TextLayoutRequest(value, style, new Size(92, 24),
            trimming: TextLayoutTrimming.WordEllipsis, maxLines: 1, lineHeight: 22), new object(), 1);

        var wordLength = words.Metrics.Lines.Single().TextLength;
        var characterLength = characters.Metrics.Lines.Single().TextLength;
        Assert.IsTrue(wordLength <= characterLength,
            $"Word trimming kept '{value[..wordLength]}' while cluster trimming kept '{value[..characterLength]}'.");
        Assert.IsFalse(wordLength > 0 && char.IsWhiteSpace(value[wordLength - 1]));
        Assert.IsTrue(words.Metrics.Lines.Single().IsTrimmed);
    }

    [TestMethod]
    public void WidthOverflowTrimsTheAffectedParagraphInsteadOfTheLastParagraph()
    {
        const string value = "This first paragraph is deliberately much too wide.\nok";
        using var layout = NativeTextLayout.Create(new TextLayoutRequest(value,
            new FontDescriptor(fontSize: 14), new Size(90, 50), TextLayoutWrapping.NoWrap,
            trimming: TextLayoutTrimming.CharacterEllipsis, lineHeight: 22), new object(), 1);

        Assert.AreEqual(2, layout.Metrics.LineCount);
        Assert.IsTrue(layout.Metrics.Lines[0].IsTrimmed);
        Assert.IsFalse(layout.Metrics.Lines[1].IsTrimmed);
        Assert.AreEqual(value.LastIndexOf("ok", StringComparison.Ordinal), layout.Metrics.Lines[1].TextStart);
        Assert.AreEqual(2, layout.Metrics.Lines[1].TextLength);
    }

    [TestMethod]
    public void AutoDirectionIsResolvedIndependentlyForEveryParagraph()
    {
        const string value = "English paragraph\nمرحبا بالعالم\nSecond English paragraph";
        using var layout = NativeTextLayout.Create(new TextLayoutRequest(value,
            new FontDescriptor(fontSize: 16), new Size(240, 72), TextLayoutWrapping.NoWrap,
            TextLayoutAlignment.Start, lineHeight: 22), new object(), 1);

        CollectionAssert.AreEqual(new[] { false, true, false },
            layout.ResolvedRightToLeft.ToArray());
        Assert.AreEqual(0d, layout.Metrics.Lines[0].Left, 0.01);
        Assert.IsTrue(layout.Metrics.Lines[1].Left > 0,
            "RTL Start must align the paragraph to the right side of the layout box.");
        Assert.AreEqual(0d, layout.Metrics.Lines[2].Left, 0.01);
    }

    [TestMethod]
    public void RtlStartEndAndTrimmingKeepTheParagraphDirection()
    {
        const string value = "مرحبا بالعالم هذا نص طويل للاختبار";
        var style = new FontDescriptor(fontSize: 18);
        using var start = NativeTextLayout.Create(new TextLayoutRequest(value, style, new Size(105, 26),
            TextLayoutWrapping.NoWrap, TextLayoutAlignment.Start,
            TextLayoutTrimming.CharacterEllipsis, lineHeight: 24), new object(), 1);
        using var end = NativeTextLayout.Create(new TextLayoutRequest(value, style, new Size(105, 26),
            TextLayoutWrapping.NoWrap, TextLayoutAlignment.End,
            TextLayoutTrimming.CharacterEllipsis, lineHeight: 24), new object(), 1);

        Assert.IsTrue(start.Metrics.Lines.Single().IsTrimmed);
        Assert.IsTrue(start.ResolvedRightToLeft.Single());
        Assert.IsTrue(start.UsesDirectionalEllipsis.Single());
        Assert.IsTrue(start.Metrics.Lines.Single().Left > 0,
            "RTL Start must use the right edge after truncation.");
        Assert.AreEqual(0d, end.Metrics.Lines.Single().Left, 0.01,
            "RTL End must use the left edge after truncation.");
        Assert.IsTrue(end.UsesDirectionalEllipsis.Single(),
            "The neutral ellipsis must be pinned to the RTL visual end.");
    }

    [TestMethod]
    public void AutoDirectionRecognizesSupplementaryRtlScripts()
    {
        // Adlam ALIF (U+1E900) is represented by a surrogate pair.
        const string value = "𞤀𞤢𞤤𞤢";
        using var layout = NativeTextLayout.Create(new TextLayoutRequest(value,
            constraint: new Size(160, 24), alignment: TextLayoutAlignment.Start,
            lineHeight: 22), new object(), 1);

        Assert.IsTrue(layout.ResolvedRightToLeft.Single());
        Assert.IsTrue(layout.Metrics.Lines.Single().Left > 0);
    }

    [TestMethod]
    public void UntrimmedEllipsisLayoutSuppliesGeometryWhileTrimmedLayoutRejectsIt()
    {
        var owner = new object();
        var font = new FontDescriptor(fontSize: 16);
        using var untrimmed = NativeTextLayout.Create(new TextLayoutRequest("short.pdf", font,
            new Size(200, 30), trimming: TextLayoutTrimming.CharacterEllipsis), owner, 1);
        Assert.IsFalse(untrimmed.Metrics.Lines.Single().IsTrimmed);
        var ranges = untrimmed.GetTextRangeBounds(owner, 1, 0, "short.pdf".Length);
        Assert.AreEqual(1, ranges.Count);
        Assert.IsTrue(ranges[0].Width > 30);

        using var trimmed = NativeTextLayout.Create(new TextLayoutRequest("this-is-a-very-long-filename.pdf", font,
            new Size(60, 30), trimming: TextLayoutTrimming.CharacterEllipsis), owner, 1);
        Assert.IsTrue(trimmed.Metrics.Lines.Single().IsTrimmed);
        Assert.ThrowsExactly<NotSupportedException>(() => trimmed.GetCaretBounds(owner, 1, new TextCaretPosition(0)));
        Assert.ThrowsExactly<NotSupportedException>(() => trimmed.HitTestText(owner, 1, new Point(5, 5)));
        Assert.ThrowsExactly<NotSupportedException>(() => trimmed.GetTextRangeBounds(owner, 1, 0, 1));
    }

    [TestMethod]
    public void TrimmedLineWidthIncludesEllipsisForLtrAndRtl()
    {
        var owner = new object();
        var font = new FontDescriptor(fontSize: 16);
        using var ellipsis = NativeTextLayout.Create(new TextLayoutRequest("…", font), owner, 1);
        var ellipsisWidth = ellipsis.Metrics.Lines.Single().Width;
        Assert.IsTrue(ellipsisWidth > 4, $"Expected positive ellipsis width; got {ellipsisWidth}.");

        foreach (var (text, direction, width) in new[]
        {
            ("this-is-a-very-long-filename.pdf", TextLayoutDirection.LeftToRight, 110d),
            ("مرحبا بالعالم هذا نص طويل للاختبار", TextLayoutDirection.RightToLeft, 110d)
        })
        {
            using var trimmed = NativeTextLayout.Create(new TextLayoutRequest(text, font,
                new Size(width, 30), TextLayoutWrapping.NoWrap, TextLayoutAlignment.Start,
                TextLayoutTrimming.CharacterEllipsis, direction), owner, 1);
            var line = trimmed.Metrics.Lines.Single();
            Assert.IsTrue(line.IsTrimmed, $"Expected trimmed line for {direction}.");
            Assert.IsTrue(line.TextLength > 0 && line.TextLength < text.Length);

            var visiblePrefix = text.Substring(line.TextStart, line.TextLength);
            using var visibleOnly = NativeTextLayout.Create(new TextLayoutRequest(visiblePrefix, font,
                direction: direction), owner, 1);
            var visibleWidth = visibleOnly.Metrics.Lines.Single().Width;
            Assert.IsTrue(line.Width > visibleWidth + ellipsisWidth * 0.5,
                $"{direction} trimmed line width ({line.Width:F2}) must include ellipsis (~{ellipsisWidth:F2}) beyond visible text ({visibleWidth:F2}).");
            Assert.AreEqual(visibleWidth + ellipsisWidth, line.Width, 2.0,
                $"{direction} trimmed line width ({line.Width:F2}) should match visible ({visibleWidth:F2}) + ellipsis ({ellipsisWidth:F2}).");
            if (direction == TextLayoutDirection.RightToLeft)
                Assert.AreEqual(width - line.Width, line.Left, 0.05, "RTL Start trimmed line aligns right edge to constraint width.");
            else
                Assert.AreEqual(0d, line.Left, 0.05, "LTR Start trimmed line starts at x=0.");
        }

        // Verify shared TextDecorationGeometry excludes the ellipsis on real CoreText LTR & RTL trimmed layouts.
        var backend = new AppleDrawingSnapshotBackend();
        _ = backend.Capture(new RenderSurfaceInfo(new Size(240, 80), 240, 80, 1, 1, 1), context =>
        {
            var textContext = (ITextLayoutContext)context;
            foreach (var (text, direction, width) in new[]
            {
                ("this-is-a-very-long-filename.pdf", TextLayoutDirection.LeftToRight, 110d),
                ("مرحبا بالعالم هذا نص طويل للاختبار", TextLayoutDirection.RightToLeft, 110d)
            })
            {
                using var trimmed = textContext.CreateTextLayout(new TextLayoutRequest(text, font,
                    new Size(width, 30), TextLayoutWrapping.NoWrap, TextLayoutAlignment.Start,
                    TextLayoutTrimming.CharacterEllipsis, direction));
                var line = trimmed.Metrics.Lines.Single();
                var visiblePrefix = text.Substring(line.TextStart, line.TextLength);
                using var visibleOnly = textContext.CreateTextLayout(new TextLayoutRequest(visiblePrefix, font, direction: direction));
                var visibleWidth = visibleOnly.Metrics.Lines.Single().Width;

                var decorations = TextDecorationGeometry.GetBoundsWithBaseline(textContext, trimmed, 0, text.Length);
                Assert.AreEqual(1, decorations.Count);
                Assert.AreEqual(visibleWidth, decorations[0].Bounds.Width, 0.05,
                    $"{direction} CoreText decoration width must stop at visible characters and exclude ellipsis.");
                if (direction == TextLayoutDirection.RightToLeft)
                {
                    Assert.AreEqual(line.Left + line.Width, decorations[0].Bounds.Right, 0.05);
                    Assert.IsTrue(decorations[0].Bounds.Left > line.Left + ellipsisWidth * 0.5);
                }
                else
                {
                    Assert.AreEqual(line.Left, decorations[0].Bounds.Left, 0.05);
                    Assert.IsTrue(decorations[0].Bounds.Right < line.Left + line.Width - ellipsisWidth * 0.5);
                }
            }
        });
    }

    [TestMethod]
    public void SingleLineDrawingTextBoxTextAlignmentMatchesCoreTextPixelsCaretAndHitTest()
    {
        static (int MinX, int MaxX) InkSpan(byte[] rgba, int width, int height)
        {
            var minX = width;
            var maxX = -1;
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                    if (rgba[(y * width + x) * 4 + 3] > 20)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                    }
            Assert.IsTrue(minX <= maxX, "Expected rendered ink pixels.");
            return (minX, maxX);
        }

        static (int MinX, int MaxX) RedCaretSpan(byte[] rgba, int width, int height)
        {
            var minX = width;
            var maxX = -1;
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    var o = (y * width + x) * 4;
                    if (rgba[o + 3] > 200 && rgba[o] > 200 && rgba[o + 1] < 40 && rgba[o + 2] < 40)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                    }
                }
            Assert.IsTrue(minX <= maxX, "Expected rendered red caret pixels.");
            return (minX, maxX);
        }

        const int w = 240, h = 44;
        var backend = new AppleDrawingSnapshotBackend();
        var options = new DrawingSnapshotOptions(new Size(w, h), 1, 1);
        var template = new DrawingControlTemplate(static _ => new DrawingTextBoxPresenter(),
            static context => context.RegisterName("PART_TextPresenter", context.Root));
        using var scene = new DrawingScene(null);
        scene.SetDetachedTextBackend(backend);
        using var box = new DrawingTextBox
        {
            Width = w, Height = h, Padding = new Thickness(10, 4, 10, 4),
            Text = "Hi  ", Foreground = Brushes.Black, CaretBrush = Brushes.Red,
            SelectionBrush = Brushes.Blue, Template = template
        };
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, w, h));
        box.Arrange(new Rect(0, 0, w, h));

        var startPixels = scene.RenderToImage(backend, options).CopyRgba32Pixels();
        var startSha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(startPixels));
        var startSpan = InkSpan(startPixels, w, h);
        Console.WriteLine($"C450 default Start sha={startSha} span=[{startSpan.MinX}..{startSpan.MaxX}]");
        Assert.IsTrue(startSpan.MinX >= 10 && startSpan.MaxX < 80,
            $"Default Start text must sit near left edge, got [{startSpan.MinX}..{startSpan.MaxX}]");

        box.TextAlignment = TextLayoutAlignment.Center;
        var centerPixels = scene.RenderToImage(backend, options).CopyRgba32Pixels();
        var centerSpan = InkSpan(centerPixels, w, h);
        Assert.IsTrue(centerSpan.MinX > startSpan.MaxX && centerSpan.MaxX < w - 60,
            $"Center text must sit centered, got [{centerSpan.MinX}..{centerSpan.MaxX}]");

        box.TextAlignment = TextLayoutAlignment.End;
        box.OnGotFocus(EventArgs.Empty);
        box.Selection = new TextSelection(box.Text.Length, 0);
        var endPixels = scene.RenderToImage(backend, options).CopyRgba32Pixels();
        var endSpan = InkSpan(endPixels, w, h);
        Assert.IsTrue(endSpan.MinX > centerSpan.MaxX && endSpan.MaxX < w - 10,
            $"End text (with trailing spaces) must right-align inside [10,230), got [{endSpan.MinX}..{endSpan.MaxX}]");
        var caretSpan = RedCaretSpan(endPixels, w, h);
        Assert.IsTrue(caretSpan.MinX >= 10 && caretSpan.MaxX < 230 && caretSpan.MinX >= endSpan.MaxX,
            $"End caret must render visibly at right of text inside [10,230), got [{caretSpan.MinX}..{caretSpan.MaxX}]");

        // RTL: Start aligns right, End aligns left
        box.OnLostFocus(EventArgs.Empty);
        box.Direction = TextLayoutDirection.RightToLeft;
        box.Text = "مرحبا";
        box.TextAlignment = TextLayoutAlignment.Start;
        var rtlStartSpan = InkSpan(scene.RenderToImage(backend, options).CopyRgba32Pixels(), w, h);
        box.TextAlignment = TextLayoutAlignment.End;
        var rtlEndSpan = InkSpan(scene.RenderToImage(backend, options).CopyRgba32Pixels(), w, h);
        Assert.IsTrue(rtlStartSpan.MinX > rtlEndSpan.MaxX,
            $"RTL Start [{rtlStartSpan.MinX}..{rtlStartSpan.MaxX}] must lie to the right of RTL End [{rtlEndSpan.MinX}..{rtlEndSpan.MaxX}]");

        // Pointer hit-test follows End alignment via live detached CoreText provider (resolved on next input)
        box.Direction = TextLayoutDirection.LeftToRight;
        box.Text = "Hi  ";
        box.TextAlignment = TextLayoutAlignment.End;
        box.OnGotFocus(EventArgs.Empty);
        box.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = 12, Y = 22, Button = MouseButton.Left });
        box.OnTextInput(new TextInputEventArgs("!"));
        Assert.AreEqual("!Hi  ", box.Text);
        box.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = 229.5, Y = 22, Button = MouseButton.Left });
        box.OnTextInput(new TextInputEventArgs("?"));
        Assert.AreEqual("!Hi  ?", box.Text);
    }

    public void ShortSingleLineTextBoxRealCoreTextCentersSymmetricallyAndPreservesTallPixels()
    {
        static (int MinY, int MaxY, double MeanY, int Count) VerticalInk(byte[] rgba, int width, int height)
        {
            var minY = height;
            var maxY = -1;
            long sumY = 0;
            var count = 0;
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                    if (rgba[(y * width + x) * 4 + 3] > 20)
                    {
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                        sumY += y;
                        count++;
                    }
            Assert.IsTrue(count > 0 && minY <= maxY, "Expected rendered ink pixels.");
            return (minY, maxY, (double)sumY / count, count);
        }

        const int w = 140;
        var backend = new AppleDrawingSnapshotBackend();
        var template = new DrawingControlTemplate(static _ => new DrawingTextBoxPresenter(),
            static context => context.RegisterName("PART_TextPresenter", context.Root));
        using var scene = new DrawingScene(null);
        scene.SetDetachedTextBackend(backend);

        // 1. Baseline tall box (Height=32, Padding=(11,4), Border=1 -> ContentHeight=22 == LineHeight=22): record RGBA32 SHA-256
        using (var tall = new DrawingTextBox
        {
            Width = w, Height = 32,
            Padding = new Thickness(11, 4), BorderThickness = new Thickness(1),
            FontSize = 14, LineHeight = 22,
            Text = "13.5 Agjpy", Foreground = Brushes.Black, CaretBrush = Brushes.Red,
            Template = template
        })
        {
            scene.Children.Add(tall);
            scene.Arrange(new Rect(0, 0, w, 32));
            tall.Arrange(new Rect(0, 0, w, 32));
            var pixels = scene.RenderToImage(backend, new DrawingSnapshotOptions(new Size(w, 32), 1, 1)).CopyRgba32Pixels();
            var sha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pixels));
            var ink = VerticalInk(pixels, w, 32);
            Console.WriteLine($"C456 tall Height=32 sha={sha} y=[{ink.MinY}..{ink.MaxY}] meanY={ink.MeanY:F2}");
            scene.Children.Remove(tall);
        }

        // 2. Full matrix: Heights {32,28,26,24,22,20,18} x FontSize {12,14,16} x Text/Placeholder x Focused/Unfocused
        foreach (var h in new[] { 32, 28, 26, 24, 22, 20, 18 })
            foreach (var fontSize in new[] { 12d, 14d, 16d })
                foreach (var hasText in new[] { true, false })
                    foreach (var focused in new[] { false, true })
                    {
                        using var box = new DrawingTextBox
                        {
                            Width = w, Height = h,
                            Padding = new Thickness(11, 4), BorderThickness = new Thickness(1),
                            FontSize = fontSize, LineHeight = 22,
                            Text = hasText ? "13.5 Agjpy" : string.Empty,
                            Placeholder = "13.5 Agjpy",
                            Foreground = Brushes.Black, PlaceholderBrush = Brushes.Gray,
                            CaretBrush = Brushes.Red, SelectionBrush = Brushes.Blue,
                            Template = template
                        };
                        scene.Children.Add(box);
                        scene.Arrange(new Rect(0, 0, w, h));
                        box.Arrange(new Rect(0, 0, w, h));
                        if (focused) box.OnGotFocus(EventArgs.Empty);

                        var centerPixels = scene.RenderToImage(backend, new DrawingSnapshotOptions(new Size(w, h), 1, 1)).CopyRgba32Pixels();
                        var centerInk = VerticalInk(centerPixels, w, h);
                        if (focused)
                        {
                            // Verify red caret pixels stay inside vertical content clip [5, h-5)
                            var caretMinY = h;
                            var caretMaxY = -1;
                            for (var y = 0; y < h; y++)
                                for (var x = 0; x < w; x++)
                                {
                                    var o = (y * w + x) * 4;
                                    if (centerPixels[o + 3] > 200 && centerPixels[o] > 200 && centerPixels[o + 1] < 40 && centerPixels[o + 2] < 40)
                                    {
                                        if (y < caretMinY) caretMinY = y;
                                        if (y > caretMaxY) caretMaxY = y;
                                    }
                                }
                            var expectedClipTop = h < 32 ? 1 : 5;
                            var expectedClipBottom = h < 32 ? h - 1 : h - 5;
                            Assert.IsTrue(caretMinY <= caretMaxY, $"Expected rendered red caret for H={h} F={fontSize} Text={hasText}");
                            Assert.IsTrue(caretMinY >= expectedClipTop && caretMaxY < expectedClipBottom,
                                $"Rendered caret [{caretMinY}..{caretMaxY}] outside vertical clip [{expectedClipTop},{expectedClipBottom}) for H={h} F={fontSize}");
                        }

                        // For short boxes (contentHeight < 22), Top shifts ink DOWN (higher MeanY) and Bottom shifts ink UP (lower MeanY)
                        if (h <= 24 && (hasText || !focused))
                        {
                            box.VerticalContentAlignment = VerticalAlignment.Top;
                            var topInk = VerticalInk(scene.RenderToImage(backend, new DrawingSnapshotOptions(new Size(w, h), 1, 1)).CopyRgba32Pixels(), w, h);
                            box.VerticalContentAlignment = VerticalAlignment.Bottom;
                            var bottomInk = VerticalInk(scene.RenderToImage(backend, new DrawingSnapshotOptions(new Size(w, h), 1, 1)).CopyRgba32Pixels(), w, h);
                            Assert.IsTrue(centerInk.MeanY > bottomInk.MeanY + 0.3,
                                $"Center meanY ({centerInk.MeanY:F2}) should be lower than Bottom-aligned ({bottomInk.MeanY:F2}) for H={h} F={fontSize} Text={hasText} Focused={focused}");
                            Assert.IsTrue(topInk.MeanY > centerInk.MeanY + 0.3,
                                $"Top-aligned meanY ({topInk.MeanY:F2}) should be lower than Center ({centerInk.MeanY:F2}) for H={h} F={fontSize} Text={hasText} Focused={focused}");
                        }

                        scene.Children.Remove(box);
                    }

        // 3. Pointer hit-test at vertical midpoint on short box (Height=20) inserts accurately into text
        using (var hitBox = new DrawingTextBox
        {
            Width = w, Height = 20,
            Padding = new Thickness(11, 4), BorderThickness = new Thickness(1),
            FontSize = 14, LineHeight = 22,
            Text = "13.5", Foreground = Brushes.Black, CaretBrush = Brushes.Red,
            Template = template
        })
        {
            scene.Children.Add(hitBox);
            scene.Arrange(new Rect(0, 0, w, 20));
            hitBox.Arrange(new Rect(0, 0, w, 20));
            hitBox.OnGotFocus(EventArgs.Empty);
            _ = scene.RenderToImage(backend, new DrawingSnapshotOptions(new Size(w, 20), 1, 1));
            hitBox.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = 12, Y = 10, Button = MouseButton.Left });
            hitBox.OnTextInput(new TextInputEventArgs("!"));
            Assert.AreEqual("!13.5", hitBox.Text);
            hitBox.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = 120, Y = 10, Button = MouseButton.Left });
            hitBox.OnTextInput(new TextInputEventArgs("?"));
            Assert.AreEqual("!13.5?", hitBox.Text);
            scene.Children.Remove(hitBox);
        }

        // 4. Relaxed inner-border vertical clip: at Height=24 and Height=22, descenders of "gjpqy" render cleanly
        //    into the vertical padding band without touching border rows (0 and h-1); at Height=18 borders stay clean;
        //    and dirty-rect retained repaint clears descender ink completely with zero ghosting when text changes.
        foreach (var h in new[] { 24, 22, 18 })
        {
            using var box = new DrawingTextBox
            {
                Width = w, Height = h,
                Padding = new Thickness(11, 4), BorderThickness = new Thickness(1),
                FontSize = 14, LineHeight = 22,
                Text = "gjpqy", Foreground = Brushes.Black, CaretBrush = Brushes.Red,
                Template = template
            };
            scene.Children.Add(box);
            scene.Arrange(new Rect(0, 0, w, h));
            box.Arrange(new Rect(0, 0, w, h));
            var pixels = scene.RenderToImage(backend, new DrawingSnapshotOptions(new Size(w, h), 1, 1)).CopyRgba32Pixels();
            var ink = VerticalInk(pixels, w, h);
            Assert.IsTrue(ink.MinY >= 1 && ink.MaxY <= h - 2,
                $"Height={h} text ink [{ink.MinY}..{ink.MaxY}] must stay strictly inside border rows [1..{h - 2}].");
            if (h is 24 or 22)
            {
                // Descenders of gjpqy must extend past the old padding clip (h - 5) into [h - 5 .. h - 2]
                Assert.IsTrue(ink.MaxY >= h - 5,
                    $"Height={h} descenders of gjpqy should extend past old padding clip (y>={h - 5}), got maxY={ink.MaxY}");
            }
            // Verify presenter LocalInkBounds covers the rendered ink (prevents ghosting during partial repaint)
            var presenter = box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter");
            Assert.IsNotNull(presenter.LocalInkBounds);
            Assert.IsTrue(presenter.LocalInkBounds.Value.Y <= 1.001 && presenter.LocalInkBounds.Value.Bottom >= h - 1.001,
                $"Height={h} LocalInkBounds {presenter.LocalInkBounds} must cover [1..{h - 1}] to avoid partial-repaint ghosting.");
            scene.Children.Remove(box);
        }

        // 5. Real PART_ScrollViewer template with Margin=(11,4) on PART_TextPresenter (default ClipToBounds=false):
        //    Height=22 must render full gjpqy descenders inside inner border [1..21] without touching border rows.
        var svTemplate = new DrawingControlTemplate(_ =>
        {
            var border = new DrawingBorder { BorderThickness = new Thickness(1), Padding = Thickness.Zero };
            var viewer = new DrawingScrollViewer();
            var presenter = new DrawingTextBoxPresenter { Margin = new Thickness(11, 4) };
            viewer.Content = presenter;
            border.Child = viewer;
            return border;
        }, ctx =>
        {
            var border = (DrawingBorder)ctx.Root;
            var viewer = (DrawingScrollViewer)border.Child!;
            ctx.RegisterName("PART_ScrollViewer", viewer);
            ctx.RegisterName("PART_TextPresenter", viewer.Content!);
        });
        using (var hosted = new DrawingTextBox
        {
            Width = w, Height = 22,
            Padding = new Thickness(11, 4), BorderThickness = new Thickness(1),
            FontSize = 14, LineHeight = 22,
            Text = "gjpqy", Foreground = Brushes.Black,
            Template = svTemplate
        })
        {
            scene.Children.Add(hosted);
            scene.Arrange(new Rect(0, 0, w, 22));
            hosted.Arrange(new Rect(0, 0, w, 22));
            hosted.UpdateLayout();
            var svPixels = scene.RenderToImage(backend, new DrawingSnapshotOptions(new Size(w, 22), 1, 1)).CopyRgba32Pixels();
            var svInk = VerticalInk(svPixels, w, 22);
            Assert.IsTrue(svInk.MinY >= 1 && svInk.MaxY <= 20,
                $"PART_ScrollViewer Height=22 ink [{svInk.MinY}..{svInk.MaxY}] must stay strictly inside border rows [1..20].");
            Assert.IsTrue(svInk.MaxY >= 17,
                $"PART_ScrollViewer Height=22 gjpqy descenders must extend into relaxed padding band (y>=17), got maxY={svInk.MaxY}");
            scene.Children.Remove(hosted);
        }

        // 6. Real partial-repaint dirty-rect zero-ghosting check (both normal template and PART_ScrollViewer template):
        //    when text changes from "gjpqy" to "", scene PendingDamage is a true sub-rect covering the relaxed
        //    [1..21] inner-border band, and retained partial repaint leaves 0 ghost pixels.
        foreach (var (tplName, tpl) in new[] { ("normal", template), ("scroll-viewer", svTemplate) })
        {
            const int sceneH = 40;
            const int boxY = 8;
            using var ghostScene = new DrawingScene(null);
            using var ghostBox = new DrawingTextBox
            {
                Width = w, Height = 22,
                Padding = new Thickness(11, 4), BorderThickness = new Thickness(1),
                FontSize = 14, LineHeight = 22,
                Text = "gjpqy", Foreground = Brushes.Black,
                Template = tpl
            };
            ghostScene.SetDetachedTextBackend(backend);
            ghostScene.Children.Add(ghostBox);
            ghostScene.OnLoaded();
            ghostScene.Arrange(new Rect(0, 0, w, sceneH));
            ghostBox.Arrange(new Rect(0, boxY, w, 22));
            ghostBox.UpdateLayout();

#if !IOS
            var info = new RenderSurfaceInfo(new Size(w, sceneH), w, sceneH, 1, 1);
            using var pool = new AppleFrameBufferPool();
            var damage = new MacOSBitmapDamage();
            var owner = new object();
            var effects = new DrawingRasterEffectCache();
            byte[]? latestPixels = null;
            Rect? lastRepaintBounds = null;
            var surface = new RetainedMacSurface(info, damage, pool, owner, effects, (pixels, repaint) =>
            {
                latestPixels = pixels;
                lastRepaintBounds = repaint;
            });
            var renderer = ghostScene.CreateRenderer();
            renderer.Attach(surface);
            renderer.Resize(info);
            try
            {
                // Frame 1 paints initial text (and schedules PART_ScrollViewer extent sync); Frame 2 settles cleanly.
                renderer.Render(new RenderFrame(1, TimeSpan.Zero, TimeSpan.Zero));
                renderer.Render(new RenderFrame(2, TimeSpan.FromMilliseconds(16), TimeSpan.FromMilliseconds(16)));
                Assert.IsNotNull(latestPixels);
                var beforeInk = VerticalInk(latestPixels, w, sceneH);
                Assert.IsTrue(beforeInk.MinY >= boxY + 1 && beforeInk.MaxY <= boxY + 20,
                    $"{tplName}: initial ink [{beforeInk.MinY}..{beforeInk.MaxY}] must stay inside inner border [{boxY + 1}..{boxY + 20}].");
                Assert.IsTrue(beforeInk.MaxY >= boxY + 17,
                    $"{tplName}: expected descenders past padding before clear (y>={boxY + 17}), got maxY={beforeInk.MaxY}");

                // Presenter-only invalidation must still emit partial PendingDamage covering the full relaxed [boxY+1..boxY+21] band.
                var presenter = ghostBox.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter");
                presenter.InvalidateVisual();
                var presenterDamage = ghostScene.PendingDamage;
                Assert.IsNotNull(presenterDamage, $"{tplName}: expected partial PendingDamage on presenter invalidation.");
                Assert.IsTrue(presenterDamage.Value.Height < sceneH,
                    $"{tplName}: expected sub-scene partial damage, got {presenterDamage.Value}");
                Assert.IsTrue(presenterDamage.Value.Top <= beforeInk.MinY + 0.001 && presenterDamage.Value.Bottom >= beforeInk.MaxY + 1 - 0.001,
                    $"{tplName}: presenter PendingDamage [{presenterDamage.Value.Top:F2}..{presenterDamage.Value.Bottom:F2}] must cover prior descender ink [{beforeInk.MinY}..{beforeInk.MaxY + 1}].");

                // Now clear text and perform a real partial retained repaint strictly over PendingDamage.
                ghostBox.Text = string.Empty;
                var pending = ghostScene.PendingDamage;
                Assert.IsNotNull(pending, $"{tplName}: expected partial PendingDamage when clearing text.");
                Assert.IsTrue(pending.Value.Top <= beforeInk.MinY + 0.001 && pending.Value.Bottom >= beforeInk.MaxY + 1 - 0.001,
                    $"{tplName}: PendingDamage [{pending.Value.Top:F2}..{pending.Value.Bottom:F2}] must cover prior descender ink [{beforeInk.MinY}..{beforeInk.MaxY + 1}].");

                renderer.Render(new RenderFrame(3, TimeSpan.FromMilliseconds(32), TimeSpan.FromMilliseconds(16), pending));
                Assert.IsNotNull(lastRepaintBounds, $"{tplName}: expected retained partial repaint rather than full repaint.");
                Assert.IsTrue(lastRepaintBounds.Value.Height < sceneH,
                    $"{tplName}: expected sub-scene RepaintBounds, got {lastRepaintBounds.Value}");
                Assert.IsNotNull(latestPixels);
                var leftover = 0;
                for (var i = 3; i < latestPixels.Length; i += 4)
                    if (latestPixels[i] > 0) leftover++;
                Assert.AreEqual(0, leftover, $"{tplName}: retained partial repaint after clearing short TextBox left {leftover} ghost pixels.");
            }
            finally { renderer.Detach(); }
#else
            var presenter = ghostBox.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter");
            Assert.IsNotNull(presenter.LocalInkBounds, $"{tplName}: expected presenter LocalInkBounds.");
            double offsetY = 0;
            for (IDrawingElement? node = presenter; node is not null && !ReferenceEquals(node, ghostBox); node = node.VisualParent)
                offsetY += node.LayoutRect.Y;
            var boxTop = offsetY + presenter.LocalInkBounds.Value.Y;
            var boxBottom = offsetY + presenter.LocalInkBounds.Value.Bottom;
            Assert.IsTrue(boxTop <= 1 + 0.001 && boxBottom >= 21 - 0.001,
                $"{tplName}: presenter ink bounds in TextBox coordinates [{boxTop:F2}..{boxBottom:F2}] must cover [1..21].");
#endif
            ghostScene.Children.Remove(ghostBox);
        }
    }

#if !IOS
    private sealed class RetainedMacSurface(
        RenderSurfaceInfo info,
        MacOSBitmapDamage damage,
        AppleFrameBufferPool pool,
        object owner,
        DrawingRasterEffectCache effects,
        Action<byte[], Rect?> onPublish) : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info => info;
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature
            => this as T ?? damage as T;
        public IDrawingSession BeginDraw()
        {
            var (previous, requested, _) = damage.Acquire(info);
            MacOSDrawingSession session = null!;
            session = new MacOSDrawingSession(info, owner, image =>
            {
                damage.Presented(info, image, session.FramePixels);
                var rgba = new byte[info.PixelWidth * info.PixelHeight * 4];
                using var space = CoreGraphics.CGColorSpace.CreateSrgb();
                using var ctx = new CoreGraphics.CGBitmapContext(rgba, info.PixelWidth, info.PixelHeight, 8, info.PixelWidth * 4, space, CoreGraphics.CGImageAlphaInfo.PremultipliedLast);
                ctx.DrawImage(new CoreGraphics.CGRect(0, 0, info.PixelWidth, info.PixelHeight), image);
                onPublish(rgba, session.RepaintBounds);
            }, () => { }, effects, frameBuffers: pool, previousPixels: previous, damage: requested);
            return session;
        }
    }
#endif
}
