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
}
