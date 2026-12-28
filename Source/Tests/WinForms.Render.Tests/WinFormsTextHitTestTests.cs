using System.Drawing;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Gdi;
using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.WinForms.Rendering;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass]
public class WinFormsTextHitTestTests
{
    [TestMethod]
    public void BidiIsolatesHaveNoInkOrAdvance()
    {
        const string text = "abc 123";
        const string isolated = "\u2066" + text + "\u2069";
        using var bitmap = new Bitmap(200, 65);
        using var graphics = Graphics.FromImage(bitmap);
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(200, 65), 200, 65, 1, 1), () => { });
        var context = (IMultilineTextGeometryContext)session.Context;
        var font = new FontDescriptor("Segoe UI", 24);
        using var plain = context.CreateTextLayout(new(text, font));
        using var withControls = context.CreateTextLayout(new(isolated, font));
        Assert.AreEqual(plain.Metrics.Size.Width, withControls.Metrics.Size.Width, 0.01);
        Assert.AreEqual(isolated.Length, withControls.Metrics.Lines[0].TextLength);
        Assert.AreEqual(0, context.GetTextRangeBounds(withControls, 0, 1).Count);
        Assert.AreEqual(0, context.GetTextRangeBounds(withControls, isolated.Length - 1, 1).Count);

        int[] Paint(TextLayout layout)
        {
            graphics.Clear(System.Drawing.Color.White);
            context.DrawTextLayout(layout, new Point(0, 0), new MicroSugar.Mxui.Media.Color(255, 0, 0, 0));
            return Enumerable.Range(0, bitmap.Width * bitmap.Height)
                .Select(index => bitmap.GetPixel(index % bitmap.Width, index / bitmap.Width).ToArgb()).ToArray();
        }

        var expected = Paint(plain);
        var actual = Paint(withControls);
        static bool HasInk(int color) => (color & 255) < 128;
        var ink = expected.Count(HasInk);
        Assert.IsTrue(ink > 0);
        // GDI can antialias a directional run differently from the plain fast
        // path. Compare glyph coverage with tolerance for subpixel differences.
        var changedInk = Enumerable.Range(0, expected.Length).Count(i => HasInk(expected[i]) != HasInk(actual[i]));
        Assert.IsLessThan(ink / 5, changedInk);
    }

    [TestMethod]
    public void SeparateIsolatesKeepTheNeutralBetweenThemInTheirOuterParagraph()
    {
        const string text = "A \u2067אב\u2069 - \u2067גד\u2069 Z";
        using var bitmap = new Bitmap(300, 65);
        using var graphics = Graphics.FromImage(bitmap);
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(300, 65), 300, 65, 1, 1), () => { });
        var context = (IMultilineTextGeometryContext)session.Context;
        using var layout = context.CreateTextLayout(new(text, new FontDescriptor("Segoe UI", 24)));

        Rect Character(char value) => context.GetTextRangeBounds(layout, text.IndexOf(value), 1).Single();
        Assert.IsTrue(Character('ב').X < Character('א').X);
        Assert.IsTrue(Character('א').Right <= Character('-').X);
        Assert.IsTrue(Character('-').Right <= Character('ד').X);
        Assert.IsTrue(Character('ד').X < Character('ג').X);
    }

    [TestMethod]
    public void NestedBidiStateSurvivesSoftWrapDrawingCaretAndSelection()
    {
        using var bitmap=new Bitmap(600,800);using var graphics=Graphics.FromImage(bitmap);
        using var session=new WinFormsDrawingSession(graphics,new RenderSurfaceInfo(new Size(600,800),600,800,1,1),()=>{});
        var context=(IMultilineTextGeometryContext)session.Context;
        foreach(var value in new[] {
            "A \u202eXY ZW UV ST \u202dabc def ghi\u202c QR MN\u202c B",
            "A \u202bאב גד הו \u202aabc def ghi\u202c זח טי\u202c B",
            "A \u2067אב גד הו \u2066abc def ghi\u2069 זח טי\u2069 B",
            "A \u2068    אב גד הו \u2066abc def\u2069 זח טי\u2069 B" })
        {
            graphics.Clear(System.Drawing.Color.White);
            using var layout=context.CreateTextLayout(new(value,new FontDescriptor("Arial",24),constraint:new Size(85,750),wrapping:TextLayoutWrapping.Wrap));
            Assert.IsTrue(layout.Metrics.Lines.Count>3);
            context.DrawTextLayout(layout,new Point(0,0),new MicroSugar.Mxui.Media.Color(255,0,0,0));
            var checkedLetters=0;
            foreach(var line in layout.Metrics.Lines.Skip(1))
                for(var p=line.TextStart;p<line.TextStart+line.TextLength;p++)
                {
                    if(!char.IsLetter(value[p]))continue;
                    var leading=context.GetCaretBounds(layout,new TextCaretPosition(p));
                    var trailing=context.GetCaretBounds(layout,new TextCaretPosition(p+1,TextCaretAffinity.Upstream));
                    var rtl=value[p] is >= '\u0590' and <= '\u05ff' || value.Contains('\u202e') &&
                        (p>value.IndexOf('\u202e') && p<value.IndexOf('\u202d') || p>value.IndexOf('\u202c') && p<value.LastIndexOf('\u202c'));
                    Assert.IsTrue(rtl?leading.X>trailing.X:leading.X<trailing.X,$"{value}, {p}: {leading.X}/{trailing.X}");
                    var range=context.GetTextRangeBounds(layout,p,1).Single();
                    Assert.AreEqual(Math.Min(leading.X,trailing.X),range.X,.001);
                    Assert.AreEqual(Math.Abs(leading.X-trailing.X),range.Width,.001);
                    var hit=context.HitTestText(layout,new Point((leading.X+trailing.X)/2,leading.Y+leading.Height/2));
                    Assert.AreEqual(line.Top,context.GetCaretBounds(layout,hit.Position).Y,.001);
                    checkedLetters++;
                }
            Assert.IsTrue(checkedLetters>10);
            Assert.IsTrue(Enumerable.Range(0,750).Any(y=>Enumerable.Range(0,85).Any(x=>bitmap.GetPixel(x,y).R<200)));
        }
    }

    [TestMethod]
    public void NeutralsAndNestedOverridesUseNativeGraphemeSides()
    {
        using var bitmap = new Bitmap(1000, 400);
        using var graphics = Graphics.FromImage(bitmap);
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(1000, 400), 1000, 400, 1, 1), () => { });
        var context = (IMultilineTextGeometryContext)session.Context;
        foreach (var (value, token, rtl) in new[] {
            ("abc אב - גד xyz", " - ", true),
            ("אב abc - def גד", " - ", false),
            ("abc \u202eXY - Z\u202c def", "XY - Z", true),
            ("abc \u202bאב \u202aXY - Z\u202c גד\u202c def", "XY - Z", false),
            ("abc \u2067אב - גד\u2069 xyz", " - ", true) })
        {
            using var layout = context.CreateTextLayout(new(value, new FontDescriptor("Arial", 24)));
            var start = value.IndexOf(token, StringComparison.Ordinal);
            for (var i = start; i < start + token.Length; i++)
            {
                var leading = context.GetCaretBounds(layout, new TextCaretPosition(i)).X;
                var trailing = context.GetCaretBounds(layout, new TextCaretPosition(i + 1, TextCaretAffinity.Upstream)).X;
                Assert.IsTrue(rtl ? leading > trailing : leading < trailing,
                    $"'{value}', index {i}: leading={leading}, trailing={trailing}");
                var range = context.GetTextRangeBounds(layout, i, 1).Single();
                Assert.AreEqual(Math.Min(leading, trailing), range.X, 0.001);
                Assert.AreEqual(Math.Abs(leading - trailing), range.Width, 0.001);
                var hit = context.HitTestText(layout, new Point((leading + trailing) / 2, 10));
                var hitX = context.GetCaretBounds(layout, hit.Position).X;
                Assert.IsTrue(Math.Abs(hitX - leading) < 0.001 || Math.Abs(hitX - trailing) < 0.001,
                    $"Native shared edge alias: '{value}', index {i}, hit={hit.Position}, x={hitX}");
            }
        }
    }

    [TestMethod]
    public void IsolatedStrongTextDoesNotSetTheOuterAutoParagraphBase()
    {
        using var bitmap = new Bitmap(500, 100);
        using var graphics = Graphics.FromImage(bitmap);
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(500, 100), 500, 100, 1, 1), () => { });
        var context = (IMultilineTextGeometryContext)session.Context;
        using var layout = context.CreateTextLayout(new("\u2067אב\u2069 A\r\n\u2066AB\u2069 אב",
            new FontDescriptor("Arial", 24), constraint: new Size(480, 100)));
        CollectionAssert.AreEqual(new[] { false, true }, ((GdiTextLayout)layout).ResolvedRightToLeft.ToArray());
        Assert.AreEqual(0d, layout.Metrics.Lines[0].Left, 0.01);
        Assert.IsTrue(layout.Metrics.Lines[1].Left > 0);
    }

    [TestMethod]
    public void NativeMultilineGeometryMatchesParagraphsAndSoftWraps()
    {
        using var bitmap = new Bitmap(400, 240);
        using var graphics = Graphics.FromImage(bitmap);
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(400, 240), 400, 240, 1, 1), () => { });
        MicroSugar.Mxui.ContractTests.DrawingContextAssertions.AssertMultilineTextGeometry((IMultilineTextGeometryContext)session.Context);
    }

    [TestMethod]
    public void RetainedGeometryNeverUsesAReleasedFrameGraphics()
    {
        var owner = new object();
        TextLayout layout;
        using (var bitmap = new Bitmap(200, 100))
        using (var graphics = Graphics.FromImage(bitmap))
        using (var first = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(200, 100), 200, 100, 1, 1), owner, () => { }))
        {
            var text = (IMultilineTextGeometryContext)first.Context;
            layout = text.CreateTextLayout(new TextLayoutRequest("first\nsecond\nthird"));
            _ = text.GetCaretBounds(layout, 0);
        }
        using (layout)
        using (var bitmap = new Bitmap(200, 100))
        using (var graphics = Graphics.FromImage(bitmap))
        using (var second = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(200, 100), 200, 100, 1, 1), owner, () => { }))
            Assert.IsTrue(((IMultilineTextGeometryContext)second.Context).GetCaretBounds(layout, 13).Y > 0);
    }

    [TestMethod]
    public void SingleCharacterLayoutActuallyPaintsPixels()
    {
        using var bitmap = new Bitmap(750, 360);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.White);
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(500, 240), 750, 360, 1.5, 1), () => { });
        var text = (ITextLayoutContext)session.Context;
        foreach (var value in new[] { "a", "啊", "中文" })
        {
            graphics.Clear(System.Drawing.Color.White);
            Size measured;
            using (text.Save())
            {
                text.ConcatTransform(DrawingTransform.Translation(20, 205));
                text.ClipRectangle(new Rect(6, 0, 460, 36));
                using var layout = text.CreateTextLayout(new TextLayoutRequest(value,
                    new FontDescriptor(fontSize: 14)));
                measured = layout.Metrics.Size;
                text.DrawTextLayout(layout, new Point(6, 8), MicroSugar.Mxui.Media.Colors.Black);
            }
            Assert.IsTrue(Enumerable.Range(308, 52).Any(y => Enumerable.Range(39, 80).Any(x =>
                bitmap.GetPixel(x, y).ToArgb() != System.Drawing.Color.White.ToArgb())),
                $"The clipped and transformed glyph '{value}' was not painted (measured {measured}).");
        }
    }

    [TestMethod]
    public void NativeLayoutCaretAndPointerUseTextElementBoundaries()
    {
        using var bitmap = new Bitmap(240, 50);
        using var graphics = Graphics.FromImage(bitmap);
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(240, 50), 240, 50, 1, 1), () => { });
        var geometry = (ITextHitTestContext)session.Context;
        using var layout = geometry.CreateTextLayout(new TextLayoutRequest("A😀B",
            new FontDescriptor(fontSize: 20)));
        var a = geometry.GetCaretBounds(layout, 1);
        var emoji = geometry.GetCaretBounds(layout, 3);
        var end = geometry.GetCaretBounds(layout, 4);
        Assert.IsTrue(a.X > 0, $"size={layout.Metrics.Size}, lines={layout.Metrics.LineCount}, width={layout.Metrics.Lines.FirstOrDefault().Width}; a={a.X}, emoji={emoji.X}, end={end.X}");
        Assert.IsTrue(emoji.X > a.X, $"a={a.X}, emoji={emoji.X}, end={end.X}");
        Assert.IsTrue(end.X > emoji.X, $"a={a.X}, emoji={emoji.X}, end={end.X}");
        Assert.AreEqual(layout.Metrics.Size.Width, end.X, 2d);
        Assert.AreEqual(1, geometry.HitTestTextPosition(layout, new Point(a.X, 5)));
        Assert.AreEqual(3, geometry.HitTestTextPosition(layout, new Point(emoji.X, 5)));
        var range = ((ITextRangeGeometryContext)geometry).GetTextRangeBounds(layout, 1, 2);
        Assert.IsTrue(range.Count > 0);
        Assert.IsTrue(range.All(rect => rect.Width > 0 && rect.Height > 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            ((ITextRangeGeometryContext)geometry).GetTextRangeBounds(layout, 2, 1));
        using (geometry.Save())
        {
            geometry.ConcatTransform(DrawingTransform.Translation(40, 6));
            Assert.AreEqual(a.X, geometry.GetCaretBounds(layout, 1).X, 0.001);
        }
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => geometry.GetCaretBounds(layout, 2));
        using var rtl = geometry.CreateTextLayout(new TextLayoutRequest("مرحبا",
            new FontDescriptor(fontSize: 20), direction: TextLayoutDirection.RightToLeft));
        var rtlStart = geometry.GetCaretBounds(rtl, 0);
        var rtlEnd = geometry.GetCaretBounds(rtl, rtl.Request.Text.Length);
        Assert.IsTrue(rtlStart.X > rtlEnd.X, $"rtl start={rtlStart.X}, end={rtlEnd.X}");
        Assert.AreEqual(rtl.Metrics.Size.Width, rtlStart.X, 2d);
        Assert.AreEqual(0d, rtlEnd.X, 2d);
        Assert.AreEqual(0, geometry.HitTestTextPosition(rtl, new Point(rtlStart.X, 5)));
        using var spaces = geometry.CreateTextLayout(new TextLayoutRequest("A  ",
            new FontDescriptor(fontSize: 20)));
        Assert.IsTrue(geometry.GetCaretBounds(spaces, 3).X > geometry.GetCaretBounds(spaces, 1).X);
        using var wrapped = geometry.CreateTextLayout(new TextLayoutRequest("one two three",
            constraint: new Size(25, 50), wrapping: TextLayoutWrapping.Wrap));
        Assert.ThrowsExactly<NotSupportedException>(() => geometry.GetCaretBounds(wrapped, 1));

        using var hidpiBitmap = new Bitmap(360, 75);
        using var hidpiGraphics = Graphics.FromImage(hidpiBitmap);
        using var hidpiSession = new WinFormsDrawingSession(hidpiGraphics,
            new RenderSurfaceInfo(new Size(240, 50), 360, 75, 1.5, 1), () => { });
        var hidpi = (ITextHitTestContext)hidpiSession.Context;
        using var hidpiLayout = hidpi.CreateTextLayout(new TextLayoutRequest("A😀B",
            new FontDescriptor(fontSize: 20)));
        Assert.AreEqual(a.X, hidpi.GetCaretBounds(hidpiLayout, 1).X, 2d);
    }
}
