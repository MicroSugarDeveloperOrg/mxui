using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.WinForms.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Color = MicroSugar.Mxui.Media.Color;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class InlineObjectTests
{
    [TestMethod]
    public void GdiUsesTheSharedInlineBaselineWrappingSelectionAndGenerationRules()
    {
        using var bitmap = new System.Drawing.Bitmap(600, 400); using var graphics = System.Drawing.Graphics.FromImage(bitmap);
        using var session = new WinFormsDrawingSession(graphics, new(new Size(300, 200), 600, 400, 2, 2, 1), () => { });
        var context = (IMultilineTextGeometryContext)session.Context; var ink = new Ink();
        var document = new RichTextDocument(new[] { new RichTextRun("Before "), new RichTextRun("\uFFFC", null, ink), new RichTextRun(" after words, 中文 text to wrap.") });
        using var layout = context.CreateTextLayout(new(document.Text, new FontDescriptor("Arial", 18), new Size(190, double.PositiveInfinity), TextLayoutWrapping.Wrap, richText: document));
        Assert.IsInstanceOfType<AdvancedTextLayout>(layout); Assert.IsTrue(layout.Metrics.LineCount > 1);
        context.DrawTextLayout(layout, Point.Zero, Colors.Black); Assert.AreEqual(1, ink.Draws);
        var range = context.GetTextRangeBounds(layout, 7, 1).Single(); Assert.AreEqual(ink.Size.Width, range.Width, .01);
        var a = context.GetCaretBounds(layout, new TextCaretPosition(7)); var b = context.GetCaretBounds(layout, new TextCaretPosition(8, TextCaretAffinity.Upstream));
        Assert.AreEqual(ink.Size.Width, b.X - a.X, .01); Assert.AreEqual(8, context.HitTestText(layout, new(range.Right - 1, range.Y + range.Height / 2)).Position.TextPosition);
        layout.Dispose(); Assert.ThrowsExactly<ObjectDisposedException>(() => context.DrawTextLayout(layout, Point.Zero, Colors.Black));
    }
    private sealed class Ink() : TextInlineObject(new(36, 42), 29)
    {
        internal int Draws;
        public override void Draw(IDrawingContext context, Point origin, Color foreground) { Draws++; context.FillRectangle(new(origin.X, origin.Y, Size.Width, Size.Height), foreground); }
    }
}
