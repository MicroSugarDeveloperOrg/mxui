using System.Drawing;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.WinForms.Rendering;
using Ink = MicroSugar.Mxui.Media.Colors;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass]
public sealed class GdiPrintCaptionTests
{
    [TestMethod]
    [DataRow(620)]
    [DataRow(1400)]
    public void ChineseCaptionsAtIntrinsicWidthRetainEveryGlyph(int width)
    {
        using var bitmap = new Bitmap(width, 100);
        using var graphics = Graphics.FromImage(bitmap);
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(width, 100), width, 100, 1, 1), new object(), () => { }, new DrawingRasterEffectCache());
        var context = (ITextLayoutContext)session.Context;
        foreach (var family in new[] { "Segoe UI", "Microsoft YaHei UI" })
        foreach (var caption in new[] { "上一页", "下一页", "缩小", "放大", "整页", "适宽", "单／双／连续", "缩略图", "打印", "导出 PDF" })
        {
            graphics.Clear(System.Drawing.Color.White);
            var font = new FontDescriptor(family, 14);
            using var natural = context.CreateTextLayout(new TextLayoutRequest(caption, font, new Size(width, 40), language: "zh-CN"));
            var advance = natural.Metrics.Lines.Single().Width;
            using var fitted = context.CreateTextLayout(new TextLayoutRequest(caption, font, new Size(advance, 40),
                TextLayoutWrapping.Wrap, language: "zh-CN"));
            Assert.HasCount(1, fitted.Metrics.Lines, caption);
            context.DrawTextLayout(natural, new Point(4, 4), Ink.Black);
            context.DrawTextLayout(fitted, new Point(4, 54), Ink.Black);
            graphics.Flush();
            var ink = 0;
            for (var y = 0; y < 45; y++)
            for (var x = 0; x < Math.Ceiling(advance) + 8; x++)
            {
                var expected = bitmap.GetPixel(x, y);
                if (expected.R != 255) ink++;
                Assert.AreEqual(expected, bitmap.GetPixel(x, y + 50), caption);
            }
            Assert.IsTrue(ink > 0);
            using var narrow = context.CreateTextLayout(new TextLayoutRequest(caption, font, new Size(advance / 2, 200),
                TextLayoutWrapping.Wrap, language: "zh-CN"));
            Assert.IsTrue(narrow.Metrics.Lines.Count > 1, caption);
        }
    }
}
