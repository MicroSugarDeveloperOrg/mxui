using System.Drawing;
using System.Drawing.Text;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.WinForms.Rendering;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass]
public sealed class WinFormsTextWrappingTests
{
    [TestMethod]
    public void WrappedLinesDoNotOverflowConstraintWidthOrClipRightmostGlyphs()
    {
        var samples = new[]
        {
            "Springs inherit live velocity so reversing mid-flight never snaps.",
            "Collapsed answers become inert while staying mounted for smooth reversals.",
            "Opening another row smoothly closes the active row at the same time.",
            "Production traffic is routed across us-east, eu-west and ap-southeast with zero failed checks."
        };

        var families = new (string Label, FontDescriptor Style)[]
        {
            ("Default", new FontDescriptor(fontSize: 14)),
            ("SegoeUI", new FontDescriptor("Segoe UI", 14)),
            ("Arial", new FontDescriptor("Arial", 14)),
            ("Calibri", new FontDescriptor("Calibri", 14)),
            ("Verdana", new FontDescriptor("Verdana", 14)),
            ("TimesNewRoman", new FontDescriptor("Times New Roman", 14)),
            ("Consolas", new FontDescriptor("Consolas", 14))
        };

        using var bitmap = new Bitmap(520, 200);
        using var graphics = Graphics.FromImage(bitmap);
        using var session = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(520, 200), 520, 200, 1, 1), () => { });
        var context = (ITextLayoutContext)session.Context;

        using var probe = new Bitmap(520, 200);
        using var probeG = Graphics.FromImage(probe);
        probeG.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var format = (StringFormat)StringFormat.GenericTypographic.Clone();
        format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoClip | StringFormatFlags.NoWrap;

        var failures = new List<string>();
        foreach (var (label, style) in families)
        {
            using var font = MicroSugar.Mxui.WinForms.WinFormsFonts.Create(style);
            foreach (var text in samples)
            {
                for (var maxWidth = 240d; maxWidth <= 380d; maxWidth += 4d)
                {
                    var request = new TextLayoutRequest(
                        text,
                        style,
                        new Size(maxWidth, double.PositiveInfinity),
                        wrapping: TextLayoutWrapping.Wrap,
                        lineHeight: 19.6);

                    using var layout = context.CreateTextLayout(request);
                    Assert.IsTrue(layout.Metrics.Lines.Count >= 1);

                    foreach (var line in layout.Metrics.Lines)
                    {
                        var rawText = text.Substring(line.TextStart, line.TextLength);
                        var lineText = rawText.TrimEnd();
                        if (!lineText.Contains(' '))
                            continue;

                        var visibleWidth = probeG.MeasureString(lineText, font, PointF.Empty, format).Width;
                        if (visibleWidth > maxWidth + 0.05)
                            failures.Add($"[{label}] MEASURE OVERFLOW w={maxWidth}: '{lineText}' visibleW={visibleWidth:F2}");

                        probeG.Clear(System.Drawing.Color.Black);
                        probeG.DrawString(lineText, font, Brushes.White, new RectangleF(0, 0, 500, 40), format);
                        var maxInkX = FindRightmostLitPixel(probe, 500, 40);
                        // Allow at most 1px anti-aliased serif overhang at exact boundary; never clip glyphs.
                        if (maxInkX > (int)Math.Ceiling(maxWidth))
                            failures.Add($"[{label}] INK OVERFLOW w={maxWidth}: '{lineText}' inkX={maxInkX} visibleW={visibleWidth:F2}");
                    }
                }
            }
        }
        Assert.AreEqual(0, failures.Count, string.Join("\n", failures.Take(15)));
    }

    [TestMethod]
    public void WrappingAtMeasuredNaturalWidthKeepsSingleLineAndBreaksLongWordsCleanly()
    {
        using var bitmap = new Bitmap(520, 200);
        using var graphics = Graphics.FromImage(bitmap);
        using var session = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(520, 200), 520, 200, 1, 1), () => { });
        var context = (ITextLayoutContext)session.Context;

        var style = new FontDescriptor("Segoe UI", 14);
        const string sample = "Springs inherit live velocity";
        using var natural = context.CreateTextLayout(new TextLayoutRequest(sample, style, wrapping: TextLayoutWrapping.NoWrap));
        using var exact = context.CreateTextLayout(new TextLayoutRequest(sample, style, new Size(natural.Metrics.Size.Width, double.PositiveInfinity), wrapping: TextLayoutWrapping.Wrap));
        Assert.AreEqual(1, exact.Metrics.Lines.Count, "Wrapping at exact natural width must stay on one line.");

        const string longWord = "Supercalifragilisticexpialidocious";
        using var broken = context.CreateTextLayout(new TextLayoutRequest(longWord, style, new Size(80, double.PositiveInfinity), wrapping: TextLayoutWrapping.Wrap));
        Assert.IsTrue(broken.Metrics.Lines.Count >= 3, "Long indivisible word must break across multiple lines.");
        var reconstructed = string.Concat(broken.Metrics.Lines.Select(l => longWord.Substring(l.TextStart, l.TextLength)));
        Assert.AreEqual(longWord, reconstructed, "Wrapped lines must preserve every character in order.");
    }

    private static int FindRightmostLitPixel(Bitmap bmp, int width, int height)
    {
        var maxX = -1;
        for (var y = 0; y < height; y++)
        {
            for (var x = width - 1; x > maxX; x--)
            {
                if (bmp.GetPixel(x, y).R > 16)
                {
                    maxX = x;
                    break;
                }
            }
        }
        return maxX;
    }
}
