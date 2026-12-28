using System.Drawing;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.WinForms.Rendering;
using Ink = MicroSugar.Mxui.Media.Color;
using Size = MicroSugar.Mxui.Size;
using Point = MicroSugar.Mxui.Point;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass]
public class WinFormsTextVerticalAlignmentTests
{
    [TestMethod]
    public void CenteredGlyphsStayInPlaceWhenLineHeightChangesAtDifferentDpi()
    {
        foreach (var family in new[] { "SimSun", "Segoe UI", "Consolas" })
        foreach (var size in new[] { 14d, 20d })
        foreach (var text in new[] { "新增", "下一步 →", "Ag中文gy" })
        foreach (var scale in new[] { 1d, 1.25, 1.5, 2 })
        {
            using var bitmap = new Bitmap((int)(260 * scale), (int)(100 * scale));
            using var graphics = Graphics.FromImage(bitmap);
            using var session = new WinFormsDrawingSession(graphics,
                new RenderSurfaceInfo(new Size(260, 100), bitmap.Width, bitmap.Height, scale, 1), () => { });
            var context = (IMultilineTextGeometryContext)session.Context;
            var style = new FontDescriptor(family, size);
            using var natural = context.CreateTextLayout(new(text, style));
            var reference = DrawCentered(natural);
            foreach (var extra in new[] { 8d, 20d })
            {
                using var expanded = context.CreateTextLayout(new(text, style, lineHeight: natural.Metrics.Size.Height + extra));
                var actual = DrawCentered(expanded);
                Assert.AreEqual(reference.Top, actual.Top, 1, $"{family}/{size}/{text}/{scale}: ink top moved with line height");
                Assert.AreEqual(reference.Bottom, actual.Bottom, 1, $"{family}/{size}/{text}/{scale}: ink bottom moved with line height");
                var caret = context.GetCaretBounds(expanded, new TextCaretPosition(0));
                Assert.AreEqual(expanded.Metrics.Lines[0].Top, caret.Y, .001);
                Assert.AreEqual(expanded.Metrics.Lines[0].Height, caret.Height, .001);
            }

            (int Top, int Bottom) DrawCentered(TextLayout layout)
            {
                graphics.Clear(System.Drawing.Color.White);
                context.DrawTextLayout(layout, new Point(10, 50 - layout.Metrics.Size.Height / 2), new Ink(255, 0, 0, 0));
                var top = bitmap.Height; var bottom = -1;
                for (var y = 0; y < bitmap.Height; y++) for (var x = 0; x < bitmap.Width; x++)
                    if (bitmap.GetPixel(x, y).R < 160) { top = Math.Min(top, y); bottom = Math.Max(bottom, y); }
                Assert.IsTrue(bottom >= top, $"No visible glyphs: {family}/{text}/{scale}");
                return (top, bottom);
            }
        }
    }

    [TestMethod]
    public void MultilineLeadingMovesInkWithItsPublishedBaseline()
    {
        using var bitmap = new Bitmap(300, 180); using var graphics = Graphics.FromImage(bitmap);
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(300, 180), 300, 180, 1, 1), () => { });
        var context = (IMultilineTextGeometryContext)session.Context;
        var style = new FontDescriptor("SimSun", 18);
        using var layout = context.CreateTextLayout(new("新增\n下一步\nAg中文gy", style, lineHeight: 48));
        graphics.Clear(System.Drawing.Color.White);
        context.DrawTextLayout(layout, new Point(10, 10), new Ink(255, 0, 0, 0));
        Assert.AreEqual(3, layout.Metrics.LineCount);
        foreach (var line in layout.Metrics.Lines)
        {
            var top = 999; var bottom = -1;
            for (var y = (int)(10 + line.Top); y < 10 + line.Top + line.Height; y++) for (var x = 5; x < 180; x++)
                if (bitmap.GetPixel(x, y).R < 160) { top = Math.Min(top, y); bottom = Math.Max(bottom, y); }
            Assert.IsTrue(bottom >= top);
            Assert.IsTrue(top >= 10 + line.Top + 10, "Explicit leading must appear above the glyphs, not entirely below them.");
            var caret = context.GetCaretBounds(layout, new TextCaretPosition(line.TextStart));
            Assert.AreEqual(line.Top, caret.Y, .001);
            Assert.AreEqual(line.Height, caret.Height, .001);
        }
    }
}
