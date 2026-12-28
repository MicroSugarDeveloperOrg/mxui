using System.Diagnostics;
using System.Drawing;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.WinForms.Rendering;
using Ink = MicroSugar.Mxui.Media.Colors;
using Point = MicroSugar.Mxui.Point;
using Size = MicroSugar.Mxui.Size;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass, DoNotParallelize]
public partial class SoftwareTextReuseTests
{
    [TestMethod, DataRow(SecondEngine.On)]
    public void TextStrokeReusesShapingWithoutContaminatingSubsequentFill(bool skia)
    {
        using var bitmap = new Bitmap(800, 480); using var graphics = Graphics.FromImage(bitmap);
        using IDrawingSession session = skia ? SecondEngine.CreateSession(800, 480, 2, 2) :
            new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(400, 240), 800, 480, 2, 2, 1), () => { });
        var context = session.Context; var text = (ITextStrokeDrawingContext)context;
        using var layout = text.CreateTextLayout(new TextLayoutRequest("Shaped 中文 שלום", new FontDescriptor(fontSize: 24), new Size(300, 60)));
        void Clear() { if (skia) context.FillRectangle(new Rect(0, 0, 400, 240), Ink.White); else graphics.Clear(System.Drawing.Color.White); }
        Clear(); text.DrawTextLayout(layout, new Point(12, 15), Ink.Blue); var filled = Pixels(session, bitmap, graphics);
        Clear(); text.StrokeTextLayout(layout, new Point(12, 15), Ink.Red, new DrawingStrokeStyle(3)); var outlined = Pixels(session, bitmap, graphics);
        Assert.IsFalse(filled.SequenceEqual(outlined));
        Assert.IsTrue(Enumerable.Range(0, outlined.Length / 4).Any(i => outlined[i * 4 + (skia ? 0 : 2)] > 180 && outlined[i * 4 + 1] < 100), "Native glyph stroke must produce red ink.");
        Clear(); text.DrawTextLayout(layout, new Point(12, 15), Ink.Blue);
        CollectionAssert.AreEqual(filled, Pixels(session, bitmap, graphics));
    }

    [TestMethod, DataRow(SecondEngine.On)]
    public void LayoutFormattingIsIndependentOfOtherDirections(bool skia)
    {
        using var bitmap = new Bitmap(800, 480); using var graphics = Graphics.FromImage(bitmap);
        using IDrawingSession session = skia ? SecondEngine.CreateSession(800, 480, 2, 2) :
            new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(400, 240), 800, 480, 2, 2, 1), () => { });
        var context = session.Context; var text = (ITextLayoutContext)context;
        using var first = text.CreateTextLayout(new TextLayoutRequest("Unchanged abc 中文 123",
            new FontDescriptor(fontSize: 18), new Size(300, 50), direction: TextLayoutDirection.LeftToRight));
        byte[] PaintFirst()
        {
            if (skia) context.FillRectangle(new Rect(0, 0, 400, 240), Ink.White);
            else graphics.Clear(System.Drawing.Color.White);
            text.DrawTextLayout(first, new Point(12, 10), Ink.Blue);
            return Pixels(session, bitmap, graphics);
        }
        var expected = PaintFirst();
        using var other = text.CreateTextLayout(new TextLayoutRequest("שלום مرحبا 123",
            new FontDescriptor(fontSize: 22), new Size(280, 80), direction: TextLayoutDirection.RightToLeft));
        text.DrawTextLayout(other, new Point(12, 90), Ink.Black);
        CollectionAssert.AreEqual(expected, PaintFirst(), "Another layout must not mutate retained formatting or paint.");
    }

    [TestMethod, DataRow(SecondEngine.On), TestCategory("Performance")]
    public void StableTextAtNormalHighDpiViewport(bool skia)
    {
        using var bitmap = new Bitmap(2200, 2800);
        using var graphics = Graphics.FromImage(bitmap);
        using IDrawingSession session = skia ? SecondEngine.CreateSession(2200, 2800, 2, 2) :
            new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(1100, 1400), 2200, 2800, 2, 2, 1), () => { });
        var text = (ITextLayoutContext)session.Context;
        using var layout = text.CreateTextLayout(new TextLayoutRequest("Reusable 中文 abc שלום 123",
            new FontDescriptor(fontSize: 16), new Size(350, 40)));
        for (var i = 0; i < 50; i++) text.DrawTextLayout(layout, new Point(20, 20), Ink.Blue);
        var started = Stopwatch.GetTimestamp(); var bytes = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 2000; i++) text.DrawTextLayout(layout, new Point(20, 20), i % 2 == 0 ? Ink.Blue : Ink.Black);
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        TestContext.WriteLine($"{(skia ? "Skia CPU" : "GDI+")} stable text, 2x, 1100x1400 DIP: {Stopwatch.GetElapsedTime(started).TotalMilliseconds / 2000:F4}ms/draw; {bytes / 2000d:F1} managed B/draw. Primitive CPU cost, not presentation latency.");
    }

    [TestMethod, DataRow(SecondEngine.On)]
    public void ReusedTextPreservesColorDirectionTransformAndClipping(bool skia)
    {
        using var bitmap = new Bitmap(800, 480);
        using var graphics = Graphics.FromImage(bitmap);
        using IDrawingSession session = skia ? SecondEngine.CreateSession(800, 480, 2, 2) :
            new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(400, 240), 800, 480, 2, 2, 1), () => { });
        var context = session.Context; var text = (ITextLayoutContext)context;
        var request = new TextLayoutRequest("abc 中文 e\u0301 fi 😀\nשלום مرحبا 123",
            new FontDescriptor(fontSize: 18), new Size(200, 120), TextLayoutWrapping.Wrap, maxLines: 3);
        using var reused = text.CreateTextLayout(request);
        foreach (var color in new[] { Ink.Blue, Ink.Black, MicroSugar.Mxui.Media.Color.FromArgb(120, 230, 40, 80), Ink.Transparent, Ink.Blue })
        {
            foreach (var transform in new[] { DrawingTransform.Identity, new DrawingTransform(1.1, .1, .05, .9, 3.25, 6.5) })
            {
                byte[] Paint(bool fresh)
                {
                    // Clear the GDI target directly: antialiased rectangle edges on
                    // a transparent bitmap would accumulate alpha across comparisons.
                    if (skia) context.FillRectangle(new Rect(0, 0, 400, 240), Ink.White);
                    else graphics.Clear(System.Drawing.Color.White);
                    using var reference = fresh ? text.CreateTextLayout(request) : null;
                    using (context.Save())
                    {
                        context.ConcatTransform(transform); context.ClipRectangle(new Rect(8, 4, 240, 170));
                        using (((IOpacityLayerDrawingContext)context).PushOpacity(.7))
                            text.DrawTextLayout(reference ?? reused, new Point(12.25, 9.5), color);
                    }
                    return Pixels(session, bitmap, graphics);
                }
                CollectionAssert.AreEqual(Paint(false), Paint(true), "Reusable native state must not preserve stale color, direction or clipping.");
            }
        }
    }
}
