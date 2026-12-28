#if MACOS
using AppKit;
using CoreGraphics;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.macOS.Rendering.Tests;

// Run in the native render host. The portable net10.0 contract runner cannot load AppKit.
internal static class MacTextMeasurementTests
{
    private const string Paragraph = "A long paragraph wraps across several lines. All words should be visible. Final word END.";

    public static void TextHeightMatchesNativeCell()
    {
        var measurer = new TextMeasurer();
        using var label = new NSTextField
        {
            Editable = false, Bordered = false, Bezeled = false, DrawsBackground = false, Selectable = false,
            Font = NSFont.SystemFontOfSize(NSFont.SystemFontSize)!,
            LineBreakMode = NSLineBreakMode.ByWordWrapping
        };

        // Use an independently configured display cell, not the helper under test.
        void Check(string text, int width, FontDescriptor? style = null, int? lines = null,
            TextLayoutTrimming trimming = TextLayoutTrimming.None)
        {
            label.StringValue = text;
            label.MaximumNumberOfLines = lines ?? 0;
            label.LineBreakMode = trimming == TextLayoutTrimming.None
                ? NSLineBreakMode.ByWordWrapping : NSLineBreakMode.TruncatingTail;
            var request = new TextLayoutRequest(text, style, new Size(width, double.PositiveInfinity),
                TextLayoutWrapping.Wrap, maxLines: lines, trimming: trimming);
            var bounds = new CGRect(0, 0, width, 10000);
            var expected = label.Cell!.CellSizeForBounds(bounds);
            Assert.AreEqual(Math.Ceiling((double)expected.Height), measurer.Measure(request).Height,
                $"Width={width}, lines={lines}, trimming={trimming}, font={label.Font.FontName}");
        }

        for (int width = 60; width <= 400; width++)
            Check(Paragraph, width);

        Check("", 130);
        Check("First\nSecond\nThird", 130);
        Check(Paragraph, 130, lines: 2);
        Check(Paragraph, 130, lines: 1, trimming: TextLayoutTrimming.CharacterEllipsis);
        Check(Paragraph, 130, lines: 2, trimming: TextLayoutTrimming.WordEllipsis);

        label.LineBreakMode = NSLineBreakMode.Clipping;
        label.MaximumNumberOfLines = 0;
        foreach (var text in new[] { "END.", "Hello WWW", "First\nSecond", "" })
        {
            label.StringValue = text;
            var natural = label.Cell!.CellSize;
            var actual = measurer.Measure(new TextLayoutRequest(text));
            Assert.AreEqual(text.Length == 0 ? 0 : Math.Ceiling((double)natural.Width), actual.Width, text);
            Assert.AreEqual(Math.Ceiling((double)natural.Height), actual.Height, text);
        }

        label.Font = NSFont.BoldSystemFontOfSize(16)!;
        Check(Paragraph, 130, new FontDescriptor(fontSize: 16, weight: FontWeight.Bold));
        label.Font = NSFont.FromFontName("Menlo", 15)!;
        Check(Paragraph, 130, new FontDescriptor("Menlo", 15));
        var family = FontFamily.Installed("Mxui-Missing-Font-C212")
            .WithFallback(new FontFamilySource(FontFamilySourceKind.Installed, "Menlo"));
        Check("Fallback 字体 " + Paragraph, 130, FontDescriptor.ForFamily(family, 15));
    }
}
#endif
