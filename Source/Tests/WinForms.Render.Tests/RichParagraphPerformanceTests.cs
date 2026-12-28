using MicroSugar.Mxui.WinForms.Render.Tests;
using System.Diagnostics;
using System.Drawing;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.WinForms.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class RichParagraphPerformanceTests
{
    [PerformanceBudget, TestMethod]
    public void FittingRichParagraphAvoidsRepeatedCandidateShaping()
    {
        using var bitmap = new Bitmap(1280, 820);
        using var graphics = Graphics.FromImage(bitmap);
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(1280, 820), 1280, 820, 1, 1, 1), () => { });
        var context = (IMultilineTextGeometryContext)session.Context;
        var font = new FontDescriptor("Arial", 14);
        var doc = new RichTextDocument(new[] {
            new RichTextRun("Markdown paragraph with "),
            new RichTextRun("bold emphasis", new(new FontDescriptor("Arial", 14, FontWeight.Bold))),
            new RichTextRun(" and several more words to exercise line break candidates.") });
        var request = new TextLayoutRequest(doc.Text, font, new Size(1180, double.PositiveInfinity),
            TextLayoutWrapping.Wrap, richText: doc);
        using (var warmup = context.CreateTextLayout(request)) { }
        var calls = 0;
        using var subscription = RenderPerformanceDiagnostics.Subscribe(sample =>
        { if (sample.Stage == "Text.Layout.RichRun") calls++; });
        var times = new List<double>();
        for (var i = 0; i < 200; i++)
        {
            var clock = Stopwatch.StartNew();
            using var layout = context.CreateTextLayout(request);
            clock.Stop(); times.Add(clock.Elapsed.TotalMilliseconds);
            Assert.AreEqual(1, layout.Metrics.LineCount);
            Assert.AreEqual(doc.Text.Length, layout.Metrics.Lines[0].TextLength);
            context.DrawTextLayout(layout, Point.Zero, Colors.Black);
        }
        times.Sort();
        Console.WriteLine($"GDI rich paragraph: runs/layout={calls / 200d:F1}; p95={times[189]:F3}ms; max={times[^1]:F3}ms; total={times.Sum():F1}ms, viewport=1280x820.");
        Assert.IsTrue(calls <= 200 * 8, "A fitting paragraph must not re-shape every successive word boundary.");
        Assert.IsTrue(times[189] < 16, "One short paragraph should fit within a 16ms frame budget.");
    }
}
