using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

internal static class FormattedLinePixels
{
    internal static void Verify(IDrawingSnapshotFeature backend, ITextLayoutProvider provider)
    {
        const int width = 280, height = 640;
        var info = new RenderSurfaceInfo(new Size(width, height), width, height, 1, 1, 1);
        var breaks = new DictionaryTextLineBreakProvider(new[] {
            ("en", "internationalization", (IReadOnlyList<int>)new[] { 5, 8, 11, 13, 16 }) });
        int total = 0;
        foreach (var kind in new[] { "bidi", "justify", "hyphen" })
        foreach (var variable in new[] { false, true })
        {
            var text = kind switch {
                "bidi" => "English שלום עולם 123 ABC שלום world 456 שלום אבג 789 hello עולם English",
                "justify" => "one two three four five six seven eight nine ten eleven twelve thirteen fourteen",
                _ => "internationalization internationalization internationalization"
            };
            var options = kind switch {
                "justify" => new TextParagraphOptions(Justify: true),
                "hyphen" => new TextParagraphOptions(BreakProvider: breaks),
                _ => null
            };
            TextLayoutRequest Request(string value, double w) => new(value, new FontDescriptor(fontSize: 18),
                new Size(w, double.PositiveInfinity), TextLayoutWrapping.Wrap, lineHeight: 36,
                language: "en", paragraphOptions: options);
            int Width(int n) => variable && n % 2 != 0 ? 218 : 144;
            var lines = new List<TextLineMetrics>();
            // For a changed width the reference is the first row of a complete layout
            // of the remaining paragraph. Its break drives both paths independently.
            var expected = backend.Capture(info, context =>
            {
                var ctx = (ITextLayoutContext)context;
                int start = 0;
                double y = 0;
                do
                {
                    using var layout = ctx.CreateTextLayout(Request(text.Substring(start), Width(lines.Count)));
                    if (!variable)
                    {
                        lines.AddRange(layout.Metrics.Lines);
                        ctx.DrawTextLayout(layout, Point.Zero, Colors.Black);
                        break;
                    }
                    var row = layout.Metrics.Lines[0];
                    using var state = context.Save();
                    context.ClipRectangle(new Rect(0, y, width, row.Height));
                    ctx.DrawTextLayout(layout, new Point(0, y), Colors.Black);
                    lines.Add(new TextLineMetrics(start, row.TextLength, row.Left, y, row.Width, row.Height,
                        y + row.Baseline, false));
                    var step = layout.Metrics.Lines.Count > 1 ? layout.Metrics.Lines[1].TextStart : text.Length - start;
                    Assert.IsTrue(step > 0);
                    start += step;
                    y += row.Height;
                } while (start < text.Length);
            }).CopyRgba32Pixels();
            Assert.IsTrue(lines.Count > 1 && lines.Last().Top + lines.Last().Height <= height);
            var actual = backend.Capture(info, context =>
            {
                using var formatter = provider.CreateTextFormatter(Request(text, Width(0)));
                IFormattedTextLine? previous = null;
                try
                {
                    for (int i = 0; i < lines.Count; i++)
                    {
                        var row = lines[i];
                        var line = formatter.FormatLine(row.TextStart, Width(i), previous)!;
                        previous?.Dispose();
                        previous = line;
                        Assert.AreEqual(row.TextStart, line.Start);
                        Assert.AreEqual((i + 1 < lines.Count ? lines[i+1].TextStart : text.Length) - row.TextStart, line.Length);
                        line.Draw((ITextLayoutContext)context, new Point(row.Left, row.Top));
                    }
                }
                finally { previous?.Dispose(); }
            }).CopyRgba32Pixels();
            int diff = 0, ink = 0;
            for (int i = 0; i < expected.Length; i += 4)
            {
                if (expected[i+3] != 0) ink++;
                if (!expected.AsSpan(i, 4).SequenceEqual(actual.AsSpan(i, 4))) diff++;
            }
            Console.WriteLine($"shaping {kind} variable={variable} rows={lines.Count} ink={ink} diff={diff}");
            Assert.IsTrue(ink > 0);
            total += diff;
        }
        Assert.AreEqual(0, total);
    }
}
