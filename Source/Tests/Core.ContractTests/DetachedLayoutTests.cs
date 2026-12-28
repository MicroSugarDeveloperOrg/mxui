using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DetachedLayoutTests
{
    [TestMethod]
    public void RichGeometryTracksUtf16PositionsWithoutDrawing()
    {
        var backend = (DrawingSnapshotBackend)TestSnapshots.Create();
        Assert.IsTrue(backend.TryGetTextLayoutProvider(2, out var provider));
        var rich = RichTextDocument.FromText("A😀 אב", new TextRunStyle(Color: Media.Colors.Red));
        using var layout = provider!.CreateTextLayout(new TextLayoutRequest(rich.Text, richText: rich));
        Assert.IsTrue(layout.TryGetGeometry(out var query));
        Assert.IsTrue(query!.HitTestTextRange(2, 1).Count > 0);
        Assert.AreEqual(query.HitTestTextPosition(new(1)), query.HitTestTextPosition(new(2)));
    }

    [TestMethod]
    public void ReflowUsesAbsoluteOffsetsAndKeepsRichRuns()
    {
        var backend = (DrawingSnapshotBackend)TestSnapshots.Create();
        Assert.IsTrue(backend.TryGetTextLayoutProvider(1, out var provider));
        var rich = new RichTextDocument(new RichTextRun[] {
            new("abcdefghijklmno"), new("pqrstuvwxyz", new TextRunStyle(Color: Media.Colors.Red)),
            new("😀e\u0301\r\nx")
        });
        using var f = provider!.CreateTextFormatter(new TextLayoutRequest(rich.Text, richText: rich));
        using var first = f.FormatLine(0, 42)!;
        Assert.IsTrue(first.Length > 0 && first.Length < 15);
        using var next = f.FormatLine(first.Length, 500, first)!;
        Assert.AreEqual(first.Length, next.Start);
        Assert.AreEqual(32, next.Start + next.Length);
        Assert.AreEqual(2, next.NewlineLength);
        Assert.IsTrue(next.HitTestTextRange(26, 2).Count > 0);
        Assert.AreEqual(next.Start, next.HitTestPoint(new(0, 2)).Position.TextPosition);
        using var last = f.FormatLine(32, 30, next)!;
        Assert.AreEqual(1, last.Length);
        foreach (var index in new[] { 27, 29, 31 })
            Assert.ThrowsExactly<ArgumentException>(() => f.FormatLine(index, 12));
        backend.Capture(new RenderSurfaceInfo(new Size(500, 64), 500, 64, 1, 1, 1),
            context => next.Draw((ITextLayoutContext)context, new Point(0, 0)));
    }

    [TestMethod]
    public void LongParagraphLineBenchmark()
    {
        var backend = (DrawingSnapshotBackend)TestSnapshots.Create();
        Assert.IsTrue(backend.TryGetTextLayoutProvider(1, out var provider));
        var text = string.Join("\n", Enumerable.Repeat(new string('a', 49), 200)) + "b";
        var request = new TextLayoutRequest(text, constraint: new Size(700, double.PositiveInfinity),
            wrapping: TextLayoutWrapping.Wrap);
        var info = new RenderSurfaceInfo(new Size(700, 4500), 700, 4500, 1, 1, 1);
        for (var pass = 0; pass < 4; pass++)
        foreach (var byLine in new[] { false, true })
        {
            backend.Capture(info, context =>
            {
                var ctx = (ITextLayoutContext)context;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var bytes = GC.GetAllocatedBytesForCurrentThread();
                if (!byLine)
                {
                    using var layout = ctx.CreateTextLayout(request);
                    Assert.AreEqual(200, layout.Metrics.Lines.Count);
                    ctx.DrawTextLayout(layout, Point.Zero, Media.Colors.Black);
                }
                else
                {
                    using var formatter = provider!.CreateTextFormatter(request);
                    var line = formatter.FormatLine(0, 700);
                    double y = 0;
                    int count = 0;
                    while (line != null)
                    {
                        using var current = line;
                        line.Draw(ctx, new Point(0, y));
                        y += line.Height;
                        count++;
                        line = formatter.FormatLine(line.Start + line.Length, 700, line);
                    }
                    Assert.AreEqual(200, count);
                }
                var allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
                Console.WriteLine($"pass={pass} lines={byLine} ms={watch.Elapsed.TotalMilliseconds:F3} bytes={allocated}");
            });
        }
    }
}
